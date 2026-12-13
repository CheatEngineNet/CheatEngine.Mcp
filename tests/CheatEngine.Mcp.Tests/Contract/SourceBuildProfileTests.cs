using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Xml.Linq;

using CheatEngine.Mcp.Tests.Support;

namespace CheatEngine.Mcp.Tests.Contract;

/// <summary>Exercises source dependency boundaries without restoring or compiling fixture projects.</summary>
public sealed class SourceBuildProfileTests
{
	// Child dotnet processes resolve global.json from their working directory.
	private static string SdkDirectory => Environment.Version.Major == 10
		? Path.Combine(RepositoryPaths.Root, "eng", "dotnet10")
		: RepositoryPaths.Root;

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task PluginCompilerReferences_MixedDependencyLayouts_ResolveAllSixProjects(bool sdkInSrc, bool clientInSrc)
	{
		string root = Directory.CreateTempSubdirectory("CheatEngine.Mcp.CompilerLayout-").FullName;
		try
		{
			string sdk = Path.Combine(root, "externals", "CheatEngine.SDK");
			string client = Path.Combine(root, "externals", "CheatEngine.Client");
			string analyzers = Path.Combine(sdk, sdkInSrc ? "src" : "analyzers");
			string sdkGenerators = Path.Combine(sdk, sdkInSrc ? "src" : "source-generators");
			string clientGenerators = Path.Combine(client, clientInSrc ? "src" : "source-generators");
			WriteEmptyProject(sdk, "src/CheatEngine.SDK/build/CheatEngine.SDK.props");
			WriteEmptyProject(client, "src/CheatEngine.Client.Hosting/buildTransitive/CheatEngine.Client.Hosting.props");
			WriteEmptyProject(client, "src/CheatEngine.Client.Hosting/CheatEngine.Client.Hosting.csproj");
			WriteCompilerProject(analyzers, "CheatEngine.SDK.Analyzers");
			WriteCompilerProject(analyzers, "CheatEngine.SDK.Analyzers.CodeFixes");
			WriteCompilerProject(sdkGenerators, "CheatEngine.SDK.SourceGenerators.EntryPoint");
			WriteCompilerProject(sdkGenerators, "CheatEngine.SDK.SourceGenerators.LuaBindings");
			WriteCompilerProject(sdkGenerators, "CheatEngine.SDK.SourceGenerators.Shared");
			WriteCompilerProject(clientGenerators, "CheatEngine.Client.SourceGenerators.Lua");

			string eng = Path.Combine(RepositoryPaths.Root, "eng");
			const string target = "InspectCompilerProjects";
			XDocument fixture = new(new XElement("Project",
				new XElement("PropertyGroup", new XElement("RepoRoot", root + Path.DirectorySeparatorChar)),
				new XElement("Import", new XAttribute("Project", Path.Combine(eng, "SourceDependencies.props"))),
				new XElement("Import", new XAttribute("Project", Path.Combine(eng, "SourcePlugin.props"))),
				new XElement("Target", new XAttribute("Name", target),
					new XElement("Error", new XAttribute("Condition", "!Exists('%(ProjectReference.FullPath)')"),
						new XAttribute("Text", "Missing compiler project %(ProjectReference.Identity)")),
					new XElement("Message", new XAttribute("Importance", "high"),
						new XAttribute("Text", "CompilerProjects=@(ProjectReference->Count())")))));
			(int exitCode, string output) = await RunProfileAsync(fixture, target);
			Assert.True(exitCode == 0, output);
			Assert.Contains("CompilerProjects=6", output, StringComparison.Ordinal);
		}
		finally
		{
			await TestDirectory.DeleteAsync(root);
		}
	}

	private static void WriteCompilerProject(string directory, string name) =>
		WriteEmptyProject(directory, Path.Combine(name, name + ".csproj"));

