using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Xml.Linq;

using CheatEngine.Mcp.Tests.Support;

namespace CheatEngine.Mcp.Tests.Contract;

/// <summary>Exercises cumulative live-evidence boundaries through the real report script and reviewed maps.</summary>
public sealed class AllToolQualificationReportTests
{
	private const string GatewayTestPrefix = "CheatEngine.Mcp.Tests.Hosting.AllToolGatewayQualificationTests.";

	[Fact]
	public async Task Report_RoutingSelectors_PreserveExactPrefixAndDuplicateEvidence()
	{
		await using ReportFixture fixture = new();
		const string empty = GatewayTestPrefix + "InstanceList_EmptyRegistry_ReturnsLocalEmptyDiscoveryResult";
		const string published = GatewayTestPrefix + "InstanceList_PublishedDoubles_ReturnsBothVerifiedInstancesWithoutTokens";
		const string missing = GatewayTestPrefix + "CallTool_MissingInstanceId_RejectsEveryBackendToolBeforeAnyBackendContact(tool: \"runtime_get_info\")";
		const string unknown = GatewayTestPrefix + "CallTool_UnknownInstanceId_RejectsEveryBackendToolWithoutFallback(tool: \"runtime_get_info\")";
		const string stale = GatewayTestPrefix + "CallTool_StaleIdentity_RejectsEveryBackendToolBeforeMutation(tool: \"runtime_get_info\")";
		const string routes = GatewayTestPrefix + "CallTool_TwoInstances_RoutesEveryBackendToolWithOnlyInstanceIdRemoved(tool: \"runtime_get_info\")";
		const string prefixes = GatewayTestPrefix + "CallTool_MissingInstanceId_RejectsEveryBackendToolBeforeAnyBackendContact(tool: \"table_inspect\")";

		fixture.ReplaceGatewayCases(new Dictionary<string, string[]>(StringComparer.Ordinal)
		{
			[empty] = [empty + "(fixture)"],
			[published] = [published.ToUpperInvariant()],
			[missing] = [missing, missing + "(fixture)"],
			[unknown] = [unknown, unknown],
			[stale] = [stale.ToUpperInvariant() + "(fixture)"],
			[routes] = [routes + "(fixture)"],
			[prefixes] = [prefixes + "(first)", prefixes + "(second)"]
		});

		RunResult run = await fixture.RunAsync();

		Assert.Equal(0, run.ExitCode);
		JsonObject report = fixture.ReadReport();
		Assert.False(report["routingComplete"]!.GetValue<bool>());
		Assert.Equal(["Passed", "Passed"], Tool(report, "instance_list")["routingCases"]!.AsArray()
			.Select(static row => row!["outcome"]!.GetValue<string>()));
		Assert.Equal(["MissingOrDuplicate", "MissingOrDuplicate", "MissingOrDuplicate", "Passed"],
			Tool(report, "runtime_get_info")["routingCases"]!.AsArray()
				.Select(static row => row!["outcome"]!.GetValue<string>()));
		Assert.Equal("MissingOrDuplicate",
			Tool(report, "table_inspect")["routingCases"]![0]!["outcome"]!.GetValue<string>());
	}

	[Fact]
	public async Task Report_PassingNativeGatewayDiscovery_VerifiesOnlyGatewayLocalEvidence()
	{
		await using ReportFixture fixture = new();
		string session = fixture.CreateSession("gateway-discovery", ["gateway_instances"]);

		RunResult run = await fixture.RunAsync(session);

		Assert.Equal(0, run.ExitCode);
		JsonObject gateway = Tool(fixture.ReadReport(), "instance_list");
		Assert.Equal("verified", gateway["live"]!.GetValue<string>());
		Assert.Equal("gateway_discovery", gateway["liveEvidence"]!["scope"]!.GetValue<string>());
		Assert.Equal("Local gateway discovery only; no backend behavior applies.", gateway["remaining"]!.GetValue<string>());
		Assert.Empty(gateway["adapterEvidence"]!.AsArray());
		Assert.Equal("not_verified", Tool(fixture.ReadReport(), "process_create")["live"]!.GetValue<string>());
	}

