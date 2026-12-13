using System.Collections.Immutable;

using CheatEngine.Client.Inspection;
using CheatEngine.Client.Results;
using CheatEngine.Mcp.Core.Contract;
using CheatEngine.Mcp.Tests.Support;
using CheatEngine.Mcp.Tests.Tools.Modules;
using CheatEngine.Mcp.Tools.Symbol;
using CheatEngine.SDK.Engine.Inspection;

namespace CheatEngine.Mcp.Tests.Tools.Symbol;

/// <summary>Exercises the typed, non-blocking status path with no target or Lua operations.</summary>
public sealed class SymbolStatusToolTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public void GetStatus_Default_OnlyReadsReadiness()
	{
		ModuleSymbolTarget target = new();
		IInspectionDetailsClient details = ClientTestDouble.Create<IInspectionDetailsClient>((method, args) =>
		{
			Assert.Equal(nameof(IInspectionDetailsClient.GetSymbolsLoaded), method.Name);
			Assert.Equal(Token, Assert.IsType<CancellationToken>(args![0]));
			return false;
		});

		SymbolStatusResult status = new SymbolStatusTools(target.Dispatch, details).GetStatus(cancellationToken: Token);

		Assert.False(status.SymbolsLoaded);
		Assert.Null(status.RegisteredLists);
		Assert.Equal(1, target.Dispatcher.Calls);
		Assert.Empty(target.LuaSources);
	}

	[Theory]
	[InlineData(-1, ToolErrorKind.InvalidArgument)]
	[InlineData(129, ToolErrorKind.LimitExceeded)]
	public void GetStatus_InvalidLimit_IsRejectedBeforeAdmission(int listLimit, ToolErrorKind kind)
	{
		ModuleSymbolTarget target = new();
		SymbolStatusTools tools = new(target.Dispatch);

		CheatEngineToolException error = Assert.Throws<CheatEngineToolException>(() => tools.GetStatus(listLimit, Token));

		Assert.Equal(kind, error.Error.Kind);
		Assert.Equal("listLimit", error.Error.Details!.Value.GetProperty("parameter").GetString());
		Assert.Equal(0, target.Dispatcher.Calls);
	}

	[Fact]
	public void GetStatus_RequestedEmptyRegistry_PassesLimitAndReturnsAnEmptyArray()
	{
		ModuleSymbolTarget target = new();
		IInspectionDetailsClient details = ClientTestDouble.Create<IInspectionDetailsClient>((method, args) =>
		{
			if (method.Name == nameof(IInspectionDetailsClient.GetSymbolsLoaded))
			{
				return true;
			}

			Assert.Equal(nameof(IInspectionDetailsClient.GetRegisteredSymbolLists), method.Name);
			Assert.Equal(128, Assert.IsType<InspectionCollectionRequest>(args![0]).MaximumItems);
			Assert.Equal(Token, Assert.IsType<CancellationToken>(args[1]));
			return ImmutableArray<RegisteredSymbolListInfo>.Empty;
		});

		SymbolStatusResult status = new SymbolStatusTools(target.Dispatch, details).GetStatus(128, Token);

		Assert.True(status.SymbolsLoaded);
		Assert.NotNull(status.RegisteredLists);
		Assert.Empty(status.RegisteredLists);
		Assert.Equal(1, target.Dispatcher.Calls);
	}

	[Fact]
	public void GetStatus_ClientLimitFailure_MapsWithoutPublishingAPartialResult()
	{
		ModuleSymbolTarget target = new();
		CheatEngineFailure failure = new(CheatEngineFailureKind.ResultLimitExceeded,
			"InspectionDetails.GetRegisteredSymbolLists", "Too many rows.", hostEffect: CheatEngineHostEffect.Completed);
		IInspectionDetailsClient details = ClientTestDouble.Create<IInspectionDetailsClient>((method, _) =>
			method.Name == nameof(IInspectionDetailsClient.GetSymbolsLoaded) ? true : throw failure.ToException(Token));
		SymbolStatusTools tools = new(target.Dispatch, details);

		CheatEngineToolException error = Assert.Throws<CheatEngineToolException>(() => tools.GetStatus(1, Token));

		Assert.Equal(ToolErrorKind.LimitExceeded, error.Error.Kind);
		Assert.Equal(ToolHostEffect.Completed, error.Error.HostEffect);
		Assert.Equal(failure.Operation, error.Error.Operation);
		Assert.Contains("listLimit=0", error.Error.Hint, StringComparison.Ordinal);
	}

	[Fact]
	public void GetStatus_OversizedName_RefusesWithoutEchoingTheLabel()
	{
		ModuleSymbolTarget target = new();
		string label = new('x', 513);
		IInspectionDetailsClient details = ClientTestDouble.Create<IInspectionDetailsClient>((method, _) =>
			method.Name == nameof(IInspectionDetailsClient.GetSymbolsLoaded)
				? true
				: ImmutableArray.Create(new RegisteredSymbolListInfo(label, null)));
		SymbolStatusTools tools = new(target.Dispatch, details);

		CheatEngineToolException error = Assert.Throws<CheatEngineToolException>(() => tools.GetStatus(1, Token));

		Assert.Equal(ToolErrorKind.LimitExceeded, error.Error.Kind);
		Assert.Equal(ToolHostEffect.Completed, error.Error.HostEffect);
		Assert.DoesNotContain(label, error.Error.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void GetStatus_CancelledBetweenReads_NeverEnumeratesLists()
	{
		ModuleSymbolTarget target = new();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
		IInspectionDetailsClient details = ClientTestDouble.Create<IInspectionDetailsClient>((method, _) =>
		{
			Assert.Equal(nameof(IInspectionDetailsClient.GetSymbolsLoaded), method.Name);
			cancellation.Cancel();
			return true;
		});
		SymbolStatusTools tools = new(target.Dispatch, details);

		Assert.ThrowsAny<OperationCanceledException>(() => tools.GetStatus(1, cancellation.Token));

		Assert.Equal(1, target.Dispatcher.Calls);
		Assert.Empty(target.LuaSources);
	}
}
