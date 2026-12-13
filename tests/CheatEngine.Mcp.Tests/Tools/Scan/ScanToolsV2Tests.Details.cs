using System.Collections.Immutable;
using System.Reflection;
using System.Text.Json;

using CheatEngine.Client.Results;
using CheatEngine.Client.Scanning;
using CheatEngine.Mcp.Core.Contract;
using CheatEngine.Mcp.Tools.Scan;
using CheatEngine.SDK.Engine.Values;

using Xunit.Sdk;

namespace CheatEngine.Mcp.Tests.Tools.Scan;

public sealed partial class ScanToolsV2Tests
{
	private const string PrimaryScanner = "alpha";
	private const string MixedResultName = "before_1-A";
	private const string BeforeBaseline = "before";
	private const string ChangedComparison = "changed";
	private const string FirstScanBaseline = "FIRST";
	private const string SavedBaseline = "saved";

	[Fact]
	public void SaveResults_CompletedScanner_KeepsBoundedNamesAndMetadataOnThatSessionOnly()
	{
		SessionProbe alpha = new(new Address(0x1111), "25", supportsDetails: true);
		SessionProbe beta = new(new Address(0x2222), "50", supportsDetails: true);
		using ScanTools tools = CreateTools([alpha, beta]);
		tools.First(PrimaryScanner, value: "25", cancellationToken: Token);
		tools.First("beta", value: "50", cancellationToken: Token);

		ScanSaveResult saved = tools.SaveResults(PrimaryScanner, MixedResultName, Token);
		tools.SaveResults(PrimaryScanner, new string('b', 64), Token);
		ScanDetailsResult page = tools.GetDetails(PrimaryScanner, 1, Token);

		Assert.Equal(new ScanSaveResult(PrimaryScanner, MixedResultName), saved);
		Assert.Equal((PrimaryScanner, "ResultsReady", 2, true), (page.ScannerName, page.State, page.SavedResultCount,
			page.NamesTruncated));
		Assert.Equal(MixedResultName, Assert.Single(page.SavedResultNames));
		Assert.Equal(new ScanSummary(1, false, "25", false, "first"), page.Summary);
		Assert.Null(page.Progress);
		Assert.Empty(tools.GetDetails("beta", cancellationToken: Token).SavedResultNames);
		Assert.Equal((0, 0), (alpha.ReadCalls, beta.ReadCalls));

		JsonElement wire = JsonSerializer.SerializeToElement(page, ScanJsonContext.Default.ScanDetailsResult);
		Assert.False(wire.TryGetProperty("progress", out _));
		Assert.Equal("25", wire.GetProperty("summary").GetProperty("lastScanValue").GetString());
		Assert.Equal(MixedResultName, JsonSerializer.SerializeToElement(saved, ScanJsonContext.Default.ScanSaveResult)
			.GetProperty("savedResultName").GetString());
	}

	[Fact]
	public void GetDetails_RunningScan_ReadsOnlyProgressAndRefusesSaving()
	{
		SessionProbe probe = new(new Address(0x1111), "25", supportsDetails: true);
		using ScanTools tools = CreateTools([probe]);
		tools.First("test", value: "25", cancellationToken: Token);
		probe.State = ValueScanSessionState.Scanning;

		ScanDetailsResult running = tools.GetDetails("test", cancellationToken: Token);

		Assert.Equal("Scanning", running.State);
		Assert.Equal(new ScanProgress(100, 25, 7), running.Progress);
		Assert.Null(running.Summary);
		Assert.Null(running.SavedResultCount);
		Assert.Empty(running.SavedResultNames);
		Assert.False(running.NamesTruncated);
		AssertRefusal(ToolErrorKind.InvalidState, () => tools.SaveResults("test", "snapshot", Token));
		Assert.Empty(probe.SavedNames);
	}

