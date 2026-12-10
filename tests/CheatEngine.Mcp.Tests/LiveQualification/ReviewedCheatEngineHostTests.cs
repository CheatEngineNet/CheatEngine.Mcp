using System.Security.Cryptography;
using System.Text;

using CheatEngine.Mcp.Tests.LiveQualification.Infrastructure;

namespace CheatEngine.Mcp.Tests.LiveQualification;

public sealed class ReviewedCheatEngineHostTests
{
	private const string Version = "8.0.0.1";
	private static readonly string HostHash = new('A', 64);
	private static readonly string ScriptHash = new('B', 64);
	private static readonly string HostJson = $$"""
		{
		  "hostFileVersion": "{{Version}}",
		  "hostSha256": "{{HostHash}}",
		  "autorunSha256": {
		    "celib.lua": "{{ScriptHash}}",
		    "monoscript.lua": "{{ScriptHash}}",
		    "SpeedhackV3.lua": "{{ScriptHash}}"
		  }
		}
		""";

	[Fact]
	public void Read_RequiresTheExactThreeReviewedScripts()
	{
		ReviewedCheatEngineHost host = ReviewedCheatEngineHost.Read(Encoding.UTF8.GetBytes(HostJson));

		Assert.Equal(ScriptHash, host.AutorunSha256["monoscript.lua"]);
		string unrelatedScript = HostJson.Replace("monoscript.lua", "other.lua", StringComparison.Ordinal);
		Assert.Throws<InvalidOperationException>(() => ReviewedCheatEngineHost.Read(Encoding.UTF8.GetBytes(unrelatedScript)));
	}

	[Fact]
	public void LoadForRun_RequiresTheReviewedBytesAndInstalledExecutableForSmoke()
	{
		string path = Path.GetTempFileName();
		try
		{
			byte[] json = Encoding.UTF8.GetBytes(HostJson);
			File.WriteAllBytes(path, json);
			Dictionary<string, string> variables = new()
			{
				[ReviewedCheatEngineHost.CandidatePathVariable] = path,
				[ReviewedCheatEngineHost.CandidateSha256Variable] = Convert.ToHexString(SHA256.HashData(json))
			};
			ReviewedCheatEngineHost Load(LiveQualificationScenario scenario, string installedHash) =>
				ReviewedCheatEngineHost.LoadForRun(Path.GetTempPath(), scenario, Version, installedHash, variables.GetValueOrDefault);

			Assert.Equal(HostHash, Load(LiveQualificationScenario.Smoke, HostHash).HostSha256);
			Assert.Throws<InvalidOperationException>(() => Load(LiveQualificationScenario.Mono, HostHash));
			Assert.Throws<InvalidOperationException>(() => Load(LiveQualificationScenario.Smoke, ScriptHash));

			File.AppendAllText(path, "\n");
			Assert.Throws<InvalidOperationException>(() => Load(LiveQualificationScenario.Smoke, HostHash));
		}
		finally
		{
			File.Delete(path);
		}
	}
}
