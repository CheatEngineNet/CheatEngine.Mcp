using System.Runtime.Versioning;

using CheatEngine.Mcp.Tests.LiveQualification.Infrastructure;

namespace CheatEngine.Mcp.Tests.LiveQualification;

public sealed class LiveQualificationOptInTests
{
	private const string Repository = "C:/work/CheatEngine.Mcp";
	private const string Installation = "C:/Program Files/Cheat Engine";
	private const string LocalData = "C:/Users/test/AppData/Local";

	[Theory]
	[InlineData("7.7.0.10621", "9727076DA50924E4A097B49A02155E4B34759269C3017FF31375364B8826EB4D",
		"ce-7.7.0.10621-x64-managed-hostfxr")]
	[InlineData("7.7.3.10978", "396AFC3B9FC399B8CA317584EB4252E926CD337F8D49CFF0D19E0EF19FEAE9AA",
		"ce-7.7.3.10978-x64-managed-hostfxr")]
	[InlineData("7.7.3.10978", "9727076DA50924E4A097B49A02155E4B34759269C3017FF31375364B8826EB4D",
		"mcp-installed-host")]
	[SupportedOSPlatform("windows")]
	public void InstalledHost_ProfileNameRequiresTheVersionAndHash(string version, string hash, string expectedProfile)
	{
		CheatEngineProfile profile = CheatEngineProfile.Installed(hash, version);

		Assert.Equal(expectedProfile, profile.Profile);
		Assert.Equal(version, profile.HostFileVersion);
		Assert.Equal(hash, profile.HostSha256);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("true")]
	[InlineData(LiveQualificationOptIn.ExecutionAcknowledgement)]
	public void Evaluate_MonoRequiresItsExactAcknowledgementBeforeInspection(string? acknowledgement)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "mono";
		variables[LiveQualificationOptIn.MonoOptInVariable] = acknowledgement;
		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, static _ => throw new InvalidOperationException("Must refuse before inspection."));
		Assert.False(decision.IsAuthorized);
		Assert.Contains(LiveQualificationOptIn.MonoOptInVariable, decision.Refusal, StringComparison.Ordinal);
	}

	[Fact]
	public void Evaluate_MonoWithExactAcknowledgement_AuthorizesX64AndRefusesX86BeforeInspection()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "mono";
		variables[LiveQualificationOptIn.MonoOptInVariable] = LiveQualificationOptIn.MonoAcknowledgement;
		Assert.Equal(LiveQualificationScenario.Mono, Evaluate(variables).Inputs!.Scenario);
		variables[LiveQualificationOptIn.TargetArchitectureVariable] = "x86";
		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, static _ => throw new InvalidOperationException("Must refuse before inspection."));
		Assert.False(decision.IsAuthorized);
		Assert.Contains("x64", decision.Refusal, StringComparison.Ordinal);
	}

	[Fact]
	public void CompilerPayload_ReviewedUtf8LfSource_MatchesExpectedHash()
	{
		Assert.DoesNotContain("\r", LiveCompilerPayload.ValidSource, StringComparison.Ordinal);
		Assert.Equal(LiveCompilerPayload.ValidSha256, LiveCompilerPayload.Sha256(LiveCompilerPayload.ValidSource));
		Assert.Equal(LiveCompilerPayload.InvalidSourceSha256, LiveCompilerPayload.Sha256(LiveCompilerPayload.InvalidSource));
		Assert.Equal(LiveCompilerPayload.InvalidReferenceSha256, LiveCompilerPayload.Sha256(LiveCompilerPayload.InvalidReference));
		LiveCompilerPayload.RequireReviewedHashes();
		LiveCompilerBridge.RequireReviewedHash();
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("1")]
	[InlineData("true")]
	public void Evaluate_MissingExactAcknowledgement_RefusesWithRunInstructions(string? acknowledgement)
	{
		LiveQualificationDecision decision = Evaluate(new Dictionary<string, string?>
		{
			[LiveQualificationOptIn.OptInVariable] = acknowledgement
		});
		Assert.False(decision.IsAuthorized);
		Assert.Null(decision.Inputs);
		Assert.Contains(LiveQualificationOptIn.LocalCommand, decision.Refusal, StringComparison.Ordinal);
		Assert.Contains(LiveQualificationOptIn.Acknowledgement, decision.Refusal, StringComparison.Ordinal);
	}

	[Fact]
	public void Evaluate_CiEvenWithAcknowledgement_RefusesBeforeInspectingDirectories()
	{
		Dictionary<string, string?> variables = Authorized();
		variables["CI"] = "true";
		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation,
			_ => throw new InvalidOperationException("No directory inspection expected."));
		Assert.False(decision.IsAuthorized);
		Assert.Contains("CI", decision.Refusal, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("runs")]
	[InlineData(Repository)]
	[InlineData(Repository + "/artifacts/live")]
	[InlineData(Installation)]
	[InlineData(Installation + "/runs")]
	[InlineData("C:/Program Files")]
	public void Evaluate_UnsafeRunRoot_Refuses(string runRoot)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.RunRootVariable] = runRoot;
		Assert.False(Evaluate(variables).IsAuthorized);
	}

	[Fact]
	public void Evaluate_AcknowledgedWorkstation_UsesExternalRunRoot()
	{
		LiveQualificationDecision decision = Evaluate(Authorized());
		Assert.True(decision.IsAuthorized, decision.Refusal);
		Assert.Equal(Path.GetFullPath(Installation), decision.Inputs!.CheatEngineDirectory);
		Assert.Equal(Path.GetFullPath(LocalData + "/CheatEngine.Mcp.LiveQualification/runs"), decision.Inputs.RunRoot);
		Assert.Equal("x64", decision.Inputs.TargetArchitecture);
		Assert.Equal(LiveQualificationScenario.Smoke, decision.Inputs.Scenario);
		Assert.False(LiveQualificationOptIn.IsSameOrBelow(decision.Inputs.RunRoot, Repository));
	}

	[Fact]
	public void Evaluate_CompilerScenarioWithSecondAcknowledgement_Authorizes()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "compiler";
		variables[LiveQualificationOptIn.CodeExecutionOptInVariable] = LiveQualificationOptIn.CodeExecutionAcknowledgement;

		LiveQualificationDecision decision = Evaluate(variables);

		Assert.True(decision.IsAuthorized, decision.Refusal);
		Assert.Equal(LiveQualificationScenario.Compiler, decision.Inputs!.Scenario);
	}

	[Fact]
	public void Evaluate_FrozenInputManifestRequiresPathAndDigestTogether()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "compiler-injection";
		variables[LiveQualificationOptIn.CodeExecutionOptInVariable] = LiveQualificationOptIn.CodeExecutionAcknowledgement;
		variables[LiveQualificationOptIn.InjectionOptInVariable] = LiveQualificationOptIn.InjectionAcknowledgement;
		variables[LiveQualificationOptIn.FrozenInputManifestPathVariable] = Path.Combine(Repository, "artifacts", "test-results", "manifest.json");

		LiveQualificationDecision partial = Evaluate(variables);

		Assert.False(partial.IsAuthorized);
		Assert.Contains(LiveQualificationOptIn.FrozenInputManifestSha256Variable, partial.Refusal, StringComparison.Ordinal);

		variables[LiveQualificationOptIn.FrozenInputManifestSha256Variable] = new string('A', 64);
		LiveQualificationDecision complete = Evaluate(variables);

		Assert.True(complete.IsAuthorized, complete.Refusal);
		Assert.Equal(Path.GetFullPath(variables[LiveQualificationOptIn.FrozenInputManifestPathVariable]!),
			complete.Inputs!.FrozenInputManifestPath);
		Assert.Equal(new string('A', 64), complete.Inputs.FrozenInputManifestSha256);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("I_AUTHORIZE_SOMETHING_ELSE")]
	public void Evaluate_CompilerScenarioWithoutExactSecondAcknowledgement_RefusesBeforeDirectoryInspection(
		string? acknowledgement)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "compiler";
		variables[LiveQualificationOptIn.CodeExecutionOptInVariable] = acknowledgement;

		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, _ => throw new InvalidOperationException("No directory inspection expected."));

		Assert.False(decision.IsAuthorized);
		Assert.Contains(LiveQualificationOptIn.CodeExecutionOptInVariable, decision.Refusal, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("COMpiler")]
	[InlineData("inject")]
	[InlineData("compiler ")]
	public void Evaluate_UnknownScenario_RefusesBeforeDirectoryInspection(string scenario)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = scenario;

		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, _ => throw new InvalidOperationException("No directory inspection expected."));

		Assert.False(decision.IsAuthorized);
		Assert.Contains(LiveQualificationOptIn.ScenarioVariable, decision.Refusal, StringComparison.Ordinal);
	}

	[Fact]
	public void Evaluate_CompilerScenarioWithTempdirDisabled_RefusesBeforeDirectoryInspection()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "compiler";
		variables[LiveQualificationOptIn.CodeExecutionOptInVariable] = LiveQualificationOptIn.CodeExecutionAcknowledgement;

		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, _ => throw new InvalidOperationException("No directory inspection expected."),
			static () => false);

		Assert.False(decision.IsAuthorized);
		Assert.Contains("Don't use tempdir", decision.Refusal, StringComparison.Ordinal);
	}

	[Fact]
	public void Evaluate_X86TargetArchitecture_AuthorizesTheBoundedFixtureChoice()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.TargetArchitectureVariable] = "x86";

		LiveQualificationDecision decision = Evaluate(variables);

		Assert.True(decision.IsAuthorized, decision.Refusal);
		Assert.Equal("x86", decision.Inputs!.TargetArchitecture);
	}

	[Theory]
	[InlineData("X86")]
	[InlineData("arm64")]
	[InlineData("C:/other.exe")]
	public void Evaluate_UnsupportedTargetArchitecture_Refuses(string architecture)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.TargetArchitectureVariable] = architecture;

		Assert.False(Evaluate(variables).IsAuthorized);
	}

	[Theory]
	[InlineData("relative")]
	[InlineData("C:/missing")]
	public void Evaluate_MissingOrRelativeInstallation_Refuses(string installation)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.CheatEngineDirectoryVariable] = installation;
		Assert.False(Evaluate(variables).IsAuthorized);
	}

	[Theory]
	[InlineData("lifecycle", LiveQualificationScenario.Lifecycle)]
	[InlineData("plugin-lifecycle", LiveQualificationScenario.PluginLifecycle)]
	[InlineData("workflows", LiveQualificationScenario.Workflows)]
	[InlineData("inspection", LiveQualificationScenario.Inspection)]
	[InlineData("state-workflows", LiveQualificationScenario.StateWorkflows)]
	[InlineData("process-create", LiveQualificationScenario.ProcessCreate)]
	[InlineData("performance", LiveQualificationScenario.Performance)]
	[InlineData("soak", LiveQualificationScenario.Soak)]
	[InlineData("dispatch-diagnostic", LiveQualificationScenario.DispatchDiagnostic)]
	public void Evaluate_StandardQualificationScenario_UsesOnlyStandardAcknowledgement(string name, int expected)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = name;
		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, static _ => true,
			static () => throw new InvalidOperationException("A standard scenario must not inspect compiler settings."));
		Assert.True(decision.IsAuthorized, decision.Refusal);
		Assert.Equal((LiveQualificationScenario) expected, decision.Inputs!.Scenario);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("true")]
	public void Evaluate_ActivePluginLifecycleRequiresDebuggerAcknowledgementBeforeInspection(string? acknowledgement)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "plugin-lifecycle-active";
		variables[LiveQualificationOptIn.DebuggerOptInVariable] = acknowledgement;

		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, static _ => throw new InvalidOperationException("Must refuse before inspection."));

		Assert.False(decision.IsAuthorized);
		Assert.Contains(LiveQualificationOptIn.DebuggerOptInVariable, decision.Refusal, StringComparison.Ordinal);
	}

	[Fact]
	public void Evaluate_ActivePluginLifecycleWithDebuggerAcknowledgement_AuthorizesX64Only()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "plugin-lifecycle-active";
		variables[LiveQualificationOptIn.DebuggerOptInVariable] = LiveQualificationOptIn.DebuggerAcknowledgement;

		LiveQualificationDecision decision = Evaluate(variables);

		Assert.True(decision.IsAuthorized, decision.Refusal);
		Assert.Equal(LiveQualificationScenario.PluginLifecycleActive, decision.Inputs!.Scenario);
		variables[LiveQualificationOptIn.TargetArchitectureVariable] = "x86";
		Assert.False(Evaluate(variables).IsAuthorized);
	}

	[Theory]
	[InlineData("AobOnly", (int) LiveDispatchDiagnosticCase.AobOnly)]
	[InlineData("NamedScanThenAob", (int) LiveDispatchDiagnosticCase.NamedScanThenAob)]
	[InlineData("MemoryNamedScanThenAob", (int) LiveDispatchDiagnosticCase.MemoryNamedScanThenAob)]
	[InlineData("ResourcePreludeMemoryNamedScanThenAob", (int) LiveDispatchDiagnosticCase.ResourcePreludeMemoryNamedScanThenAob)]
	public void Evaluate_DispatchDiagnostic_UsesTheExactSelectedCase(string selected,
		int expected)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "dispatch-diagnostic";
		variables[LiveQualificationOptIn.DispatchDiagnosticCaseVariable] = selected;

		LiveQualificationDecision decision = Evaluate(variables);

		Assert.True(decision.IsAuthorized, decision.Refusal);
		Assert.Equal(LiveQualificationScenario.DispatchDiagnostic, decision.Inputs!.Scenario);
		Assert.Equal((LiveDispatchDiagnosticCase) expected, decision.Inputs.DispatchDiagnosticCase);
	}

	[Fact]
	public void Evaluate_DispatchDiagnostic_WithoutCaseRunsEveryFixedCase()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "dispatch-diagnostic";

		LiveQualificationDecision decision = Evaluate(variables);

		Assert.True(decision.IsAuthorized, decision.Refusal);
		Assert.Null(decision.Inputs!.DispatchDiagnosticCase);
	}

	[Theory]
	[InlineData("")]
	[InlineData("aobonly")]
	[InlineData(" AobOnly")]
	[InlineData("AobOnly ")]
	[InlineData("1")]
	public void Evaluate_DispatchDiagnostic_RefusesAnUnknownCaseBeforeDirectoryInspection(string selected)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "dispatch-diagnostic";
		variables[LiveQualificationOptIn.DispatchDiagnosticCaseVariable] = selected;

		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, _ => throw new InvalidOperationException("No directory inspection expected."));

		Assert.False(decision.IsAuthorized);
		Assert.Contains(LiveQualificationOptIn.DispatchDiagnosticCaseVariable, decision.Refusal, StringComparison.Ordinal);
	}

	[Fact]
	public void Evaluate_DispatchDiagnosticCaseOnAnotherScenario_RefusesBeforeDirectoryInspection()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.DispatchDiagnosticCaseVariable] = "MemoryNamedScanThenAob";

		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, _ => throw new InvalidOperationException("No directory inspection expected."));

		Assert.False(decision.IsAuthorized);
		Assert.Contains(LiveQualificationOptIn.DispatchDiagnosticCaseVariable, decision.Refusal, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("compiler-extended")]
	[InlineData("compiler-injection")]
	public void Evaluate_CompilerVariantsWithoutCompilerAcknowledgement_RefuseBeforeInspection(string name)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = name;
		variables[LiveQualificationOptIn.InjectionOptInVariable] = LiveQualificationOptIn.InjectionAcknowledgement;
		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, static _ => throw new InvalidOperationException("Must refuse first."));
		Assert.False(decision.IsAuthorized);
		Assert.Contains(LiveQualificationOptIn.CodeExecutionOptInVariable, decision.Refusal, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("true")]
	[InlineData(LiveQualificationOptIn.CodeExecutionAcknowledgement)]
	public void Evaluate_InjectionWithoutExactThirdAcknowledgement_RefusesBeforeInspection(string? acknowledgement)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "compiler-injection";
		variables[LiveQualificationOptIn.CodeExecutionOptInVariable] = LiveQualificationOptIn.CodeExecutionAcknowledgement;
		variables[LiveQualificationOptIn.InjectionOptInVariable] = acknowledgement;
		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, static _ => throw new InvalidOperationException("Must refuse first."),
			static () => throw new InvalidOperationException("Must refuse first."));
		Assert.False(decision.IsAuthorized);
		Assert.Contains(LiveQualificationOptIn.InjectionOptInVariable, decision.Refusal, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("compiler-extended", LiveQualificationScenario.CompilerExtended)]
	[InlineData("compiler-injection", LiveQualificationScenario.CompilerInjection)]
	public void Evaluate_CompilerVariantsWithRequiredAcknowledgements_Authorize(string name, int expected)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = name;
		variables[LiveQualificationOptIn.CodeExecutionOptInVariable] = LiveQualificationOptIn.CodeExecutionAcknowledgement;
		if (name == "compiler-injection")
		{
			variables[LiveQualificationOptIn.InjectionOptInVariable] = LiveQualificationOptIn.InjectionAcknowledgement;
		}
		LiveQualificationDecision decision = Evaluate(variables);
		Assert.True(decision.IsAuthorized, decision.Refusal);
		Assert.Equal((LiveQualificationScenario) expected, decision.Inputs!.Scenario);
	}

	private static Dictionary<string, string?> Authorized()
	{
		return new Dictionary<string, string?>
		{
			[LiveQualificationOptIn.OptInVariable] = LiveQualificationOptIn.Acknowledgement
		};
	}

	[Fact]
	public void Evaluate_SymbolSourcesWithTempdirDisabled_RefusesBeforeDirectoryInspection()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "symbol-sources";
		variables[LiveQualificationOptIn.SymbolFixtureOptInVariable] = LiveQualificationOptIn.SymbolFixtureAcknowledgement;
		variables[LiveQualificationOptIn.SymbolSourcesOptInVariable] = LiveQualificationOptIn.SymbolSourcesAcknowledgement;
		variables[LiveQualificationOptIn.WfpIsolationOptInVariable] = LiveQualificationOptIn.WfpIsolationAcknowledgement;

		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, static _ => throw new InvalidOperationException("Must refuse before inspection."),
			static () => false);

		Assert.False(decision.IsAuthorized);
		Assert.Null(decision.Inputs);
		Assert.Contains("Don't use tempdir", decision.Refusal, StringComparison.Ordinal);
	}

	[Fact]
	public void Evaluate_SymbolSourcesRequiresEveryAcknowledgementBeforeDirectoryInspection()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "symbol-sources";
		variables[LiveQualificationOptIn.SymbolFixtureOptInVariable] = LiveQualificationOptIn.SymbolFixtureAcknowledgement;
		variables[LiveQualificationOptIn.SymbolSourcesOptInVariable] = LiveQualificationOptIn.SymbolSourcesAcknowledgement;

		LiveQualificationDecision refused = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, static _ => throw new InvalidOperationException("Must refuse before inspection."));

		Assert.False(refused.IsAuthorized);
		Assert.Contains(LiveQualificationOptIn.WfpIsolationOptInVariable, refused.Refusal, StringComparison.Ordinal);
		variables[LiveQualificationOptIn.WfpIsolationOptInVariable] = LiveQualificationOptIn.WfpIsolationAcknowledgement;
		LiveQualificationDecision authorized = Evaluate(variables);
		Assert.True(authorized.IsAuthorized, authorized.Refusal);
		Assert.Equal(LiveQualificationOptIn.WfpIsolationAcknowledgement, authorized.Inputs!.WfpIsolationAcknowledgement);
	}

	[Theory]
	[InlineData("assembler", null)]
	[InlineData("assembler", "true")]
	[InlineData("assembler", LiveQualificationOptIn.DebuggerAcknowledgement)]
	[InlineData("debugger", null)]
	[InlineData("debugger", "true")]
	[InlineData("debugger", LiveQualificationOptIn.AssemblerAcknowledgement)]
	[InlineData("debugger-basic", null)]
	[InlineData("debugger-basic", "true")]
	[InlineData("debugger-basic", LiveQualificationOptIn.AssemblerAcknowledgement)]
	[InlineData("debugger-events", null)]
	[InlineData("debugger-events", "true")]
	[InlineData("debugger-events", LiveQualificationOptIn.AssemblerAcknowledgement)]
	[InlineData("debugger-execution", null)]
	[InlineData("debugger-execution", "true")]
	[InlineData("debugger-execution", LiveQualificationOptIn.AssemblerAcknowledgement)]
	public void Evaluate_SpecializedScenarioRequiresItsOwnAcknowledgementBeforeInspection(string scenario, string? acknowledgement)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = scenario;
		string key = scenario == "assembler" ? LiveQualificationOptIn.AssemblerOptInVariable : LiveQualificationOptIn.DebuggerOptInVariable;
		variables[key] = acknowledgement;
		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, static _ => throw new InvalidOperationException("Must refuse before inspection."));
		Assert.False(decision.IsAuthorized);
		Assert.Contains(key, decision.Refusal, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("assembler", LiveQualificationScenario.Assembler)]
	[InlineData("debugger", LiveQualificationScenario.Debugger)]
	[InlineData("debugger-basic", LiveQualificationScenario.DebuggerBasic)]
	[InlineData("debugger-events", LiveQualificationScenario.DebuggerEvents)]
	[InlineData("debugger-execution", LiveQualificationScenario.DebuggerExecution)]
	public void Evaluate_SpecializedScenarioAcknowledgement_AuthorizesOnlyThatScenario(string scenario, int expected)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = scenario;
		if (scenario == "assembler")
		{
			variables[LiveQualificationOptIn.AssemblerOptInVariable] = LiveQualificationOptIn.AssemblerAcknowledgement;
		}
		else
		{
			variables[LiveQualificationOptIn.DebuggerOptInVariable] = LiveQualificationOptIn.DebuggerAcknowledgement;
		}
		LiveQualificationDecision decision = Evaluate(variables);
		Assert.True(decision.IsAuthorized, decision.Refusal);
		Assert.Equal((LiveQualificationScenario) expected, decision.Inputs!.Scenario);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("true")]
	public void Evaluate_KernelStatusRequiresItsReadOnlyAcknowledgement(string? acknowledgement)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "kernel-status";
		variables[LiveQualificationOptIn.KernelStatusOptInVariable] = acknowledgement;
		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, static _ => throw new InvalidOperationException("Must refuse before inspection."));
		Assert.False(decision.IsAuthorized);
		Assert.Contains(LiveQualificationOptIn.KernelStatusOptInVariable, decision.Refusal, StringComparison.Ordinal);
	}

	[Fact]
	public void Evaluate_KernelStatusWithExactAcknowledgement_Authorizes()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "kernel-status";
		variables[LiveQualificationOptIn.KernelStatusOptInVariable] = LiveQualificationOptIn.KernelStatusAcknowledgement;
		LiveQualificationDecision decision = Evaluate(variables);
		Assert.True(decision.IsAuthorized, decision.Refusal);
		Assert.Equal(LiveQualificationScenario.KernelStatus, decision.Inputs!.Scenario);
	}

	[Theory]
	[InlineData("smoke", "1")]
	[InlineData("assembler", "1")]
	[InlineData("debugger", "")]
	[InlineData("debugger", "true")]
	[InlineData("debugger-events", "1")]
	[InlineData("debugger-events", "true")]
	[InlineData("debugger-execution", "1")]
	[InlineData("debugger-execution", "true")]
	public void Evaluate_TransitionDiagnosticOutsideItsExactDebuggerMode_Refuses(string scenario, string value)
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = scenario;
		variables[LiveQualificationOptIn.DebuggerTransitionDiagnosticVariable] = value;
		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, _ => throw new InvalidOperationException("No directory inspection expected."));
		Assert.False(decision.IsAuthorized);
		Assert.Contains(LiveQualificationOptIn.DebuggerTransitionDiagnosticVariable, decision.Refusal, StringComparison.Ordinal);
	}

	[Fact]
	public void Evaluate_TransitionDiagnostic_PreservesDebuggerAdmissionAndSelectsOnlyItsPrivateProbe()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "debugger";
		variables[LiveQualificationOptIn.DebuggerTransitionDiagnosticVariable] = "1";
		Assert.False(Evaluate(variables).IsAuthorized);
		variables[LiveQualificationOptIn.DebuggerOptInVariable] = LiveQualificationOptIn.DebuggerAcknowledgement;
		LiveQualificationDecision decision = Evaluate(variables);
		Assert.True(decision.IsAuthorized, decision.Refusal);
		Assert.Equal(LiveQualificationScenario.Debugger, decision.Inputs!.Scenario);
		Assert.True(decision.Inputs.DebuggerTransitionDiagnostic);
		variables.Remove(LiveQualificationOptIn.DebuggerTransitionDiagnosticVariable);
		Assert.False(Evaluate(variables).Inputs!.DebuggerTransitionDiagnostic);
	}

	private static LiveQualificationDecision Evaluate(Dictionary<string, string?> variables)
	{
		return LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault, Repository, LocalData, Installation,
			path => string.Equals(path, Installation, StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void Evaluate_DebuggerX86_RefusesBeforeDirectoryInspection()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "debugger";
		variables[LiveQualificationOptIn.DebuggerOptInVariable] = LiveQualificationOptIn.DebuggerAcknowledgement;
		variables[LiveQualificationOptIn.TargetArchitectureVariable] = "x86";
		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault,
			Repository, LocalData, Installation, static _ => throw new InvalidOperationException("Must refuse before inspection."));
		Assert.False(decision.IsAuthorized);
		Assert.Contains("x64", decision.Refusal, StringComparison.Ordinal);
	}

	[Fact]
	public void Evaluate_SymbolFixtureRequiresDedicatedAcknowledgementBeforeInspection()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "symbol-fixture";
		variables[LiveQualificationOptIn.CodeExecutionOptInVariable] = LiveQualificationOptIn.CodeExecutionAcknowledgement;
		LiveQualificationDecision decision = LiveQualificationOptIn.Evaluate(variables.GetValueOrDefault, Repository, LocalData, Installation,
			static _ => throw new InvalidOperationException("Must refuse before inspection."));
		Assert.False(decision.IsAuthorized);
		Assert.Contains(LiveQualificationOptIn.SymbolFixtureOptInVariable, decision.Refusal, StringComparison.Ordinal);
	}

	[Fact]
	public void Evaluate_SymbolFixtureWithDedicatedAcknowledgement_AuthorizesX64Only()
	{
		Dictionary<string, string?> variables = Authorized();
		variables[LiveQualificationOptIn.ScenarioVariable] = "symbol-fixture";
		variables[LiveQualificationOptIn.SymbolFixtureOptInVariable] = LiveQualificationOptIn.SymbolFixtureAcknowledgement;
		Assert.Equal(LiveQualificationScenario.SymbolFixture, Evaluate(variables).Inputs!.Scenario);
		variables[LiveQualificationOptIn.TargetArchitectureVariable] = "x86";
		Assert.False(Evaluate(variables).IsAuthorized);
	}
}
