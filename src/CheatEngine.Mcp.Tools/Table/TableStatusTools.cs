using System.ComponentModel;
using System.Text;

using CheatEngine.Client.Results;
using CheatEngine.Client.Tables;
using CheatEngine.Mcp.Core.Contract;
using CheatEngine.SDK.Engine.Tables;

using ModelContextProtocol.Server;

namespace CheatEngine.Mcp.Tools.Table;

/// <summary>Reads the current table without opening a file or exposing an embedded stream.</summary>
[McpServerToolType]
public sealed class TableStatusTools(ToolDispatch dispatch, ITableDetailsClient? details = null)
{
	private static readonly UTF8Encoding StrictUtf8 = new(false, true);

	/// <summary>Reads the format version and optionally looks up one embedded file by its exact name.</summary>
	[McpServerTool(Name = CheatEngineToolNames.TableGetStatus, Title = "Get loaded table status", ReadOnly = true,
		Destructive = false, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
	[McpMeta(McpDispatchClass.MetaKey, McpDispatchClass.Short)]
	[Description(
		"Read the last loaded table format version from Cheat Engine. Supply attachmentName to check whether a named " +
		"embedded file exists and will be omitted on save. This does not read the file contents or open a table. " +
		"Use table_inspect for a saved table on disk.")]
	public TableStatus GetStatus(
		[Description("Exact embedded file name, up to 4096 UTF-8 bytes. Omit to read only the table version.")]
		string? attachmentName = null,
		CancellationToken cancellationToken = default)
	{
		if (attachmentName is not null)
		{
			ValidateName(attachmentName);
		}

		ITableDetailsClient reader = details ?? throw CheatEngineToolException.Unsupported(
			"The current Client activation does not provide table metadata.", CheatEngineToolNames.TableGetStatus);
		return dispatch.Run(CheatEngineToolNames.TableGetStatus, token =>
		{
			int version = reader.GetLoadedTableVersion(token);
			if (attachmentName is null)
			{
				return new TableStatus(version);
			}

			if (reader.TryFindAttachment(attachmentName, out TableAttachmentInfo file, out CheatEngineFailure failure, token))
			{
				return new TableStatus(version, true, file.Name, file.DoNotSave);
			}

			return failure.Kind == CheatEngineFailureKind.NotFound
				? new TableStatus(version, false)
				: throw CheatEngineToolException.FromFailure(failure, dispatch.Client.Stopping.IsCancellationRequested);
		}, cancellationToken);
	}

	private static void ValidateName(string name)
	{
		if (string.IsNullOrWhiteSpace(name) || name.Contains('\0'))
		{
			throw CheatEngineToolException.InvalidArgument("attachmentName", "Supply a nonblank name without NUL characters.");
		}

		try
		{
			if (name.Length > CheatTableFiles.MaximumAttachmentNameBytes ||
				StrictUtf8.GetByteCount(name) > CheatTableFiles.MaximumAttachmentNameBytes)
			{
				throw CheatEngineToolException.LimitExceeded("attachmentName", "The name exceeds 4096 UTF-8 bytes.");
			}
		}
		catch (EncoderFallbackException)
		{
			throw CheatEngineToolException.InvalidArgument("attachmentName", "Supply a valid Unicode name.");
		}
	}
}

/// <summary>Copied metadata for the table in the current Cheat Engine instance.</summary>
public sealed record TableStatus(
	[property: Description("Format version of the last loaded table. Zero can be a host default.")]
	int TableVersion,
	[property: Description("Whether the named file exists. Omitted when no lookup was requested.")]
	bool? AttachmentFound = null,
	[property: Description("The stored file name when found.")]
	string? AttachmentName = null,
	[property: Description("True when Cheat Engine will omit the file on save. Only present for a found file.")]
	bool? DoNotSave = null);
