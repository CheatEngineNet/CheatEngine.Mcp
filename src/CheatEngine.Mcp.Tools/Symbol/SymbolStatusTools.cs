using System.Collections.Immutable;
using System.ComponentModel;

using CheatEngine.Client.Inspection;
using CheatEngine.Client.Results;
using CheatEngine.Mcp.Core.Contract;
using CheatEngine.SDK.Engine.Inspection;

using ModelContextProtocol.Server;

namespace CheatEngine.Mcp.Tools.Symbol;

/// <summary>Observes the symbol handler without resolving addresses or waiting for providers.</summary>
[McpServerToolType]
public sealed class SymbolStatusTools
{
	private const int MaximumLists = 128;
	private const int MaximumLabelLength = 512;
	private readonly ToolDispatch _dispatch;
	private readonly IInspectionDetailsClient? _details;

	/// <summary>Creates a reader for one activation. Construction does no host work.</summary>
	/// <param name="dispatch">The activation's dispatch facade.</param>
	/// <param name="details">The activation's typed inspection service, if available.</param>
	public SymbolStatusTools(ToolDispatch dispatch, IInspectionDetailsClient? details = null)
	{
		ArgumentNullException.ThrowIfNull(dispatch);
		_dispatch = dispatch;
		_details = details;
	}

	/// <summary>Reads symbol readiness and optionally copies the registered list labels and process identifiers.</summary>
	/// <param name="listLimit">Zero to skip list enumeration or a maximum of 1 through 128 lists.</param>
	/// <param name="cancellationToken">The request's cancellation token.</param>
	/// <returns>The handler's readiness and any requested list metadata, without symbol contents.</returns>
	[McpServerTool(Name = CheatEngineToolNames.SymbolGetStatus, Title = "Check symbol readiness", ReadOnly = true,
		Destructive = false, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
	[McpMeta(McpDispatchClass.MetaKey, McpDispatchClass.Short)]
	[Description(
		"Check whether Cheat Engine's symbol handler has finished loading without waiting. Independent providers may still be loading. Optionally include registered symbol list names and process IDs. No symbol definitions or addresses are read. The call fails if the requested list limit is exceeded or a name exceeds 512 characters.")]
	public SymbolStatusResult GetStatus(
		[Description("0 skips registered lists. Set 1 to 128 to include all lists up to this limit.")]
		int listLimit = 0,
		CancellationToken cancellationToken = default)
	{
		if (listLimit < 0)
		{
			throw CheatEngineToolException.InvalidArgument("listLimit", "must be zero or positive.");
		}

		if (listLimit > MaximumLists)
		{
			throw CheatEngineToolException.LimitExceeded("listLimit", $"accepts at most {MaximumLists} lists.");
		}

		IInspectionDetailsClient details = _details ?? throw CheatEngineToolException.Unsupported(
			"Symbol status is unavailable in this plugin activation.", CheatEngineToolNames.SymbolGetStatus);
		return _dispatch.Run(CheatEngineToolNames.SymbolGetStatus, token =>
		{
			token.ThrowIfCancellationRequested();
			bool loaded = details.GetSymbolsLoaded(token);
			if (listLimit == 0)
			{
				return new SymbolStatusResult(loaded);
			}

			token.ThrowIfCancellationRequested();
			return new SymbolStatusResult(loaded, ReadLists(details, listLimit, token));
		}, cancellationToken);
	}

	private static SymbolListSummary[] ReadLists(IInspectionDetailsClient details, int limit,
		CancellationToken cancellationToken)
	{
		ImmutableArray<RegisteredSymbolListInfo> lists;
		try
		{
			lists = details.GetRegisteredSymbolLists(new InspectionCollectionRequest(limit), cancellationToken);
		}
		catch (CheatEngineOperationException exception)
			when (exception.Failure.Kind is CheatEngineFailureKind.ResultLimitExceeded)
		{
			// A complete snapshot has no offset. The generic paging hint would send callers in the wrong direction.
			ToolError error = ToolFailureMapping.Map(exception.Failure, false);
			throw new CheatEngineToolException(error with
			{
				Hint = "Increase listLimit up to 128, or use listLimit=0 for readiness only."
			}, exception);
		}

		if (lists.IsDefault || lists.Length > limit)
		{
			throw new CheatEngineToolException(new ToolError(ToolErrorKind.HostRefused,
				"Cheat Engine returned invalid registered list metadata.", CheatEngineToolNames.SymbolGetStatus,
				ToolHostEffect.Completed, false));
		}

		SymbolListSummary[] summaries = new SymbolListSummary[lists.Length];
		for (int index = 0; index < lists.Length; index++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			RegisteredSymbolListInfo list = lists[index];
			if (list.Name is { Length: > MaximumLabelLength })
			{
				throw new CheatEngineToolException(new ToolError(ToolErrorKind.LimitExceeded,
					$"A registered symbol list name exceeds {MaximumLabelLength} characters.",
					CheatEngineToolNames.SymbolGetStatus, ToolHostEffect.Completed, false,
					"Use listLimit=0 to read only the symbol handler's readiness."));
			}

			summaries[index] = new SymbolListSummary(list.Name, list.ProcessId);
		}

		return summaries;
	}
}
