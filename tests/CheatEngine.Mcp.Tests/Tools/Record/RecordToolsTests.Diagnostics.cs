using System.Text.Json;

using CheatEngine.Client.Results;
using CheatEngine.Client.Tables;
using CheatEngine.Mcp.Core.Contract;
using CheatEngine.Mcp.Tests.Support;
using CheatEngine.Mcp.Tools.Record;
using CheatEngine.SDK.Engine.AddressList;

namespace CheatEngine.Mcp.Tests.Tools.Record;

public sealed partial class RecordToolsTests
{
	private const string GetRecordCall = "Tables.GetRecord";

	[Fact]
	public void Get_Default_OmitsDiagnosticsWithoutConsultingTheDetailsService()
	{
		RecordTarget target = new();
		target.Records.Add(Snapshot(4, 0, "Mode"));
		ITableDetailsClient details = DiagnosticClient(static _ => throw new InvalidOperationException());

		RecordGetResult result = new RecordReadTools(target.Dispatch, details).Get([4], cancellationToken: Token);

		Assert.Null(result.Diagnostics);
		Assert.Equal([GetRecordCall], target.Calls);
		string json = JsonSerializer.Serialize(result, RecordJsonContext.Default.RecordGetResult);
		Assert.DoesNotContain("diagnostics", json, StringComparison.Ordinal);
	}

	[Fact]
	public void Get_IncludeDiagnostics_PreservesOrderFalseAndZeroAndOmitsUnavailableFields()
	{
		RecordTarget target = new();
		target.Records.AddRange([Snapshot(4, 0, "Mode"), Snapshot(8, 1, "Limit"), Snapshot(9, 2, "Time")]);
		List<int> inspected = [];
		ITableDetailsClient details = DiagnosticClient(id =>
		{
			inspected.Add(id);
			return id switch
			{
				8 => new MemoryRecordDiagnostics(false, 0),
				4 => new MemoryRecordDiagnostics(null, null),
				9 => new MemoryRecordDiagnostics(true, 3_000_000_000L),
				_ => throw new InvalidOperationException()
			};
		});

		RecordGetResult result = new RecordReadTools(target.Dispatch, details).Get([8, 4, 9],
			includeDiagnostics: true, cancellationToken: Token);

		Assert.Equal([8, 4, 9], inspected);
		Assert.Equal([GetRecordCall, GetRecordCall, GetRecordCall], target.Calls);
		Assert.Equal(1, target.Dispatcher.Calls);
		Assert.Empty(target.LuaSources);
		RecordDiagnostics[] diagnostics = Assert.IsType<RecordDiagnostics[]>(result.Diagnostics);
		Assert.Equal(result.Records.Select(static record => record.Id), diagnostics.Select(static entry => entry.Id));
		JsonElement json = JsonSerializer.SerializeToElement(result, RecordJsonContext.Default.RecordGetResult);
		JsonElement observations = json.GetProperty("diagnostics");
		Assert.False(observations[0].GetProperty("cachedReadability").GetBoolean());
		Assert.Equal(0L, observations[0].GetProperty("processingMilliseconds").GetInt64());
		Assert.Equal(4, observations[1].GetProperty("id").GetInt32());
		Assert.False(observations[1].TryGetProperty("cachedReadability", out _));
		Assert.False(observations[1].TryGetProperty("processingMilliseconds", out _));
		Assert.True(observations[2].GetProperty("cachedReadability").GetBoolean());
		Assert.Equal(3_000_000_000L, observations[2].GetProperty("processingMilliseconds").GetInt64());
	}

	[Fact]
	public void Get_DiagnosticsWithDropdown_CopiesBothInOneDispatch()
	{
		RecordTarget target = new();
		target.Records.Add(Snapshot(4, 0, "Mode"));
		RecordDropdown dropdown = new([], 0, false, false, false, false);
		target.Answer(_ => new RecordLuaDropdowns([new RecordLuaDropdown(4, dropdown)]));
		ITableDetailsClient details = DiagnosticClient(static _ => new MemoryRecordDiagnostics(false, null));

		RecordGetResult result = new RecordReadTools(target.Dispatch, details).Get([4], true, true, Token);

		Assert.Equal(dropdown, Assert.Single(result.Records).Dropdown);
		Assert.Equal(new RecordDiagnostics(4, false, null), Assert.Single(result.Diagnostics!));
		Assert.Equal([GetRecordCall, "Lua.Execute"], target.Calls);
		Assert.Equal(1, target.Dispatcher.Calls);
	}

	[Fact]
	public void Get_RequestedDiagnosticsWithoutDetailsService_RejectsBeforeDispatch()
	{
		RecordTarget target = new();

		CheatEngineToolException error = Assert.Throws<CheatEngineToolException>(() =>
			new RecordReadTools(target.Dispatch).Get([4], includeDiagnostics: true, cancellationToken: Token));

		Assert.Equal(ToolErrorKind.Unsupported, error.Error.Kind);
		Assert.Equal(CheatEngineToolNames.RecordGet, error.Error.Operation);
		Assert.Equal(ToolHostEffect.NotStarted, error.Error.HostEffect);
		Assert.Empty(target.Calls);
		Assert.Equal(0, target.Dispatcher.Calls);
	}

	[Theory]
	[InlineData(CheatEngineFailureKind.NotFound, ToolErrorKind.NotFound)]
	[InlineData(CheatEngineFailureKind.LuaError, ToolErrorKind.HostRefused)]
	[InlineData(CheatEngineFailureKind.InvalidHostResult, ToolErrorKind.Internal)]
	public void Get_StaleOrFailedDiagnostics_StopsAndPreservesTheClientFailure(CheatEngineFailureKind kind,
		ToolErrorKind expected)
	{
		RecordTarget target = new();
		target.Records.AddRange([Snapshot(4, 0, "Mode"), Snapshot(8, 1, "Limit"), Snapshot(9, 2, "Time")]);
		List<int> inspected = [];
		ITableDetailsClient details = DiagnosticClient(id =>
		{
			inspected.Add(id);
			if (id == 8)
			{
				throw new CheatEngineFailure(kind, "TableDetails.GetDiagnostics", "Diagnostic lookup failed.",
					hostEffect: CheatEngineHostEffect.Unknown).ToException();
			}

			return new MemoryRecordDiagnostics(true, null);
		});

		CheatEngineToolException error = Assert.Throws<CheatEngineToolException>(() =>
			new RecordReadTools(target.Dispatch, details).Get([4, 8, 9], includeDiagnostics: true,
				cancellationToken: Token));

		Assert.Equal([4, 8], inspected);
		Assert.Equal(expected, error.Error.Kind);
		Assert.Equal("TableDetails.GetDiagnostics", error.Error.Operation);
		Assert.Equal(ToolHostEffect.Unknown, error.Error.HostEffect);
	}

	private static ITableDetailsClient DiagnosticClient(Func<int, MemoryRecordDiagnostics> read)
	{
		return ClientTestDouble.Create<ITableDetailsClient>((method, arguments) =>
		{
			Assert.Equal(nameof(ITableDetailsClient.GetDiagnostics), method.Name);
			MemoryRecordId id = Assert.IsType<MemoryRecordId>(arguments![0]);
			Assert.Equal(Token, Assert.IsType<CancellationToken>(arguments[1]));
			return read(id.Value);
		});
	}
}
