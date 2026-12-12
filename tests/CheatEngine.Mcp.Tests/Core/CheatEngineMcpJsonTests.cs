using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using CheatEngine.Mcp.Core.Contract;
using CheatEngine.Mcp.Tests.Support;

using Microsoft.Extensions.AI;

using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace CheatEngine.Mcp.Tests.Core;

/// <summary>The composed serializer options: resolver order and generated metadata only.</summary>
public sealed class CheatEngineMcpJsonTests
{
	private static readonly CheatEngineMcpPrimitiveOptions Manifest = TestMcpPipeline.ProbeManifest;

	[Fact]
	public void Options_ContainNoReflectionResolver()
	{
		JsonSerializerOptions options = CheatEngineMcpJson.CreateOptions(Manifest);

		IJsonTypeInfoResolver[] resolvers = CheatEngineMcpJson.Flatten(options.TypeInfoResolverChain).ToArray();
		Assert.DoesNotContain(resolvers, static resolver => resolver is DefaultJsonTypeInfoResolver);
		Assert.DoesNotContain(options.Converters, static converter => converter is JsonStringEnumConverter);
		Assert.True(options.IsReadOnly);
	}

	[Fact]
	public void DefaultMcpOptions_NestTheReflectionResolverBelowTheTopLevel()
	{
		// Flattening is required because a top-level scan of the SDK chain never sees the reflection resolver.
		Assert.DoesNotContain(McpJsonUtilities.DefaultOptions.TypeInfoResolverChain,
			static resolver => resolver is DefaultJsonTypeInfoResolver);
		Assert.Contains(CheatEngineMcpJson.Flatten(McpJsonUtilities.DefaultOptions.TypeInfoResolverChain),
			static resolver => resolver is DefaultJsonTypeInfoResolver);
	}

	[Fact]
	public void Options_UnregisteredType_IsNotResolved()
	{
		JsonSerializerOptions options = CheatEngineMcpJson.CreateOptions(Manifest);

		Assert.False(options.TryGetTypeInfo(typeof(UnregisteredProbe), out _));
	}

	[Fact]
	public void Options_ContractManifestAndSdkCatalogTypes_AreResolved()
	{
		JsonSerializerOptions options = CheatEngineMcpJson.CreateOptions(Manifest);

		AssertMetadata<ToolErrorEnvelope>(options);
		AssertMetadata<ContractProbeResult>(options);
		AssertMetadata<CallToolResult>(options);
		AssertMetadata<ChatOptions>(options);
		AssertMetadata<Tool>(options);
		AssertMetadata<Prompt>(options);
		AssertMetadata<Resource>(options);
		AssertMetadata<ResourceTemplate>(options);
	}

	private static void AssertMetadata<T>(JsonSerializerOptions options)
	{
#if NET11_0_OR_GREATER
		Assert.True(options.TryGetTypeInfo<T>(out JsonTypeInfo<T>? metadata));
#else
		Assert.True(options.TryGetTypeInfo(typeof(T), out JsonTypeInfo? metadata));
#endif
		Assert.Same(options.GetTypeInfo<T>(), metadata);
	}

	[Fact]
	public void Options_ResolverChain_StartsWithCoreThenTheManifest()
	{
		JsonSerializerOptions options = CheatEngineMcpJson.CreateOptions(Manifest);

		Assert.Same(CoreJsonContext.Default, options.TypeInfoResolverChain[0]);
		Assert.Same(TestJsonContext.Default, options.TypeInfoResolverChain[1]);
	}

	[Fact]
	public void AddJsonTypeInfoResolver_SameInstanceTwice_IsRecordedOnce()
	{
		CheatEngineMcpPrimitiveOptions manifest = CheatEngineMcpComposition.CreateManifest(CheatEngineMcpMode.Backend,
			static builder => builder.AddJsonTypeInfoResolver(TestJsonContext.Default)
				.AddJsonTypeInfoResolver(TestJsonContext.Default));

		Assert.Same(TestJsonContext.Default, Assert.Single(manifest.JsonResolvers));
	}

	[Fact]
	public void Catalog_DescribesRegisteredRecords()
	{
		string description = JsonSerializer.Serialize(McpPrimitiveCatalog.Create(Manifest).Tools,
			McpJsonUtilities.DefaultOptions.GetTypeInfo<Tool[]>());

		Assert.Contains(ContractProbeTool.ConvertName, description, StringComparison.Ordinal);
	}

	/// <summary>A type no resolver of the manifest knows.</summary>
	/// <param name="Value">A value.</param>
	public sealed record UnregisteredProbe(int Value);
}