	[Fact]
	public async Task Report_NoCleanupReceiptMapping_MarksCleanupNotApplicable()
	{
		await using ReportFixture fixture = new();
		string session = fixture.CreateSession("read-only", ["live_workflow_gates"]);

		RunResult run = await fixture.RunAsync(session);

		Assert.Equal(0, run.ExitCode);
		JsonObject tool = Tool(fixture.ReadReport(), "runtime_get_info");
		Assert.Equal("verified", tool["live"]!.GetValue<string>());
		JsonObject liveEvidence = tool["liveEvidence"]!.AsObject();
		Assert.Equal("none", liveEvidence["cleanupReceipt"]!.GetValue<string>());
		JsonObject sessionEvidence = liveEvidence["sessions"]!.AsArray().Single()!.AsObject();
		Assert.True(sessionEvidence["receiptPresent"]!.GetValue<bool>());
		Assert.False(sessionEvidence["cleanupRequired"]!.GetValue<bool>());
		Assert.False(sessionEvidence["cleanupReceiptPresent"]!.GetValue<bool>());
		Assert.True(sessionEvidence["cleanupSatisfied"]!.GetValue<bool>());
	}

	[Fact]
	public async Task Report_DisjointPassingSameBundleSessions_VerifiesTheirReceiptUnion()
	{
		await using ReportFixture fixture = new();
		string first = fixture.CreateSession("first", ["all_tools_process_create", "live_process_create_cleanup"]);
		string second = fixture.CreateSession("second", ["all_tools_dotnet_get_object", "live_managed_object_cleanup"]);

		RunResult run = await fixture.RunAsync(first, second);

		Assert.Equal(0, run.ExitCode);
		JsonObject report = fixture.ReadReport();
		Assert.Null(report["liveSession"]);
		Assert.Equal(2, report["liveSessions"]!.AsArray().Count);
		Assert.Equal("verified", Tool(report, "process_create")["live"]!.GetValue<string>());
		Assert.Equal("verified", Tool(report, "dotnet_get_object")["live"]!.GetValue<string>());
		Assert.Equal("The listed native case passed on the recorded bundle; wider behavior and environment coverage remain unverified.",
			Tool(report, "process_create")["remaining"]!.GetValue<string>());
		Assert.Equal("Native success, side effects and cleanup on the exact product bundle remain unverified.",
			Tool(report, "mono_attach")["remaining"]!.GetValue<string>());
		Assert.Equal(2, Tool(report, "process_create")["liveEvidence"]!["sessions"]!.AsArray().Count);
	}

	[Theory]
	[InlineData("instance_list", "safe_gate")]
	[InlineData("process_create", "gateway_discovery")]
	public async Task Report_GatewayAndBackendScopesCannotBeInterchanged(string name, string scope)
	{
		await using ReportFixture fixture = new();
		fixture.ChangeLiveScope(name, scope);
		string session = fixture.CreateSession("invalid-gateway-scope", ["gateway_instances"]);

		RunResult run = await fixture.RunAsync(session);

		Assert.NotEqual(0, run.ExitCode);
		Assert.Contains("Only instance_list uses the gateway_discovery live scope.", run.Output);
	}

	[Fact]
	public async Task Report_ReceiptAndCleanupInDifferentSessions_DoesNotPoolEvidence()
	{
		await using ReportFixture fixture = new();
		string receipt = fixture.CreateSession("receipt", ["all_tools_process_create"]);
		string cleanup = fixture.CreateSession("cleanup", ["live_process_create_cleanup"]);

		RunResult run = await fixture.RunAsync(receipt, cleanup);

		Assert.Equal(0, run.ExitCode);
		Assert.Equal("not_verified", Tool(fixture.ReadReport(), "process_create")["live"]!.GetValue<string>());
	}

