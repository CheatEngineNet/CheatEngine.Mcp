using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CheatEngine.Mcp.Tests.LiveQualification.Infrastructure;

internal sealed record ReviewedCheatEngineHost(string HostFileVersion, string HostSha256,
	IReadOnlyDictionary<string, string> AutorunSha256)
{
	internal const string BaselineFile = "eng/CheatEngineSmokeHost.json";
	internal const string CandidatePathVariable = "CHEATENGINE_MCP_LIVE_QUALIFICATION_REVIEWED_HOST";
	internal const string CandidateSha256Variable = "CHEATENGINE_MCP_LIVE_QUALIFICATION_REVIEWED_HOST_SHA256";

	private static readonly string[] AutorunNames = ["celib.lua", "monoscript.lua", "SpeedhackV3.lua"];
	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
	};

	internal static ReviewedCheatEngineHost LoadForRun(string repository, LiveQualificationScenario scenario,
		string installedVersion, string installedSha256, Func<string, string?> variable)
	{
		string? candidatePath = variable(CandidatePathVariable);
		string? candidateSha256 = variable(CandidateSha256Variable);
		if (candidatePath is null && candidateSha256 is null)
		{
			return Read(File.ReadAllBytes(Path.Combine(repository, BaselineFile)));
		}

		if (scenario != LiveQualificationScenario.Smoke || candidatePath is null ||
			!Path.IsPathFullyQualified(candidatePath) || !IsSha256(candidateSha256))
		{
			throw new InvalidOperationException("A reviewed host candidate requires an absolute path, its SHA-256, and the smoke scenario.");
		}

		byte[] candidate = File.ReadAllBytes(candidatePath);
		if (!string.Equals(candidateSha256, Convert.ToHexString(SHA256.HashData(candidate)), StringComparison.Ordinal))
		{
			throw new InvalidOperationException("The host candidate differs from the reviewed SHA-256.");
		}

		ReviewedCheatEngineHost host = Read(candidate);
		if (host.HostFileVersion != installedVersion || host.HostSha256 != installedSha256)
		{
			throw new InvalidOperationException("The installed executable differs from the reviewed host candidate.");
		}
		return host;
	}

	internal static ReviewedCheatEngineHost Read(ReadOnlySpan<byte> json)
	{
		ReviewedCheatEngineHost? host = JsonSerializer.Deserialize<ReviewedCheatEngineHost>(json, JsonOptions);
		if (host is null || !Version.TryParse(host.HostFileVersion, out Version? version) ||
			version < new Version(7, 7) || version.Revision < 0 || !IsSha256(host.HostSha256) ||
			host.AutorunSha256 is null || host.AutorunSha256.Count != AutorunNames.Length ||
			AutorunNames.Any(name => !host.AutorunSha256.TryGetValue(name, out string? hash) || !IsSha256(hash)))
		{
			throw new InvalidOperationException("The reviewed host must identify Cheat Engine 7.7 or later and all three smoke autorun scripts by SHA-256.");
		}

		return host;
	}

	private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitUpper);
}