	private static void WriteEmptyProject(string directory, string relativePath)
	{
		string path = Path.Combine(directory, relativePath);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, "<Project />");
	}

	[Theory]
	[InlineData("Debug")]
	[InlineData("Release")]
	public async Task SourceReferencesUseOnePlatformAndConfigurationForDirectAndTransitiveDependencies(string configuration)
	{
		string root = Directory.CreateTempSubdirectory("CheatEngine.Mcp.SourceConfiguration-").FullName;
		try
		{
			string project = Path.Combine(root, "Configuration.proj");
			XDocument fixture = new(new XElement("Project",
				new XElement("PropertyGroup", new XElement("Configuration", configuration)),
				new XElement("ItemGroup",
					new XElement("ProjectReference", new XAttribute("Include", "externals/CheatEngine.SDK/Engine.csproj"),
						new XElement("AdditionalProperties", "Existing=preserved")),
					new XElement("ProjectReference", new XAttribute("Include", "Unrelated.csproj"))),
				new XElement("Import", new XAttribute("Project", Path.Combine(RepositoryPaths.Root, "Directory.Build.targets"))),
				new XElement("Target", new XAttribute("Name", "IncludeTransitiveProjectReferences"),
					new XElement("ItemGroup",
						new XElement("ProjectReference", new XAttribute("Include", "externals/CheatEngine.Client/Core.csproj"),
							new XElement("AdditionalProperties", "Existing=preserved")))),
				new XElement("Target", new XAttribute("Name", "AssignProjectConfiguration"))));
			fixture.Save(project);
			ProcessStartInfo start = new("dotnet")
			{
				WorkingDirectory = SdkDirectory,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			};
			string[] arguments = ["msbuild", project, "-t:AssignProjectConfiguration", "-getItem:ProjectReference",
				"-nologo", "-verbosity:quiet", "-nodeReuse:false"];
			foreach (string argument in arguments)
			{
				start.ArgumentList.Add(argument);
			}

			using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
			deadline.CancelAfter(TimeSpan.FromSeconds(30));
			using Process process = Process.Start(start)!;
			Task<string> stdout = process.StandardOutput.ReadToEndAsync(deadline.Token);
			Task<string> stderr = process.StandardError.ReadToEndAsync(deadline.Token);
			try
			{
				await process.WaitForExitAsync(deadline.Token);
				string output = await stdout;
				Assert.True(process.ExitCode == 0, output + await stderr);
				JsonArray references = JsonNode.Parse(output)!["Items"]!["ProjectReference"]!.AsArray();
				Assert.Equal(3, references.Count);
				foreach (int index in new[] { 0, 2 })
				{
					JsonNode reference = references[index]!;
					Assert.Equal("Platform=AnyCPU", reference["SetPlatform"]!.GetValue<string>());
					Assert.Equal($"Configuration={configuration}", reference["SetConfiguration"]!.GetValue<string>());
					Assert.Equal("Existing=preserved;ShouldUnsetParentConfigurationAndPlatform=false",
						reference["AdditionalProperties"]!.GetValue<string>());
				}

				Assert.Null(references[1]!["SetPlatform"]);
				Assert.Null(references[1]!["SetConfiguration"]);
				Assert.Null(references[1]!["AdditionalProperties"]);
			}
			finally
			{
				if (!process.HasExited)
				{
					process.Kill(true);
					await process.WaitForExitAsync(CancellationToken.None);
				}
			}
		}
		finally
		{
			await TestDirectory.DeleteAsync(root);
		}
	}

	[Theory]
	[InlineData(true, false, "CEMCP003")]
	[InlineData(false, true, null)]
	[InlineData(false, false, null)]
	public async Task LibraryProfileRejectsDeclaredSdkReferencesButAllowsInheritedReferences(bool direct,
		bool transitive, string? diagnostic)
	{
		const string sdkProject = "CheatEngine.SDK.Engine.csproj";
		XDocument fixture = new(new XElement("Project",
			new XElement("ItemGroup", direct
				? new XElement("ProjectReference", new XAttribute("Include", sdkProject)) : null),
			new XElement("Import", new XAttribute("Project", Path.Combine(RepositoryPaths.Root, "Directory.Build.targets"))),
			new XElement("Target", new XAttribute("Name", "AddInheritedReferences"),
				new XAttribute("BeforeTargets", "CeMcpVerifyPluginProfile"),
				new XElement("ItemGroup", transitive
					? new XElement("ProjectReference", new XAttribute("Include", sdkProject)) : null))));
		(int exitCode, string output) = await RunProfileAsync(fixture, "CeMcpVerifyPluginProfile");
		AssertProfile(exitCode, output, diagnostic);
	}

	[Theory]
	[InlineData(true, true, false, null, "false/false")]
	[InlineData(true, false, false, "CEMCP005", null)]
	[InlineData(false, false, false, null, "true/true")]
	[InlineData(false, true, true, "CEMCP005", null)]
	public async Task AotReferenceException_IsExplicitAndRequiresAspNetCore(bool optedIn, bool framework, bool directDisable,
		string? diagnostic, string? expectedProfile)
	{
		XDocument fixture = new(new XElement("Project",
			new XElement("PropertyGroup",
				new XElement("CeMcpProductProject", "true"), new XElement("IsAotCompatible", "true"),
				new XElement("VerifyReferenceAotCompatibility", directDisable ? "false" : "true"),
				new XElement("VerifyReferenceTrimCompatibility", directDisable ? "false" : "true"),
				new XElement("CeMcpUseAspNetCoreReferenceCompatibilityException", optedIn ? "true" : "false")),
			new XElement("ItemGroup", framework
				? new XElement("FrameworkReference", new XAttribute("Include", "Microsoft.AspNetCore.App")) : null),
			new XElement("Import", new XAttribute("Project", Path.Combine(RepositoryPaths.Root, "Directory.Build.targets"))),
			new XElement("Target", new XAttribute("Name", "InspectProfile"),
				new XAttribute("DependsOnTargets", "CeMcpVerifyAotProfile"),
				new XElement("Message", new XAttribute("Importance", "high"),
					new XAttribute("Text", "ReferenceProfile=$(VerifyReferenceAotCompatibility)/$(VerifyReferenceTrimCompatibility)")))));
		(int exitCode, string output) = await RunProfileAsync(fixture, "InspectProfile");
		AssertProfile(exitCode, output, diagnostic);
		if (expectedProfile is not null)
		{
			Assert.Contains("ReferenceProfile=" + expectedProfile, output, StringComparison.Ordinal);
		}
	}

	private static void AssertProfile(int exitCode, string output, string? diagnostic)
	{
		if (diagnostic is null)
		{
			Assert.True(exitCode == 0, output);
		}
		else
		{
			Assert.NotEqual(0, exitCode);
			Assert.Contains(diagnostic, output, StringComparison.Ordinal);
		}
	}

	private static async Task<(int ExitCode, string Output)> RunProfileAsync(XDocument fixture, string target)
	{
		string root = Directory.CreateTempSubdirectory("CheatEngine.Mcp.SourceProfile-").FullName;
		try
		{
			string project = Path.Combine(root, "Profile.proj");
			fixture.Save(project);
			ProcessStartInfo start = new("dotnet")
			{
				WorkingDirectory = SdkDirectory,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			};
			string binlog = Path.Combine(RepositoryPaths.Root, "artifacts", "log", $"source-profile-{Guid.NewGuid():N}.binlog");
			string[] arguments = ["msbuild", project, "-t:" + target, "-nologo", "-verbosity:minimal", "-bl:" + binlog];
			foreach (string argument in arguments)
			{
				start.ArgumentList.Add(argument);
			}
			using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
			deadline.CancelAfter(TimeSpan.FromSeconds(30));
			using Process process = Process.Start(start)!;
			Task<string> stdout = process.StandardOutput.ReadToEndAsync(deadline.Token);
			Task<string> stderr = process.StandardError.ReadToEndAsync(deadline.Token);
			try
			{
				await process.WaitForExitAsync(deadline.Token);
				return (process.ExitCode, await stdout + await stderr);
			}
			finally
			{
				if (!process.HasExited)
				{
					process.Kill(true);
					await process.WaitForExitAsync(CancellationToken.None);
				}
			}
		}
		finally
		{
			await TestDirectory.DeleteAsync(root);
		}
	}
}
