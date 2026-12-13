using System.Collections.Immutable;
using System.ComponentModel;

using CheatEngine.Client.Results;
using CheatEngine.Client.Scanning;
using CheatEngine.Mcp.Core.Contract;

using ModelContextProtocol.Server;

namespace CheatEngine.Mcp.Tools.Scan;

public sealed partial class ScanTools
{
	private const int MaximumNames = 256;
	private const string IndependentScanner = "An existing independent scanner name. The visible main scanner is excluded.";

	/// <summary>Saves a named comparison for one completed independent scan.</summary>
	[McpServerTool(Name = CheatEngineToolNames.ScanSaveResults, Title = "Save scan baseline", ReadOnly = false,
		Destructive = false, Idempotent = false, OpenWorld = false, UseStructuredContent = true)]
	[McpMeta(McpDispatchClass.MetaKey, McpDispatchClass.HostScan)]
	[Description(
		"Save a completed independent scan for comparison with scan_next. Names belong to this scanner until reset or deletion. Up to 256 names including FIRST if listed. Saving can block Cheat Engine while it copies results to temporary storage.")]
	public ScanSaveResult SaveResults(
		[Description(IndependentScanner)] string scannerName,
		[Description(
			"A new name of 1 to 64 ASCII letters, digits, underscores or hyphens. Names are case-insensitive. FIRST, TMP and UNDO are reserved.")]
		string savedResultName,
		CancellationToken cancellationToken = default)
	{
		CheckIndependent(scannerName);
		CheckSavedName(savedResultName);
		if (savedResultName.Equals("FIRST", StringComparison.OrdinalIgnoreCase))
		{
			throw CheatEngineToolException.InvalidArgument("savedResultName", "FIRST is reserved for comparison.");
		}

		return _dispatch.Run(CheatEngineToolNames.ScanSaveResults, token =>
		{
			IValueScanDetailsSession session = RequireDetails(Find(scannerName));
			if (session.State != ValueScanSessionState.ResultsReady)
			{
				throw CheatEngineToolException.InvalidState("The named scanner has no results to save.", NoResultsHint);
			}

			if (session.GetSavedResults(token).Length >= MaximumNames)
			{
				throw CheatEngineToolException.LimitExceeded("savedResultName",
					"the named scanner already holds 256 comparison names.");
			}

			session.SaveResults(savedResultName, token);
			return new ScanSaveResult(scannerName, savedResultName);
		}, cancellationToken);
	}

