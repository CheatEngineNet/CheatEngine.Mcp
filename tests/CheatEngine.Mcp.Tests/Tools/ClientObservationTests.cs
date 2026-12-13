using System.Text.Json;

using CheatEngine.Client.Assembly;
using CheatEngine.Client.Inspection;
using CheatEngine.Client.Results;
using CheatEngine.Client.Tables;
using CheatEngine.Mcp.Core.Contract;
using CheatEngine.Mcp.Tests.Support;
using CheatEngine.Mcp.Tools.Code;
using CheatEngine.Mcp.Tools.Debugger;
using CheatEngine.Mcp.Tools.Table;
using CheatEngine.SDK.Engine.Assembly;
using CheatEngine.SDK.Engine.Inspection;
using CheatEngine.SDK.Engine.Tables;
using CheatEngine.SDK.Engine.Values;

namespace CheatEngine.Mcp.Tests.Tools;

/// <summary>Checks the typed observations at the tool boundary, including missing Client services.</summary>
public sealed class ClientObservationTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public void TableStatus_NoLookup_PreservesVersionZeroAndOmitsFileFields()
	{
		StateTestHarness harness = new();
		ITableDetailsClient reader = ClientTestDouble.Create<ITableDetailsClient>((method, _) =>
		{
			Assert.Equal(nameof(ITableDetailsClient.GetLoadedTableVersion), method.Name);
			return 0;
		});

		TableStatus status = new TableStatusTools(harness.Dispatch, reader).GetStatus(cancellationToken: Token);

		Assert.Equal(new TableStatus(0), status);
		Assert.Equal("""{"tableVersion":0}""", JsonSerializer.Serialize(status, TableJsonContext.Default.TableStatus));
		Assert.Equal(1, harness.Dispatches);
		Assert.Empty(harness.LuaCalls);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TableStatus_ExactLookup_DistinguishesMissingFromSavedAttachment(bool found)
	{
		StateTestHarness harness = new();
		const string attachmentName = "Δ.txt";
		ITableDetailsClient reader = ClientTestDouble.Create<ITableDetailsClient>((method, arguments) =>
		{
			if (method.Name == nameof(ITableDetailsClient.GetLoadedTableVersion))
			{
				return 45;
			}

			Assert.Equal(nameof(ITableDetailsClient.TryFindAttachment), method.Name);
			Assert.Equal(attachmentName, arguments![0]);
			arguments[1] = found ? new TableAttachmentInfo(attachmentName, false) : default;
			arguments[2] = found ? default : new CheatEngineFailure(CheatEngineFailureKind.NotFound, "lookup", "Absent.");
			return found;
		});

		TableStatus status = new TableStatusTools(harness.Dispatch, reader).GetStatus(attachmentName, Token);

		Assert.Equal(found ? new TableStatus(45, true, attachmentName, false) : new TableStatus(45, false), status);
		Assert.Equal(1, harness.Dispatches);
		Assert.Empty(harness.LuaCalls);
	}

	[Fact]
	public void TableStatus_InvalidNameOrUnavailableService_RefusesBeforeDispatch()
	{
		StateTestHarness harness = new();
		TableStatusTools tools = new(harness.Dispatch);
		Assert.Equal(ToolErrorKind.LimitExceeded,
			Assert.Throws<CheatEngineToolException>(() => tools.GetStatus(new string('λ', 2049), Token)).Error.Kind);
		Assert.Equal(ToolErrorKind.InvalidArgument,
			Assert.Throws<CheatEngineToolException>(() => tools.GetStatus("a\0b", Token)).Error.Kind);
		Assert.Equal(ToolErrorKind.Unsupported,
			Assert.Throws<CheatEngineToolException>(() => tools.GetStatus(cancellationToken: Token)).Error.Kind);
		Assert.Equal(0, harness.Dispatches);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void DebuggerStatus_TargetPaused_DoesNotInventAStoppedContext(bool available)
	{
		StateTestHarness harness = new();
		harness.Answer<DebuggerStatus>(_ => new DebuggerStatus(true, false, false, false, false, false));
		IInspectionDetailsClient reader = ClientTestDouble.Create<IInspectionDetailsClient>((method, arguments) =>
		{
			Assert.Equal(nameof(IInspectionDetailsClient.TryGetDebuggerObservation), method.Name);
			arguments![0] = new DebuggerObservation(true, false, null, null, null, null);
			arguments[1] = default(CheatEngineFailure);
			return available;
		});

		DebuggerStatus status = new DebuggerTools(harness.Dispatch, harness.Jobs, harness.Resources, inspection: reader)
			.GetStatus(Token);

		Assert.False(status.Broken);
		Assert.False(status.Attached);
		Assert.Equal(available ? true : (bool?) null, status.Paused);
		Assert.Equal(1, harness.Dispatches);
	}

	[Fact]
	public void DisassembleBytes_NoOrigin_PreviewsSuppliedBytesWithoutReadingTheTarget()
	{
		StateTestHarness harness = new();
		CodeTools tools = new(harness.Dispatch, harness.Jobs, new InstructionReader());

		Assert.Equal(new CodeByteDisassembly("0", "preview"), tools.DisassembleBytes("9a 00", cancellationToken: Token));
		Assert.Empty(harness.LuaCalls);
		Assert.Equal(1, harness.Dispatches);
	}

	[Fact]
	public void GetComments_HeadersRequested_ReusesResolvedAddressAndKeepsTheComment()
	{
		StateTestHarness harness = new();
		harness.Answer<CodeLuaComments>(_ => new CodeLuaComments([new CodeLuaComment("A0", "note")]));
		CodeTools tools = new(harness.Dispatch, harness.Jobs, new InstructionReader());
		CodeComment comment = Assert.Single(tools.GetComments(["alias"], true, Token).Comments);
		Assert.Equal(new CodeComment("A0", "note", "header"), comment);
		Assert.Equal(1, harness.Dispatches);
	}

	[Fact]
	public void GetComments_TooManyHeaders_RefusesBeforeResolvingExpressions()
	{
		StateTestHarness harness = new();
		CodeTools tools = new(harness.Dispatch, harness.Jobs, new InstructionReader());
		Assert.Equal(ToolErrorKind.LimitExceeded, Assert.Throws<CheatEngineToolException>(() =>
			tools.GetComments([.. Enumerable.Repeat("X", 33)], true, Token)).Error.Kind);
		Assert.Equal(0, harness.Dispatches);
	}

	private sealed class InstructionReader : IInstructionDetailsClient
	{
		public string DisassembleBytes(ReadOnlySpan<byte> bytes, Address? origin, CancellationToken cancellationToken = default)
		{
			Assert.Equal(new Address(0), origin);
			Assert.Equal(new byte[] { 0x9A, 0x00 }, bytes.ToArray());
			return "preview";
		}

		public string GetHeader(Address address, CancellationToken cancellationToken = default)
		{
			Assert.Equal(new Address(0xA0), address);
			return "header";
		}

		public bool TryDisassembleBytes(ReadOnlySpan<byte> bytes, Address? origin, out string text,
			out CheatEngineFailure failure, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public bool TryGetHeader(Address address, out string header, out CheatEngineFailure failure,
			CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public bool TryEstimateFunctionRange(Address address, out EstimatedFunctionRange? range,
			out CheatEngineFailure failure, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public EstimatedFunctionRange? EstimateFunctionRange(Address address, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();

		public bool TryDecodeInstruction(Address address, out DecodedInstruction instruction,
			out CheatEngineFailure failure, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public DecodedInstruction DecodeInstruction(Address address, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();
	}
}
