using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using CheatEngine.Mcp.Tests.Support;

namespace CheatEngine.Mcp.Tests.Contract;

/// <summary>Pins the reproduced upstream notices to the serviced runtime used by the Native AOT gateway.</summary>
public sealed class RuntimeNoticeTests
{
	[Theory]
	[InlineData("net11.0", "Microsoft.NETCore.App", "A24A85B4030816B0159A2D2708F603E93FC11F4A742644CAA8E7CF064C887F2C")]
	[InlineData("net11.0", "Microsoft.AspNetCore.App", "FBF3E414F381044D7D9B9150B6C6B0BFEB73924FA14221E528A1FB2155623281")]
	[InlineData("net10.0", "Microsoft.NETCore.App", "04095CF5CC6A471BDA71171804489ACAA7B1AFF88C689B2FD58F573D6C011C3E")]
	[InlineData("net10.0", "Microsoft.AspNetCore.App", "9C0268C3085D693279C6E75E2509E4C67D976170DBD4F886AACCBB163E345B9E")]
	public void RuntimeNotices_MatchServicedRuntimePacks(string target, string framework, string expectedSha256)
	{
		string root = RepositoryPaths.Root;
		string lockFile = target == "net11.0"
			? Path.Combine(root, "srcs", "CheatEngine.Mcp.Gateway", "packages.aot.lock.json")
			: Path.Combine(root, "eng", "locks", "net10", "CheatEngine.Mcp.Gateway.aot.lock.json");
		using JsonDocument aotLock = JsonDocument.Parse(File.ReadAllText(lockFile));
		string version = aotLock.RootElement.GetProperty("dependencies").GetProperty(target)
			.GetProperty("Microsoft.DotNet.ILCompiler").GetProperty("resolved").GetString()!;
		string notices = File.ReadAllText(Path.Combine(root, "THIRD-PARTY-NOTICES.md"))
			.Replace("\r\n", "\n", StringComparison.Ordinal);
		Assert.Contains($"| {framework} | {version} |", notices, StringComparison.Ordinal);
		int heading = notices.IndexOf($"### {framework} {version} component notices\n", StringComparison.Ordinal);
		Assert.True(heading >= 0, "The runtime notice section must match the AOT compiler's serviced runtime.");
		string fence = new('`', 8);
		string opening = fence + "text\n";
		int start = notices.IndexOf(opening, heading, StringComparison.Ordinal);
		Assert.True(start >= 0, "The upstream notice text must be reproduced in its fenced section.");
		start += opening.Length;
		int end = notices.IndexOf("\n" + fence, start, StringComparison.Ordinal);
		Assert.True(end > start, "The upstream component notices must not be empty.");
		string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(notices[start..end])));

		Assert.Equal(expectedSha256, digest);
	}
}