	[Theory]
	[InlineData(ChangedComparison, null, ValueScanComparison.Changed)]
	[InlineData("unchanged", null, ValueScanComparison.Unchanged)]
	[InlineData("increased", null, ValueScanComparison.Increased)]
	[InlineData("decreased", null, ValueScanComparison.Decreased)]
	[InlineData("increasedBy", "2", ValueScanComparison.IncreasedBy)]
	[InlineData("decreasedBy", "2", ValueScanComparison.DecreasedBy)]
	public void Next_SavedBaseline_WaitsForRelativeComparisonWithoutChangingTheDefault(string comparison,
		string? value, ValueScanComparison expected)
	{
		SessionProbe probe = new(new Address(0x1111), "25", supportsDetails: true);
		using ScanTools tools = CreateTools([probe]);
		tools.First("test", value: "25", cancellationToken: Token);
		tools.SaveResults("test", BeforeBaseline, Token);

		ScanState result = tools.Next("test", value, comparison, savedResultName: BeforeBaseline, cancellationToken: Token);

		Assert.True(result.ResultsReady);
		Assert.Equal((expected, value), (probe.LastNext!.Value.Comparison, probe.LastNext.Value.Value?.Text));
		Assert.Equal(BeforeBaseline, probe.LastBaseline);
		Assert.Equal(0, probe.NextCalls);
		tools.Next("test", value, comparison, cancellationToken: Token);
		Assert.Equal(1, probe.NextCalls);
	}

	[Fact]
	public void Next_CallerCancelledAfterStart_StillWaitsForTheAcceptedComparison()
	{
		using CancellationTokenSource request = CancellationTokenSource.CreateLinkedTokenSource(Token);
		SessionProbe probe = new(new Address(0x1111), "25", supportsDetails: true)
		{
			OnStart = request.Cancel
		};
		using ScanTools tools = CreateTools([probe]);
		tools.First("test", value: "25", cancellationToken: Token);

		ScanState result = tools.Next("test", comparison: ChangedComparison, savedResultName: FirstScanBaseline,
			cancellationToken: request.Token);

		Assert.True(request.IsCancellationRequested);
		Assert.True(result.ResultsReady);
		Assert.Equal(FirstScanBaseline, probe.LastBaseline);
	}

	[Fact]
	public void Next_ClientReportsCancellationInsideStart_SettlesStartedComparisonBeforePropagating()
	{
		using CancellationTokenSource request = CancellationTokenSource.CreateLinkedTokenSource(Token);
		SessionProbe probe = new(new Address(0x1111), "25", supportsDetails: true)
		{
			OnStart = () =>
			{
				request.Cancel();
				throw new CheatEngineFailure(CheatEngineFailureKind.Cancelled, "ValueScans.StartNextScan",
					"Cancelled after start.", hostEffect: CheatEngineHostEffect.Started).ToException(request.Token);
			}
		};
		using ScanTools tools = CreateTools([probe]);
		tools.First("test", value: "25", cancellationToken: Token);

		Assert.Throws<CheatEngineOperationCanceledException>(() => tools.Next("test", comparison: ChangedComparison,
			savedResultName: FirstScanBaseline, cancellationToken: request.Token));

		Assert.Equal(ValueScanSessionState.ResultsReady, probe.State);
		Assert.Equal(FirstScanBaseline, probe.LastBaseline);
	}

	[Fact]
	public void Next_WaitFailsAfterStart_ReportsPartialEffectAndKeepsScannerForCleanup()
	{
		SessionProbe probe = new(new Address(0x1111), "25", supportsDetails: true)
		{
			RefuseWait = true
		};
		using ScanTools tools = CreateTools([probe]);
		tools.First("test", value: "25", cancellationToken: Token);

		ToolError error = Assert.Throws<CheatEngineToolException>(() =>
			tools.Next("test", comparison: ChangedComparison, savedResultName: FirstScanBaseline, cancellationToken: Token)).Error;

		Assert.Equal((ToolErrorKind.PartialEffect, ToolHostEffect.Started, false),
			(error.Kind, error.HostEffect, error.Retryable));
		Assert.Equal("Scanning", error.Details!.Value.GetProperty("state").GetString());
		Assert.Equal(FirstScanBaseline, error.Details.Value.GetProperty("savedResultName").GetString());
		Assert.True(tools.Delete("test", Token).Removed);
	}