	/// <summary>Reads a bounded sample or summary from an existing independent scan.</summary>
	[McpServerTool(Name = CheatEngineToolNames.ScanGetDetails, Title = "Get independent scan details", ReadOnly = true,
		Destructive = false, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
	[McpMeta(McpDispatchClass.MetaKey, McpDispatchClass.Short)]
	[Description(
		"Read completed scan metadata and saved comparison names without reading any match rows. Independent scans normally run synchronously. If a scan is still running, only progress counters are available.")]
	public ScanDetailsResult GetDetails(
		[Description(IndependentScanner)] string scannerName,
		[Description("Maximum saved names to return, 1 to 256.")] int maximumNames = 64,
		CancellationToken cancellationToken = default)
	{
		CheckIndependent(scannerName);
		if (maximumNames is < 1 or > MaximumNames)
		{
			throw CheatEngineToolException.InvalidArgument("maximumNames", "must be between 1 and 256.");
		}

		return _dispatch.Run(CheatEngineToolNames.ScanGetDetails, token =>
		{
			IValueScanDetailsSession session = RequireDetails(Find(scannerName));
			ValueScanSessionState state = session.State;
			if (state == ValueScanSessionState.Scanning)
			{
				ValueScanProgress sample = session.GetProgress(token);
				return new ScanDetailsResult(scannerName, state.ToString(), [], null, false,
					Progress: new ScanProgress(sample.TotalAddressesToScan, sample.CurrentlyScanned, sample.ResultsFound));
			}

			if (state != ValueScanSessionState.ResultsReady)
			{
				throw CheatEngineToolException.InvalidState("The named scanner has no results to describe.", NoResultsHint);
			}

			ValueScanSummary summary = session.GetSummary(token);
			ImmutableArray<string> names = session.GetSavedResults(token);
			return new ScanDetailsResult(scannerName, state.ToString(), [.. names.Take(maximumNames)],
				names.Length, names.Length > maximumNames, new ScanSummary(summary.FoundCount,
					summary.LastScanWasRegionScan, summary.LastScanValue, summary.ValueTruncated, summary.LastScanType));
		}, cancellationToken);
	}

	private ScanState NarrowWithBaseline(string scannerName, IValueScanDetailsSession session,
		ValueScanNextRequest request, string savedResultName, CancellationToken cancellationToken)
	{
		// Once the comparison starts, only activation shutdown can interrupt the wait and final count.
		CancellationToken stopping = _dispatch.Client.Stopping;
		try
		{
			session.StartNextScan(request, savedResultName, cancellationToken);
		}
		catch (CheatEngineOperationCanceledException cancellation) when (
			cancellation.Failure.HostEffect == CheatEngineHostEffect.Started &&
			session.State == ValueScanSessionState.Scanning && !stopping.IsCancellationRequested)
		{
			// Client can observe cancellation just after the host accepts the comparison.
			FinishComparison(scannerName, session, savedResultName, stopping);
			throw;
		}

		return FinishComparison(scannerName, session, savedResultName, stopping);
	}

	private ScanState FinishComparison(string scannerName, IValueScanDetailsSession session, string savedResultName,
		CancellationToken stopping)
	{
		try
		{
			session.WaitForCompletion(stopping);
			return Describe(scannerName, session, stopping);
		}
		catch (Exception exception) when (exception is CheatEngineClientException or OperationCanceledException)
		{
			ValueScanSessionState state = session.State;
			throw CheatEngineToolException.PartialEffect(
				"The saved comparison started but its final result could not be reported.",
				state == ValueScanSessionState.ResultsReady ? ToolHostEffect.Completed : ToolHostEffect.Started,
				new ScanBaselineFailure(scannerName, savedResultName, state.ToString()),
				ScanJsonContext.Default.ScanBaselineFailure,
				hint: "Check scan_get_status before retrying. Release an unfinished scanner with scan_delete.");
		}
	}

	private static IValueScanDetailsSession RequireDetails(IValueScanSession session)
	{
		return session as IValueScanDetailsSession ?? throw CheatEngineToolException.Unsupported(
			"This Client session does not support scan details or saved comparisons.");
	}

	private static void CheckIndependent(string scannerName)
	{
		CheckName(scannerName);
		if (scannerName == MainScanner)
		{
			throw CheatEngineToolException.InvalidArgument("scannerName", "use an independent scanner name.");
		}
	}

	private static void CheckBaseline(string scannerName, string savedResultName, ValueScanComparison comparison)
	{
		CheckIndependent(scannerName);
		CheckSavedName(savedResultName);
		if (comparison is < ValueScanComparison.Increased or > ValueScanComparison.Unchanged)
		{
			throw CheatEngineToolException.InvalidArgument("savedResultName",
				"requires changed, unchanged, increased, decreased, increasedBy or decreasedBy.");
		}
	}

	private static void CheckSavedName(string? name)
	{
		if (name is not { Length: > 0 and <= 64 } ||
			name.Equals("TMP", StringComparison.OrdinalIgnoreCase) || name.Equals("UNDO", StringComparison.OrdinalIgnoreCase) ||
			name.Any(static c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')))
		{
			throw CheatEngineToolException.InvalidArgument("savedResultName",
				"use 1 to 64 ASCII letters, digits, underscores or hyphens. TMP and UNDO are reserved.");
		}
	}
}
