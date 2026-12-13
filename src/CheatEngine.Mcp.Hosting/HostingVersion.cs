namespace CheatEngine.Mcp.Hosting;

/// <summary>Reports the hosting assembly's release for discovery and both ends of the MCP handshake.</summary>
internal static class HostingVersion
{
	internal static readonly string Current = typeof(HostingVersion).Assembly.GetName().Version?.ToString()
		?? throw new InvalidOperationException("The MCP hosting assembly has no version.");
}