	[Fact]
	public void IndependentDetails_MainAndMalformedArguments_AreRefusedBeforeUsingAnyScanner()
	{
		using ScanTools tools = CreateTools([]);

		AssertRefusal(ToolErrorKind.InvalidArgument, () => tools.SaveResults("main", "baseline", Token));
		AssertRefusal(ToolErrorKind.InvalidArgument, () => tools.GetDetails("main", cancellationToken: Token));
		AssertRefusal(ToolErrorKind.InvalidArgument, () => tools.Next(comparison: ChangedComparison,
			savedResultName: FirstScanBaseline, cancellationToken: Token));
		AssertRefusal(ToolErrorKind.InvalidArgument, () => tools.Next("test", "5",
			savedResultName: FirstScanBaseline, cancellationToken: Token));
		AssertRefusal(ToolErrorKind.InvalidArgument, () => tools.SaveResults("test", "fIrSt", Token));
		AssertRefusal(ToolErrorKind.InvalidArgument, () => tools.GetDetails("test", 0, Token));
		AssertRefusal(ToolErrorKind.InvalidArgument, () => tools.GetDetails("test", 257, Token));
		foreach (string name in new[] { "", "../other", "é", "tMp", "UNDO", "with spaces", new string('x', 65) })
		{
			AssertRefusal(ToolErrorKind.InvalidArgument, () => tools.SaveResults("test", name, Token));
			AssertRefusal(ToolErrorKind.InvalidArgument, () => tools.Next("test", comparison: ChangedComparison,
				savedResultName: name, cancellationToken: Token));
		}
	}

	[Fact]
	public void IndependentDetails_ResetAndRemoval_LeaveNoReusableBaselineOrImplicitSession()
	{
		SessionProbe probe = new(new Address(0x1111), "25", supportsDetails: true);
		using ScanTools tools = CreateTools([probe]);
		AssertRefusal(ToolErrorKind.NotFound, () => tools.SaveResults("test", SavedBaseline, Token));
		tools.First("test", value: "25", cancellationToken: Token);
		tools.SaveResults("test", SavedBaseline, Token);
		AssertRefusal(ToolErrorKind.HostRefused, () => tools.SaveResults("test", "Saved", Token));
		Assert.Single(probe.SavedNames);

		tools.Reset("test", Token);
		AssertRefusal(ToolErrorKind.InvalidState, () => tools.GetDetails("test", cancellationToken: Token));
		AssertRefusal(ToolErrorKind.InvalidState, () => tools.SaveResults("test", SavedBaseline, Token));
		tools.First("test", value: "25", cancellationToken: Token);
		AssertRefusal(ToolErrorKind.NotFound, () => tools.Next("test", comparison: ChangedComparison,
			savedResultName: SavedBaseline, cancellationToken: Token));
		Assert.Null(probe.LastBaseline);
		tools.Delete("test", Token);
		AssertRefusal(ToolErrorKind.NotFound, () => tools.GetDetails("test", cancellationToken: Token));
	}

	[Fact]
	public void SaveResults_AtCapacity_RefusesAdditionalSavesWithoutLosingNames()
	{
		SessionProbe probe = new(new Address(0x1111), "25", supportsDetails: true);
		using ScanTools tools = CreateTools([probe]);
		tools.First("test", value: "25", cancellationToken: Token);
		probe.SavedNames.AddRange(Enumerable.Range(1, 256).Select(static n => $"name{n}"));

		AssertRefusal(ToolErrorKind.LimitExceeded, () => tools.SaveResults("test", "extra", Token));
		Assert.Equal(64, tools.GetDetails("test", cancellationToken: Token).SavedResultNames.Length);
		ScanDetailsResult full = tools.GetDetails("test", 256, Token);
		Assert.Equal(256, full.SavedResultCount);
		Assert.False(full.NamesTruncated);
	}

