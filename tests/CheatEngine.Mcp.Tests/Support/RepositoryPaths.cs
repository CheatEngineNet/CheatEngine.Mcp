namespace CheatEngine.Mcp.Tests.Support;

internal static class RepositoryPaths
{
	internal static string Root
	{
		get;
	} = FindRoot();

	// Launch the gateway with its own runtime configuration and dependencies.
	internal static string GatewayExecutable => Path.Combine(Root, "artifacts", "bin", "CheatEngine.Mcp.Gateway",
		new DirectoryInfo(AppContext.BaseDirectory).Name, "CheatEngine.Mcp.Gateway.exe");

	internal static void CopyExampleSettings(string pluginDirectory)
	{
		const string file = "appsettings.json";
		File.Copy(Path.Combine(Root, "src", "CheatEngine.Mcp.Plugin", file), Path.Combine(pluginDirectory, file));
	}

	private static string FindRoot()
	{
		DirectoryInfo? directory = new(AppContext.BaseDirectory);
		while (directory is not null)
		{
			if (File.Exists(Path.Combine(directory.FullName, "CheatEngine.Mcp.slnx")))
			{
				return directory.FullName;
			}

			directory = directory.Parent;
		}

		throw new DirectoryNotFoundException("Could not find repository root from test output directory.");
	}
}
