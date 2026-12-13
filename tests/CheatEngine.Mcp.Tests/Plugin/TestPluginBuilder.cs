using System.Globalization;
using System.Reflection;

using CheatEngine.Client.Hosting;
using CheatEngine.Mcp.Plugin;

namespace CheatEngine.Mcp.Tests.Plugin;

internal static class TestPluginBuilder
{
	/// <summary>Creates the Client builder without a live activation. The caller owns its configuration.</summary>
	internal static CheatEnginePluginBuilder Create()
	{
		return (CheatEnginePluginBuilder) Activator.CreateInstance(
			typeof(CheatEnginePluginBuilder), BindingFlags.Instance | BindingFlags.NonPublic, null,
			[typeof(CheatEngineMcpPlugin).Assembly, null], CultureInfo.InvariantCulture)!;
	}
}