	[Fact]
	public async Task Report_DuplicateReceiptOrCleanupInPassingSession_RemainsUnverified()
	{
		await using ReportFixture fixture = new();
		string duplicateReceipt = fixture.CreateSession("duplicate-receipt",
			["all_tools_process_create", "all_tools_process_create", "live_process_create_cleanup"]);
		string duplicateCleanup = fixture.CreateSession("duplicate-cleanup",
			["all_tools_process_create", "live_process_create_cleanup", "live_process_create_cleanup"]);

		RunResult run = await fixture.RunAsync(duplicateReceipt, duplicateCleanup);

		Assert.Equal(0, run.ExitCode);
		Assert.Equal("not_verified", Tool(fixture.ReadReport(), "process_create")["live"]!.GetValue<string>());
	}

	[Fact]
	public async Task Report_FailedAndDiagnosticSessions_DoNotOverridePassingEvidence()
	{
		await using ReportFixture fixture = new();
		string passing = fixture.CreateSession("passing", ["all_tools_process_create", "live_process_create_cleanup"]);
		string failed = fixture.CreateSession("failed", ["all_tools_dotnet_get_object", "live_managed_object_cleanup"], passed: false);
		string diagnostic = fixture.CreateSession("diagnostic", ["all_tools_dotnet_get_type"], diagnosticOnly: true);
		string diagnosticDuplicate = fixture.CreateSession("diagnostic-duplicate", ["all_tools_process_create", "live_process_create_cleanup"], diagnosticOnly: true);

		RunResult run = await fixture.RunAsync(passing, failed, diagnostic, diagnosticDuplicate);

		Assert.Equal(0, run.ExitCode);
		JsonObject report = fixture.ReadReport();
		Assert.Equal("verified", Tool(report, "process_create")["live"]!.GetValue<string>());
		Assert.Equal("observed_in_failed_session", Tool(report, "dotnet_get_object")["live"]!.GetValue<string>());
		Assert.Equal("diagnostic_only", Tool(report, "dotnet_get_type")["live"]!.GetValue<string>());
		foreach (string name in new[] { "dotnet_get_object", "dotnet_get_type" })
		{
			Assert.Equal("Native success, side effects and cleanup on the exact product bundle remain unverified.",
				Tool(report, name)["remaining"]!.GetValue<string>());
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Report_LegacyDispatchDiagnosticMarkerWithoutTrueFlag_RemainsDiagnosticOnly(bool writesFalseFlag)
	{
		await using ReportFixture fixture = new();
		JsonObject summaryFields = new()
		{
			["dispatch_diagnostic_case"] = new JsonObject
			{
				["case"] = "NamedScanThenAob",
				["step"] = "completed"
			}
		};
		string summary = fixture.CreateSession("legacy-dispatch-diagnostic", ["all_tools_dotnet_get_type"],
			diagnosticOnly: writesFalseFlag ? false : null, additionalSummaryFields: summaryFields);

		RunResult run = await fixture.RunAsync(summary);

		Assert.Equal(0, run.ExitCode);
		JsonObject tool = Tool(fixture.ReadReport(), "dotnet_get_type");
		Assert.Equal("diagnostic_only", tool["live"]!.GetValue<string>());
		Assert.False(tool["liveEvidence"]!["sessions"]![0]!["passed"]!.GetValue<bool>());
		Assert.True(tool["liveEvidence"]!["sessions"]![0]!["diagnosticOnly"]!.GetValue<bool>());
	}

	[Theory]
	[InlineData("duplicate path", "Duplicate live summary path")]
	[InlineData("duplicate run", "Duplicate live runId")]
	[InlineData("product mismatch", "different candidate bundles")]
	[InlineData("plugin mismatch", "different candidate bundles")]
	[InlineData("gateway mismatch", "different candidate bundles")]
	public async Task Report_InvalidLiveSessionSet_RejectsBeforeWritingReport(string condition, string message)
	{
		await using ReportFixture fixture = new();
		string first = fixture.CreateSession("first", []);
		string second = condition == "duplicate path" ? first : fixture.CreateSession(
			condition == "duplicate run" ? "first" : "second", [], passed: condition != "plugin mismatch",
			diagnosticOnly: condition == "product mismatch",
			productVersion: condition == "product mismatch" ? "2.0.1" : "2.0.0",
			pluginSha256: condition == "plugin mismatch" ? new string('C', 64) : new string('A', 64),
			gatewaySha256: condition == "gateway mismatch" ? new string('D', 64) : new string('B', 64));

		RunResult run = await fixture.RunAsync(first, second);

		Assert.NotEqual(0, run.ExitCode);
		Assert.Contains(message, run.Output, StringComparison.OrdinalIgnoreCase);
		Assert.False(File.Exists(fixture.ReportPath));
	}

	[Theory]
	[InlineData("plugin")]
	[InlineData("gateway")]
	public async Task Report_NonSha256CandidateIdentity_RejectsSession(string field)
	{
		await using ReportFixture fixture = new();
		string summary = fixture.CreateSession("invalid-" + field, [],
			pluginSha256: field == "plugin" ? "not-a-hash" : new string('A', 64),
			gatewaySha256: field == "gateway" ? "not-a-hash" : new string('B', 64));

		RunResult run = await fixture.RunAsync(summary);

		Assert.NotEqual(0, run.ExitCode);
		Assert.Contains("invalid selected_distribution." + field + "Sha256", run.Output, StringComparison.Ordinal);
		Assert.False(File.Exists(fixture.ReportPath));
	}

	[Fact]
	public async Task Report_SingleLiveSummary_PreservesCompatibilityProjection()
	{
		await using ReportFixture fixture = new();
		string summary = fixture.CreateSession("single", ["all_tools_process_create", "live_process_create_cleanup"]);

		RunResult run = await fixture.RunSingleAsync(summary);

		Assert.Equal(0, run.ExitCode);
		JsonObject report = fixture.ReadReport();
		Assert.Equal("single", report["liveSession"]!["runId"]!.GetValue<string>());
		Assert.Single(report["liveSessions"]!.AsArray());
	}

	[Fact]
	public async Task Report_SingleAndCumulativeLiveSummarySwitches_RejectsAmbiguousInput()
	{
		await using ReportFixture fixture = new();
		string summary = fixture.CreateSession("single", []);

		RunResult run = await fixture.RunBothAsync(summary);

		Assert.NotEqual(0, run.ExitCode);
		Assert.Contains("either LiveSummary or LiveSummaries", run.Output, StringComparison.Ordinal);
		Assert.False(File.Exists(fixture.ReportPath));
	}

	[Fact]
	public async Task Report_WithoutLiveSummary_PreservesPortableReport()
	{
		await using ReportFixture fixture = new();

		RunResult run = await fixture.RunAsync();

		Assert.Equal(0, run.ExitCode);
		JsonObject report = fixture.ReadReport();
		Assert.Null(report["liveSession"]);
		Assert.Empty(report["liveSessions"]!.AsArray());
	}

	private static JsonObject Tool(JsonObject report, string name) => report["tools"]!.AsArray()
		.Select(static node => node!.AsObject()).Single(tool => tool["name"]!.GetValue<string>() == name);

	private sealed record RunResult(int ExitCode, string Output);

	private sealed class ReportFixture : IAsyncDisposable
	{
		private readonly string _root = Path.Combine(RepositoryPaths.Root, "artifacts", "test-results", "all-tool-report",
			Guid.NewGuid().ToString("N"));

		internal ReportFixture()
		{
			Directory.CreateDirectory(_root);
			GatewayTrx = Path.Combine(_root, "gateway.trx");
			InvocationScriptPath = Path.Combine(_root, "invoke-report.ps1");
			File.WriteAllText(GatewayTrx, GatewayTrxXml());
			File.WriteAllText(InvocationScriptPath, InvocationScript);
		}

		private string GatewayTrx
		{
			get;
		}
		private string InvocationScriptPath
		{
			get;
		}
		internal string ReportPath => Path.Combine(_root, "report", "tool-results.json");
		private string? _liveEvidencePath;

		internal void ChangeLiveScope(string name, string scope)
		{
			JsonObject map = JsonNode.Parse(File.ReadAllText(Path.Combine(RepositoryPaths.Root, "docs", "qualification",
				"all-tools", "live-evidence.json")))!.AsObject();
			map["tools"]!.AsArray().Single(entry => entry!["name"]!.GetValue<string>() == name)!["scope"] = scope;
			_liveEvidencePath = Path.Combine(_root, "live-evidence.json");
			File.WriteAllText(_liveEvidencePath, map.ToJsonString());
		}

		internal void ReplaceGatewayCases(IReadOnlyDictionary<string, string[]> replacements)
		{
			XDocument report = XDocument.Load(GatewayTrx);
			XElement root = report.Root!;
			XElement results = root.Element(root.Name.Namespace + "Results")!;
			foreach ((string original, string[] replacementsForCase) in replacements)
			{
				XElement result = results.Elements().Single(row => (string?) row.Attribute("testName") == original);
				result.ReplaceWith(replacementsForCase.Select(name =>
					new XElement(result.Name, new XAttribute("testName", name), new XAttribute("outcome", "Passed"))));
			}
			report.Save(GatewayTrx);
		}

		internal string CreateSession(string runId, IReadOnlyList<string> receipts, bool passed = true,
			bool? diagnosticOnly = false, string productVersion = "2.0.0", string? pluginSha256 = null,
			string? gatewaySha256 = null, JsonObject? additionalSummaryFields = null)
		{
			string directory = Path.Combine(_root, runId + "-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(directory);
			JsonObject summary = new()
			{
				["schema"] = "cheatengine-mcp-live-multi-instance/v1",
				["runId"] = runId,
				["passed"] = passed,
				["userStateRestored"] = true,
				["sourceInstallationUnchanged"] = true,
				["cleanupFailures"] = new JsonArray(),
				["selected_distribution"] = new JsonObject
				{
					["productVersion"] = productVersion,
					["pluginSha256"] = pluginSha256 ?? new string('A', 64),
					["gatewaySha256"] = gatewaySha256 ?? new string('B', 64)
				},
				["host"] = new JsonObject()
			};
			if (diagnosticOnly is { } isDiagnostic)
			{
				summary["diagnosticOnly"] = isDiagnostic;
			}
			if (additionalSummaryFields is not null)
			{
				foreach ((string name, JsonNode? value) in additionalSummaryFields)
				{
					summary[name] = value?.DeepClone();
				}
			}
			string summaryPath = Path.Combine(directory, "summary.json");
			File.WriteAllText(summaryPath, summary.ToJsonString());
			File.WriteAllLines(Path.Combine(directory, "receipts.jsonl"), receipts.Select(static name =>
				new JsonObject { ["name"] = name }.ToJsonString()));
			return summaryPath;
		}

		internal async Task<RunResult> RunSingleAsync(string summary) => await RunCoreAsync(summary, null);

		internal async Task<RunResult> RunAsync(params string[] summaries)
		{
			return await RunCoreAsync(null, summaries);
		}

		internal async Task<RunResult> RunBothAsync(string summary) =>
			await RunCoreAsync(summary, [summary]);

		private async Task<RunResult> RunCoreAsync(string? liveSummary, IReadOnlyList<string>? liveSummaries)
		{
			string configuration = Path.Combine(_root, Guid.NewGuid().ToString("N") + ".json");
			JsonObject invocation = new()
			{
				["script"] = Path.Combine(RepositoryPaths.Root, "eng", "Write-AllToolQualificationReport.ps1"),
				["gatewayTrx"] = GatewayTrx,
				["outputDirectory"] = Path.GetDirectoryName(ReportPath)!
			};
			if (liveSummary is not null)
			{
				invocation["liveSummary"] = liveSummary;
			}
			if (liveSummaries is not null)
			{
				invocation["liveSummaries"] = new JsonArray(liveSummaries.Select(static value => (JsonNode?) JsonValue.Create(value)).ToArray());
			}
			if (_liveEvidencePath is not null)
			{
				invocation["liveEvidencePath"] = _liveEvidencePath;
			}
			File.WriteAllText(configuration, invocation.ToJsonString());
			ProcessStartInfo start = new("pwsh")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				WorkingDirectory = RepositoryPaths.Root
			};
			foreach (string argument in new[] { "-NoProfile", "-File", InvocationScriptPath, "-Configuration", configuration })
			{
				start.ArgumentList.Add(argument);
			}
			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
			timeout.CancelAfter(TimeSpan.FromSeconds(60));
			using Process process = Process.Start(start)!;
			Task<string> output = process.StandardOutput.ReadToEndAsync(timeout.Token);
			Task<string> error = process.StandardError.ReadToEndAsync(timeout.Token);
			try
			{
				await process.WaitForExitAsync(timeout.Token);
				return new RunResult(process.ExitCode, await output + await error);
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

		internal JsonObject ReadReport() => JsonNode.Parse(File.ReadAllText(ReportPath))!.AsObject();

		public ValueTask DisposeAsync() => new(TestDirectory.DeleteAsync(_root));

		private static string GatewayTrxXml()
		{
			JsonArray catalog = JsonNode.Parse(File.ReadAllText(Path.Combine(RepositoryPaths.Root,
				"tests", "CheatEngine.Mcp.Tests", "Contract", "Golden", "backend-tools.json")))!.AsArray();
			string[] methods = ["CallTool_MissingInstanceId_RejectsEveryBackendToolBeforeAnyBackendContact",
				"CallTool_UnknownInstanceId_RejectsEveryBackendToolWithoutFallback", "CallTool_StaleIdentity_RejectsEveryBackendToolBeforeMutation",
				"CallTool_TwoInstances_RoutesEveryBackendToolWithOnlyInstanceIdRemoved"];
			IEnumerable<string> names = catalog.SelectMany(tool =>
			{
				string toolName = tool!["name"]!.GetValue<string>();
				return methods.Select(method => $"{GatewayTestPrefix}{method}(tool: \"{toolName}\")");
			}).Concat([
				GatewayTestPrefix + "InstanceList_EmptyRegistry_ReturnsLocalEmptyDiscoveryResult",
				GatewayTestPrefix + "InstanceList_PublishedDoubles_ReturnsBothVerifiedInstancesWithoutTokens"]);
			XNamespace test = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
			return new XDocument(new XElement(test + "TestRun", new XElement(test + "Results", names.Select(name =>
				new XElement(test + "UnitTestResult", new XAttribute("testName", name),
					new XAttribute("outcome", "Passed")))))).ToString();
		}


		private const string InvocationScript = """
			param([Parameter(Mandatory)][string] $Configuration)
			$config = Get-Content -LiteralPath $Configuration -Raw | ConvertFrom-Json -AsHashtable
			$splat = @{ GatewayTrx = $config['gatewayTrx']; OutputDirectory = $config['outputDirectory'] }
			if ($config.ContainsKey('liveSummary')) { $splat.LiveSummary = $config['liveSummary'] }
			if ($config.ContainsKey('liveSummaries')) { $splat.LiveSummaries = @($config['liveSummaries']) }
			if ($config.ContainsKey('liveEvidencePath')) { $splat.LiveEvidencePath = $config['liveEvidencePath'] }
			& $config['script'] @splat
			exit $LASTEXITCODE
			""";
	}
}
