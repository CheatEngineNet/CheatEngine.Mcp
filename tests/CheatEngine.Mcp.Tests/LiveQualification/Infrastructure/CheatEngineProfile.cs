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
	/// <summary>Names the exact minimum and newest profiles when the installed executable matches their fingerprints.</summary>
	internal static CheatEngineProfile Installed(string hostSha256, string hostFileVersion)
	{
		string profile = (hostFileVersion, hostSha256) switch
		{
			("7.7.0.10621", "9727076DA50924E4A097B49A02155E4B34759269C3017FF31375364B8826EB4D") =>
				"ce-7.7.0.10621-x64-managed-hostfxr",
			("7.7.3.10978", "396AFC3B9FC399B8CA317584EB4252E926CD337F8D49CFF0D19E0EF19FEAE9AA") =>
				"ce-7.7.3.10978-x64-managed-hostfxr",
			_ => "mcp-installed-host"
		};
		return new CheatEngineProfile(profile, "cheatengine-x86_64.exe", hostSha256, hostFileVersion, "Amd64",
			new Dictionary<string, string>());
	}
}
