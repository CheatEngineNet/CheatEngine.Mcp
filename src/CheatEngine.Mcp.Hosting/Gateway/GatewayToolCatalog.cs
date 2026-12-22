using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

using CheatEngine.Mcp.Core.Contract;

using ModelContextProtocol.Protocol;

namespace CheatEngine.Mcp.Hosting.Gateway;

/// <summary>The gateway's tool list: <c>instance_list</c>, then the composed backend tools with a routing argument.</summary>
internal sealed class GatewayToolCatalog(GatewayPrimitiveCatalog primitives)
{
	/// <summary>The gateway-local discovery tool.</summary>
	internal const string InstanceListToolName = GatewayInstanceTool.Name;

	/// <summary>The routing argument every backend tool gains.</summary>
	internal const string InstanceIdArgumentName = "instanceId";

	/// <summary>The routing argument's description, repeated in every routed tool, so it stays short.</summary>
	internal const string InstanceIdDescription = $"Instance id from {CheatEngineToolNames.InstanceList}.";

	private readonly Lazy<Listing> _listing = new(() => new Listing(Create(primitives.Catalog)));

	/// <summary>Every tool, <c>instance_list</c> first.</summary>
	internal IReadOnlyList<Tool> Tools => _listing.Value.Tools;

	/// <summary>A compact, deterministic index of the actual gateway tool names, grouped by domain.</summary>
	internal string Navigation => _listing.Value.Navigation;

	/// <summary>Whether a tool name is one of the routed backend tools.</summary>
	/// <param name="name">The requested tool name.</param>
	/// <returns><see langword="true" /> for a backend tool.</returns>
	internal bool IsRouted(string name)
	{
		return _listing.Value.Routed.Contains(name);
	}

	/// <summary>Builds the listing from a manifest without constructing any primitive.</summary>
	/// <param name="manifest">The routed composition.</param>
	/// <returns><c>instance_list</c>, then the backend tools in name order.</returns>
	internal static IReadOnlyList<Tool> Create(CheatEngineMcpPrimitiveOptions manifest)
	{
		return Create(McpPrimitiveCatalog.Create(manifest));
	}

	/// <summary>Builds the listing from a schema-only catalog.</summary>
	/// <param name="catalog">The routed composition's catalog.</param>
	/// <returns><c>instance_list</c>, then the backend tools in name order.</returns>
	internal static IReadOnlyList<Tool> Create(McpPrimitiveCatalog catalog)
	{
		List<Tool> tools = [GatewayInstanceTool.CreateProtocolTool()];
		tools.AddRange(catalog.Tools.Select(AddRoutingArgument));
		return tools;
	}

	/// <summary>
	///     Clones a backend tool through its JSON form, so every field survives, including ones a later SDK adds, and
	///     puts the required routing argument first in <c>properties</c> and <c>required</c>.
	/// </summary>
	/// <param name="tool">The backend tool.</param>
	/// <returns>The routed tool.</returns>
	internal static Tool AddRoutingArgument(Tool tool)
	{
		JsonTypeInfo<Tool> typeInfo = GatewayCatalogJson.ToolMetadata;
		// JSON Schema property names are ordinal even when the protocol serializer reads members case-insensitively.
		JsonObject node = JsonObject.Create(JsonSerializer.SerializeToElement(tool, typeInfo))!;
		JsonObject schema = node["inputSchema"] as JsonObject ?? new JsonObject { ["type"] = "object" };
		if (schema["properties"] is not JsonObject properties)
		{
			properties = new JsonObject();
			schema["properties"] = properties;
		}

		properties.Remove(InstanceIdArgumentName);
		properties.Insert(0, InstanceIdArgumentName,
			new JsonObject { ["type"] = "string", ["description"] = InstanceIdDescription });

		if (schema["required"] is not JsonArray required)
		{
			required = new JsonArray();
			schema["required"] = required;
		}

		for (int index = required.Count - 1; index >= 0; index--)
		{
			if (required[index] is JsonValue name && name.TryGetValue(out string? text) &&
				string.Equals(text, InstanceIdArgumentName, StringComparison.Ordinal))
			{
				required.RemoveAt(index);
			}
		}

		required.Insert(0, JsonValue.Create(InstanceIdArgumentName));
		if (schema.Parent is null)
		{
			node["inputSchema"] = schema;
		}

		return node.Deserialize(typeInfo)!;
	}

	private static string CreateNavigation(IReadOnlyList<Tool> tools)
	{
		const string header = "# Cheat Engine tool navigation\n\n" +
			"Every name is from the gateway's current tool catalog. This is a compact index, not a feature-availability check.\n" +
			"Use tools/list for full descriptions and arguments, and cheatengine://docs/tool-map for workflow guidance.\n" +
			"Check the selected instance's runtime capabilities and settings before invoking tools.\n\n";
		return header + string.Join("\n", tools.Select(static tool => tool.Name)
			.GroupBy(Domain, StringComparer.Ordinal)
			.OrderBy(static group => group.Key, StringComparer.Ordinal)
			.Select(static group => $"- **{group.Key}**: " +
				string.Join(", ", group.Order(StringComparer.Ordinal).Select(static name => $"`{name}`")))) + "\n";
	}

	private static string Domain(string name)
	{
		if (string.Equals(name, InstanceListToolName, StringComparison.Ordinal))
		{
			return "gateway";
		}

		int separator = name.IndexOf('_', StringComparison.Ordinal);
		return separator > 0 ? name[..separator] : "other";
	}

	private sealed class Listing(IReadOnlyList<Tool> tools)
	{
		internal IReadOnlyList<Tool> Tools
		{
			get;
		} = tools;

		internal string Navigation
		{
			get;
		} = CreateNavigation(tools);

		internal FrozenSet<string> Routed
		{
			get;
		} = tools.Where(static tool => tool.Name != InstanceListToolName).Select(static tool => tool.Name)
			.ToFrozenSet(StringComparer.Ordinal);
	}
}
