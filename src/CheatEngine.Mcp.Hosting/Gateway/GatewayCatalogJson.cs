using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

#if NET10_0
using ModelContextProtocol; // .NET 10 gets the typed metadata lookup from the MCP SDK.
#endif
using ModelContextProtocol.Protocol;

namespace CheatEngine.Mcp.Hosting.Gateway;

/// <summary>Shares read-only protocol metadata across the gateway catalogs, never their mutable entries.</summary>
internal static class GatewayCatalogJson
{
	private static readonly JsonSerializerOptions Options = CheatEngineMcpJson.CreateOptions(new CheatEngineMcpPrimitiveOptions());

	internal static JsonTypeInfo<Tool> ToolMetadata => Options.GetTypeInfo<Tool>();

	/// <summary>Detaches all protocol fields, including nested annotations and extension data, before routing.</summary>
	internal static T Clone<T>(T value)
	{
		JsonTypeInfo<T> metadata = Options.GetTypeInfo<T>();
		return JsonSerializer.SerializeToElement(value, metadata).Deserialize(metadata)!;
	}
}