	[Fact]
	public void IndependentDetails_BaseSession_RejectsOptionalOperationsAndStillSupportsOrdinaryScans()
	{
		SessionProbe probe = new(new Address(0x1111), "25");
		using ScanTools tools = CreateTools([probe]);
		tools.First("test", value: "25", cancellationToken: Token);

		AssertRefusal(ToolErrorKind.Unsupported, () => tools.SaveResults("test", BeforeBaseline, Token));
		AssertRefusal(ToolErrorKind.Unsupported, () => tools.GetDetails("test", cancellationToken: Token));
		AssertRefusal(ToolErrorKind.Unsupported, () => tools.Next("test", comparison: ChangedComparison,
			savedResultName: FirstScanBaseline, cancellationToken: Token));
		Assert.True(tools.Next("test", comparison: ChangedComparison, cancellationToken: Token).ResultsReady);
	}

	private static void AssertRefusal(ToolErrorKind kind, Action call)
	{
		ToolError error = Assert.Throws<CheatEngineToolException>(call).Error;
		Assert.Equal((kind, ToolHostEffect.NotStarted), (error.Kind, error.HostEffect));
	}

	private sealed partial class SessionProbe
	{
		public List<string> SavedNames
		{
			get;
		} = [];

		public string? LastBaseline
		{
			get;
			private set;
		}

		public Action? OnStart
		{
			get;
			init;
		}

		public bool RefuseWait
		{
			get;
			init;
		}

		private object? HandleDetails(MethodInfo method, object?[] arguments)
		{
			CancellationToken token = (CancellationToken) arguments[^1]!;
			token.ThrowIfCancellationRequested();
			switch (method.Name)
			{
				case "GetProgress":
					Assert.Equal(ValueScanSessionState.Scanning, State);
					return new ValueScanProgress(100, 25, 7);
				case "GetSummary":
					Assert.Equal(ValueScanSessionState.ResultsReady, State);
					return new ValueScanSummary(1, false, Value, false, "first");
				case "GetSavedResults":
					Assert.Equal(ValueScanSessionState.ResultsReady, State);
					return SavedNames.ToImmutableArray();
				case "SaveResults":
					string name = (string) arguments[0]!;
					if (SavedNames.Contains(name, StringComparer.OrdinalIgnoreCase))
					{
						throw new CheatEngineFailure(CheatEngineFailureKind.OperationRejected, "ValueScans.SaveResults",
							"Name taken.", hostEffect: CheatEngineHostEffect.NotStarted).ToException(token);
					}

					SavedNames.Add(name);
					return null;
				case "StartNextScan":
					string baseline = (string) arguments[1]!;
					if (baseline != FirstScanBaseline && !SavedNames.Contains(baseline, StringComparer.OrdinalIgnoreCase))
					{
						throw new CheatEngineFailure(CheatEngineFailureKind.NotFound, "ValueScans.StartNextScan",
							"No such comparison.", hostEffect: CheatEngineHostEffect.NotStarted).ToException(token);
					}

					LastBaseline = baseline;
					LastNext = (ValueScanNextRequest) arguments[0]!;
					State = ValueScanSessionState.Scanning;
					OnStart?.Invoke();
					return null;
				case "WaitForCompletion":
					Assert.Equal(ValueScanSessionState.Scanning, State);
					if (RefuseWait)
					{
						throw new CheatEngineFailure(CheatEngineFailureKind.OperationRejected, "ValueScans.WaitForCompletion",
							"Wait refused.", hostEffect: CheatEngineHostEffect.Started).ToException(token);
					}

					State = ValueScanSessionState.ResultsReady;
					return null;
				default:
					throw new XunitException($"Unexpected session call: {method.Name}.");
			}
		}
	}
}
