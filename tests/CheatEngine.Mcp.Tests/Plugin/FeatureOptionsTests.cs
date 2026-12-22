using System.Text.Json;

using CheatEngine.Client.Assembly;
using CheatEngine.Client.Hosting;
using CheatEngine.Client.Lua;
using CheatEngine.Mcp.Core.Features;
using CheatEngine.Mcp.Plugin;
using CheatEngine.Mcp.Plugin.Logging;
using CheatEngine.Mcp.Tests.Support;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CheatEngine.Mcp.Tests.Plugin;

/// <summary>The plugin composition reads the switches once and drives the Client opt-ins and the gates from them.</summary>
[Collection(nameof(SerialTestGroup))]
public sealed class FeatureOptionsTests
{
	[Theory]
	[InlineData(true, true, true, true, "Custom")]
	[InlineData(false, true, false, true, "Custom")]
	[InlineData(true, false, true, false, "Custom")]
	[InlineData(false, false, false, false, "Custom")]
	[InlineData(true, true, true, true, "Restricted")]
	[InlineData(false, false, false, false, "restricted")]
	public void ClientOptIns_FollowTheSameFeatureInstance(bool enableLua, bool enableAssembler,
		bool enableCodeExecution, bool enableKernel, string profile)
	{
		string dataDirectory = Path.Combine(Path.GetTempPath(), $"CheatEngine.Mcp.Tests-{Guid.NewGuid():N}");
		Directory.CreateDirectory(dataDirectory);
		using PluginLogSink log = new();
		try
		{
			File.WriteAllText(Path.Combine(dataDirectory, McpPluginConfigurationBuilderExtensions.SettingsFileName),
				JsonSerializer.Serialize(new
				{
					Mcp = new
					{
						CapabilityProfile = profile,
						EnableUnsafeLua = enableLua,
						EnableAutoAssembler = enableAssembler,
						EnableTargetCodeExecution = enableCodeExecution,
						EnableKernelAccess = enableKernel
					}
				}));
			CheatEnginePluginBuilder builder = TestPluginBuilder.Create();
			using ConfigurationManager configuration = builder.Configuration;

			builder.AddCheatEngineMcp(new McpPluginEnvironment(dataDirectory, static _ => null), log);

			ServiceDescriptor registration = Assert.Single(builder.Services,
				static descriptor => descriptor.ServiceType == typeof(IOptions<McpFeatureOptions>));
			McpFeatureOptions features =
				Assert.IsAssignableFrom<IOptions<McpFeatureOptions>>(registration.ImplementationInstance).Value;
			Assert.DoesNotContain(builder.Services, static descriptor =>
				descriptor.ServiceType == typeof(IConfigureOptions<McpFeatureOptions>));
			bool restricted = string.Equals(profile, "Restricted", StringComparison.OrdinalIgnoreCase);
			Assert.Equal(restricted, features.IsRestrictedProfile);
			Assert.Equal((!restricted && enableLua, !restricted && enableAssembler,
					!restricted && enableCodeExecution, !restricted && enableKernel),
				(features.EnableUnsafeLua, features.EnableAutoAssembler, features.EnableTargetCodeExecution,
					features.EnableKernelAccess));
			Assert.Equal(features.EnableUnsafeLua,
				builder.Services.Any(static descriptor => descriptor.ServiceType == typeof(IUnsafeLuaClient)));
			Assert.Equal(features.EnableAutoAssembler,
				builder.Services.Any(static descriptor => descriptor.ServiceType == typeof(IAutoAssemblerClient)));
			Assert.Contains(builder.Services, static descriptor =>
				descriptor.ServiceType == typeof(McpFeatureGate) && descriptor.Lifetime == ServiceLifetime.Scoped);
			Assert.Contains(builder.Services, static descriptor =>
				descriptor.ServiceType == typeof(ToolDispatch) && descriptor.Lifetime == ServiceLifetime.Scoped);
		}
		finally
		{
			Directory.Delete(dataDirectory, true);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("0")]
	[InlineData("unsupported")]
	public void ReadFeatureOptions_InvalidProfile_IsRejected(string profile)
	{
		using ConfigurationManager configuration = new();
		configuration["Mcp:CapabilityProfile"] = profile;

		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() =>
			CheatEngineMcpPluginBuilderExtensions.ReadFeatureOptions(configuration));
		Assert.Equal("Mcp:CapabilityProfile must be Custom or Restricted.", failure.Message);
	}

	[Fact]
	public void ReadFeatureOptions_NonScalarProfile_IsRejected()
	{
		using ConfigurationManager configuration = new();
		configuration["Mcp:CapabilityProfile:Nested"] = "Restricted";

		Assert.Throws<InvalidOperationException>(() =>
			CheatEngineMcpPluginBuilderExtensions.ReadFeatureOptions(configuration));
	}

	[Fact]
	public void ReadFeatureOptions_AbsentSection_EnablesEverySwitch()
	{
		using ConfigurationManager configuration = new();

		McpFeatureOptions features = CheatEngineMcpPluginBuilderExtensions.ReadFeatureOptions(configuration);

		Assert.Equal(new McpFeatureSummary(true, true, true, true),
			new McpFeatureGate(Options.Create(features)).Snapshot());
	}
}
