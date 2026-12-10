using System.Runtime.Versioning;

namespace CheatEngine.Mcp.Tests.LiveQualification.Infrastructure;

/// <summary>The exact Cheat Engine installation a live run qualifies against.</summary>
/// <param name="Profile">The profile id a qualification result names.</param>
/// <param name="HostExecutable">The file name of the host executable.</param>
/// <param name="HostSha256">The upper-case SHA-256 of the host executable.</param>
/// <param name="HostFileVersion">The file version resource of the host executable.</param>
/// <param name="HostMachine">The COFF machine of the host executable.</param>
/// <param name="TargetSha256">The disposable targets, by file name, with their upper-case SHA-256.</param>
[SupportedOSPlatform("windows")]
internal sealed record CheatEngineProfile(
	string Profile,
	string HostExecutable,
	string HostSha256,
	string HostFileVersion,
	string HostMachine,
	IReadOnlyDictionary<string, string> TargetSha256)
{
	/// <summary>Names the exact reviewed profile when the installed executable matches its fingerprint.</summary>
	internal static CheatEngineProfile Installed(string hostSha256, string hostFileVersion, ReviewedCheatEngineHost reviewed)
	{
		string profile = hostFileVersion == reviewed.HostFileVersion && hostSha256 == reviewed.HostSha256
			? $"ce-{hostFileVersion}-x64-managed-hostfxr"
			: "mcp-installed-host";
		return new CheatEngineProfile(profile, "cheatengine-x86_64.exe", hostSha256, hostFileVersion, "Amd64",
			new Dictionary<string, string>());
	}
}
