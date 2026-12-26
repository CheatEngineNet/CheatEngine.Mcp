# Contributing to CheatEngine.Mcp

Thank you for helping.
This page covers what you need to build, test and submit a change.
The binding rules for code and for AI coding agents are on this page.
Each project's `README.md` states its role and dependencies, the [test project README](tests/CheatEngine.Mcp.Tests/README.md) describes the test layout, and [Build from source](README.md#build-from-source) describes packaging.

> **Status.** CheatEngine.Mcp 2.2.0 exposes the v2 contract.
> Anything marked **(v2, in progress)** is an adopted design that the code does not implement yet.

## Ground rules

- Keep to responsible use: features, examples and tests target software you own or are authorized to modify, and the project does not accept work whose purpose is to bypass anti-cheat, DRM or license checks; see [SECURITY.md](SECURITY.md) and the [safety document](src/CheatEngine.Mcp.Resources/Knowledge/Documents/safety.md).
- Cheat Engine is reached through the `CheatEngine.Client` source submodule. The plugin project alone references SDK runtime projects directly and imports its generators and native bridge. Keep both submodules pinned to reviewed commits from their upstream `main` branches; do not add Client or SDK NuGet references.
- Never expose a bearer token: not in code, tests, logs, screenshots, issues or pull requests. The same goes for discovery records under `%LOCALAPPDATA%\CheatEngine.Mcp\instances`, personal paths and e-mail addresses.
- Preserve licenses, notices and provenance headers, and unrelated work you find in the tree: never reset, discard or reformat it wholesale.
- Report vulnerabilities privately as described in [SECURITY.md](SECURITY.md), never in a public issue or pull request.

## Architecture and contract rules

- Compose primitives only through `AddTools()`, `AddResources()` and `AddPrompts()`: no assembly scanning, `WithTools<T>` or `ActivatorUtilities`.
- Core, Tools, Resources and Prompts stay free of ASP.NET Core and host UI; Hosting routes primitive metadata, and the Plugin and the Gateway are the composition roots.
  `ArchitectureTests` enforce the project graph and these composition rules.
- Prefer typed `CheatEngine.Client` operations.
  A capability that Client lacks may use a fixed, bounded Lua body through the Client dispatch boundary; never interpolate caller data into Lua source.
- Public inputs and outputs use source-generated JSON metadata and must stay compatible with reflection-disabled JSON and the Native AOT analysis of the gateway.
- [`CheatEngineToolNames`](src/CheatEngine.Mcp.Core/Contract/CheatEngineToolNames.cs) is the reviewed v2 name inventory: adding, renaming or removing a name is a reviewed contract change, and there are no aliases or restored historic names.
- A new tool lives in its domain builder with its JSON context, contract annotations, capability gate, bounded result, error and host-effect semantics, and resource or job ownership.
- Long work is a bounded job that can be polled and stopped; target-owned resources are tracked and released before a process switch.
- A live resource projects exactly one read-only, closed-world, ungated and `short` tool result, named by `[McpSourceTool]`, and follows the gateway's instance routing.
  Only a path variable of a live template may be completed, with `[McpCompletion]`, and its container must implement `IMcpCompletionSource`; the startup validator refuses any other use.
- Memory writes, records, patches, Lua, Auto Assembler, injection, process creation, file writes, debugger actions, DBK and DBVM affect the host: report partial or unknown effects honestly and provide a cleanup path.

### Source layout and release files

All seven product projects live under `src/`.
Keep the source dependency paths in [SourceDependencies.props](eng/SourceDependencies.props).
Keep both checkouts in the root `externals/` directory. The build looks for SDK analyzers and SDK and Client
generators directly under each dependency's `src/`. Older revisions can still use `analyzers/` and
`source-generators/` for compiler projects or `libs/` for runtime projects. Each lookup checks a project file,
so an empty folder left after switching revisions does not affect the build.
When updating a dependency, use a merged revision and verify both SDK builds before changing the recorded commit.

[Distribution.ps1](eng/Distribution.ps1) defines the packaged files and their provenance checks for both publishing and ZIP creation.
Review the independent expected file list in [ReleaseScriptTests](tests/CheatEngine.Mcp.Tests/Contract/ReleaseScriptTests.cs) when the distribution changes.
The [setup guide](docs/setup.md) describes the user-facing installation and runtime requirements.

## Prerequisites

| Tool | Why |
|---|---|
| Windows x64 | The plugin, the native Lua bridge and the live target are x64-only. |
| .NET SDK 11.0.101, exactly | [`global.json`](global.json) pins the default and release builds. `dotnet --version` in the repository root must print `11.0.101`. |
| .NET SDK 10.0.405, optional | [`eng/dotnet10/global.json`](eng/dotnet10/global.json) selects the separate `net10.0` compatibility build. |
| PowerShell 7 (`pwsh`) | Runs [`eng/Publish.ps1`](eng/Publish.ps1). |
| Visual Studio or the Visual Studio Build Tools with the C++ desktop workload and the Windows SDK | Required to publish the Windows x64 Native AOT gateway with the MSVC linker. |
| A Lua 5.3 x64 DLL, such as Cheat Engine's `lua53-64.dll` | Only for the NativeLua tests. |
| Cheat Engine 7.7.0.10621 or 7.7.3.10978 x64 with the runtimes for the chosen plugin | Only for live qualification. See [Prepare Cheat Engine's .NET host](README.md#2-prepare-cheat-engines-net-host). |

`global.json` also selects Microsoft.Testing.Platform as the test runner, so `dotnet test` takes the `--solution`, `--project` and `--filter-*` options shown below.

Any editor works, but see [Formatting](#formatting) before you commit from JetBrains Rider.

## Build and test

Run these from the repository root for the local V+ baseline:

```powershell
git submodule update --init --recursive
dotnet restore CheatEngine.Mcp.slnx --locked-mode
dotnet build CheatEngine.Mcp.slnx --no-restore
dotnet test --solution CheatEngine.Mcp.slnx --no-restore --no-build --filter-not-trait Category=LiveQualification --filter-not-trait Category=NativeLua --fail-skips on
dotnet build CheatEngine.Mcp.slnx -c Release --no-restore
pwsh -NoProfile -File eng/Publish.ps1
dotnet format style CheatEngine.Mcp.slnx --no-restore --severity warn --verify-no-changes
dotnet format whitespace CheatEngine.Mcp.slnx --no-restore --verify-no-changes
```

The [CI workflow](.github/workflows/build.yml) also runs the portable suite in Release, publishes both Debug and Release distributions, packages the release assets, and uploads the resulting artifacts.

- Warnings are errors, code style is enforced in the build, and NuGet audit fails the restore on high and critical advisories.
- `eng/Publish.ps1` publishes Release by default; pass `-Configuration Debug` for the Debug distribution; CI publishes both.
  It writes `artifacts/dist/<configuration>/`: `CheatEngine.Mcp.dll`, `CheatEngine.Mcp.Gateway.exe`, `README.md`, `LICENSE` and `THIRD-PARTY-NOTICES.md`, and it refuses to run when any other file is there. `-OutputDirectory` selects an isolated distribution folder when a running gateway locks the default executable.
  Standard `dotnet publish` builds the framework-dependent plugin; Costura embeds managed dependencies and the native bridge. The component manifests remain build outputs and are not installed. The layout is described in [Get the deployment files](README.md#1-get-the-deployment-files).
- `--fail-skips on` turns a skipped test into a failure: tests that cannot run in an environment are excluded by trait, never skipped.

### Updating Client and SDK sources

The two dependencies live in `externals/CheatEngine.Client` and `externals/CheatEngine.SDK`.
Git records their exact commits, while `.gitmodules` identifies `main` as the update branch.
Before updating, inspect each dependency with `git -C externals/CheatEngine.Client status`
and `git -C externals/CheatEngine.SDK status`. Changes inside a submodule are not included
when the parent repository is committed. Preserve them on a local branch, validate and
commit them in that repository first, then record the dependency revisions in MCP.
Do not reset a dirty dependency to make the parent status clean. Local integration commits
must be reviewed and available upstream before a release records them as dependencies.

To prepare a coordinated dependency update, set `$sdkCommit` and `$clientCommit` to the full 40-character
merge commits reported by the two upstream pull requests. Start from clean submodules.

```powershell
# For a coordinated update, use the two reviewed upstream main commits.
git submodule update --init --recursive
git -C externals/CheatEngine.SDK fetch origin main
git -C externals/CheatEngine.Client fetch origin main
git -C externals/CheatEngine.SDK switch --detach $sdkCommit
git -C externals/CheatEngine.Client switch --detach $clientCommit
git -C externals/CheatEngine.Client submodule update --init --recursive
pwsh -File eng/Update-NuGetLocks.ps1
```

Review the upstream changes, regenerated lock files, and updated source revisions in `THIRD-PARTY-NOTICES.md`.
Run the build, tests and distribution checks above, then commit the two Git pointers with the MCP changes.
After committing, run `pwsh -File eng/Test-SourcePins.ps1 -SdkCommit $sdkCommit -ClientCommit $clientCommit`.
This read-only check compares all three recorded Git links and clean working checkouts against the
reviewed upstream revisions, including the SDK inside Client. A branch tip can advance after a merge.
Use the same revisions when checking the release manifest.

Normal restores and CI use `git submodule update --init --recursive`, which reproduces the recorded revisions.
The SDK Git revision at the MCP root is used by both the plugin and Client's source projects. Client's separate
SDK NuGet pin applies to Client package releases. An SDK API can be used in MCP after its source commit has been
reviewed and pinned, and MCP's source build and tests pass.
Client's source-mode dependency locks live in `eng/locks/source`; the dependency repositories retain their own package-build locks.
Source projects use their own build settings and artifact folders. MCP explicitly imports the plugin consumer assets and generators through `eng/SourcePlugin.props`.
The SDK's checked-in native bridge is used as-is; rebuilding it belongs to the SDK's native build workflow.

For package updates, run the same PowerShell helper from the repository root on Windows.
The **Generate NuGet lockfile patch** workflow runs automatically when a pull request changes the SDK pin,
central NuGet versions, a project file, or either Client/SDK source submodule pin. Dispatch it manually for other dependency
updates. If it produces a `nuget-lockfiles` artifact, download it, review
the diff, apply `nuget-lockfiles.patch` to the same checkout with `git apply`, and commit the regenerated locks and
source notice revisions included in the patch. The workflow prepares the artifact with read-only repository access.

### NativeLua tests

The NativeLua tests run the fixed Lua scripts against a real Lua 5.3 DLL with Cheat Engine functions stubbed.
They are excluded from CI and fail, rather than skip, when the DLL is missing:

```powershell
$env:CHEATENGINE_MCP_LUA53_PATH = 'C:\Program Files\Cheat Engine\lua53-64.dll'
dotnet test --project tests/CheatEngine.Mcp.Tests --filter-trait Category=NativeLua
Remove-Item Env:CHEATENGINE_MCP_LUA53_PATH
```

Run them whenever you change a fixed Lua script, the Lua runtime, the job kernel or the status indicator.

### .NET 10 compatibility

Run `pwsh -NoProfile -File eng/dotnet10/Verify.ps1` after initializing the submodules.
The script selects SDK 10 from its own directory, including for the child MSBuild tests.
It restores the solution and the standalone profile in locked mode, runs the portable suite in both configurations,
and publishes the Release bundle with the same cold-load and gateway startup probes as the release build.
Only the default .NET 11 build can produce an upload-eligible release. Live host checks are separate.
For an approved SDK 10 smoke test, run `pwsh -File eng/Test-InstalledCheatEngine.ps1 -DistributionDirectory artifacts/dist/sdk10`
immediately after verification. Both private installations use the runner's runtime major.

The two SDKs share intermediate build paths. Run them sequentially and repeat the locked restore when changing SDK.
SDK 11.0.101 selects 11.0.1 linker and Native AOT tools. SDK 10.0.405 selects 10.0.16.
The default locks live beside each MCP project. [The compatibility build](eng/dotnet10/locks.targets) uses [separate locks](eng/locks/net10).
[Client source settings](externals/CheatEngine.Source.props) select one set of locks per SDK. The SDK submodule supplies its own locks. The gateway has a distinct standalone lock.

### Live qualification

Live qualification starts real Cheat Engine processes, so it follows strict rules:

- Run it only when a maintainer asks for it, and announce each run before you start it.
- Close every Cheat Engine instance, the CE tutorials and DebugView first; the runner refuses to start while one of them is running and never stops them for you.
- It only attaches to its own disposable target, [`tests/CheatEngine.Mcp.LiveTarget`](tests/CheatEngine.Mcp.LiveTarget/README.md).
- It never runs in CI: it refuses when `CI=true`.
- Publish the matching configuration first, then opt in with the exact acknowledgement:

```powershell
pwsh -NoProfile -File eng/Publish.ps1
$env:CHEATENGINE_MCP_LIVE_QUALIFICATION = 'I_AUTHORIZE_CE77_LIVE_PROBES_ON_A_DISPOSABLE_TARGET'
dotnet test --project tests/CheatEngine.Mcp.Tests -c Release --filter-trait Category=LiveQualification --fail-skips on
Remove-Item Env:CHEATENGINE_MCP_LIVE_QUALIFICATION
```

- The runner copies the installed Cheat Engine into two private folders and never edits the installation; `CHEATENGINE_MCP_LIVE_QUALIFICATION_CE_DIRECTORY` selects another installation.
- `CHEATENGINE_MCP_LIVE_QUALIFICATION_DISTRIBUTION_DIRECTORY` selects an absolute distribution path made with `eng/Publish.ps1 -OutputDirectory`; this avoids replacing a gateway executable currently used by an MCP client.
- It backs up and restores Cheat Engine's user settings, and keeps reports and backups under `%LOCALAPPDATA%\CheatEngine.Mcp.LiveQualification\runs`, outside the checkout.
- It stops when a stock autorun script such as `monoscript.lua` differs from the reviewed version. The single reviewed reference lives in [`eng/CheatEngineSmokeHost.json`](eng/CheatEngineSmokeHost.json).
- The ordinary live smoke scenario keeps the kernel and target-code-execution gates disabled.
  Additional scenarios have separate acknowledgements and prerequisites in [the runner contracts](docs/qualification/all-tools/runners.md); kernel/DBVM success qualification remains open.

What the live scenario checks, and how the private copies and reports work, is in [Verification](README.md#verification).

#### Updating the smoke-test reference

Run `pwsh -NoProfile -File eng/Test-InstalledCheatEngine.ps1` to compare the installed x64 host and its three smoke
autorun scripts with the reviewed reference. Use `-CheatEngineDirectory` to inspect another local installation.
This comparison only reads files.

Review any changed autorun scripts before running them. Build the Release test project and local distribution,
then run the command below.

```powershell
pwsh -NoProfile -File eng/Test-InstalledCheatEngine.ps1 `
  -DistributionDirectory artifacts/dist/release `
  -ReviewedCandidateSha256 <digest-from-the-comparison> `
  -UpdateBaseline
```

The command runs the ordinary isolated smoke scenario and saves the new reference only after a pass. Omit
`-UpdateBaseline` to qualify another local host, such as the minimum supported version, without replacing the
reference. Omit `-ReviewedCandidateSha256` when the selected installation already matches. Record the results for
the minimum supported host and the current host separately when qualifying a release.

### Gates

Maintainers name the checks a change must pass with these gates:

| Gate | Contents |
|---|---|
| V | Locked restore, Debug build, portable tests. |
| V+ | V, both `dotnet format` checks, Release build, `eng/Publish.ps1`, and a reviewed diff of the golden files. |
| VN | The NativeLua suite. |
| AOT | Native AOT publication of the gateway and its executable MCP smoke check. |
| VL | Live two-instance qualification, announced, with Cheat Engine closed. |

A pull request needs V+ at least, and VN when it touches Lua.

## Releases

[`eng/Release.ps1`](eng/Release.ps1) is the maintained release entry point.
Every release contains exactly two uploaded assets: `CheatEngine.Mcp-<version>-win-x64.zip` and `SHA256SUMS.txt`.
The ZIP contains exactly `CheatEngine.Mcp.dll`, the gateway executable, installation instructions and licenses. The packager verifies Costura's embedded resource inventory without executing the plugin. The cold-load probe and live qualification each install only the single plugin DLL.
Operator guidance is served as MCP resources and prompts; there is no separate skill ZIP.

1. Set `Version` in `Directory.Build.props`, merge the change into `main`, and pass the required checks.
2. From the clean tested checkout, build and package with `pwsh -NoProfile -File eng/Release.ps1`.
   This invokes `eng/Publish.ps1`, including its native gateway smoke check, then verifies every ZIP entry against the distribution and generates checksums. The publish output also writes a sibling `artifacts/dist/release.release-manifest.json`; it is deliberately outside the five-file deployable layout and binds the binaries, deployment documents, source commit, and recorded Client and SDK commits. A manifest is release-eligible only when those identities and clean recorded source state remained stable for the complete build.
3. Create and push the annotated `v<version>` tag at the binaries' source commit. The script validates that the plugin, product DLLs, gateway and remote tag agree; it never creates or moves tags.
4. Upload a draft, review its notes and files, then publish:

```powershell
# Build from the clean checkout and upload the just-verified distribution.
pwsh -NoProfile -File eng/Release.ps1 -Upload
pwsh -NoProfile -File eng/Release.ps1 -Upload -Publish

# A separately produced distribution needs a reviewed manifest digest before upload.
$manifest = 'artifacts/dist/release.release-manifest.json'
$manifestSha256 = (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash
pwsh -NoProfile -File eng/Release.ps1 -DistributionPath artifacts/dist/release -DistributionManifestPath $manifest -DistributionManifestSha256 $manifestSha256 -Upload
```

Use `-NotesFile <path>` for reviewed release notes; existing notes are preserved when it is omitted.
Prebuilt uploads are refused unless the checkout and recorded submodules are clean and the supplied manifest digest has been independently reviewed. Product version provenance alone is not sufficient.
Prerelease status follows the version suffix. Upload alone leaves new releases as drafts and preserves an existing release's published status.
`-WhatIf` performs no build, writes or GitHub changes.

Assets are staged under `artifacts/releases/<version>/`; `-OutputDirectory` selects another output folder.
The script reuses a valid existing ZIP, writes newly packaged ZIPs with stable ordering and timestamps, verifies uploaded SHA-256 digests and skips matching assets on repeat runs.
Changed binary assets are refused: issue a new version instead of replacing a published payload.
The checksum file can be updated, and known old standalone DLL, EXE, plugin ZIP and skill ZIP assets are removed only after the standard downloads have been verified on GitHub.
Unrecognized output files or release assets stop the operation for review.

## Packages and lock files

- Package versions are managed centrally in [`Directory.Packages.props`](Directory.Packages.props), with transitive pinning; a `PackageReference` never carries a `Version`.
- Every project commits its `packages.lock.json`, and CI restores with `--locked-mode`, so a lock file that does not match the project graph fails the build.
- To change a version, edit `Directory.Packages.props`, run `pwsh -File eng/Update-NuGetLocks.ps1` and then `pwsh -File eng/dotnet10/Verify.ps1 -RefreshLocks`. Review and commit both sets of generated locks, including those of downstream projects.
- [`nuget.config`](nuget.config) clears every source except nuget.org.
- Never add a direct `PackageReference` to a package that the .NET or ASP.NET Core shared framework already provides; use a `FrameworkReference`. The CEMCP001 guard fails the build when the plugin would ship such a copy.
- The `Microsoft.Extensions.*` and `Microsoft.DiaSymReader` pins follow the Client package and the runtime of the pinned SDK; change them together with the SDK.
- A new package that ships in the plugin folder or the gateway needs a `| Id | Version |` row in [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md), which `ThirdPartyNoticesTests` checks, and its license text reproduced in that file: under [MIT License](THIRD-PARTY-NOTICES.md#mit-license) or [Apache License 2.0](THIRD-PARTY-NOTICES.md#apache-license-20), or in a new section for another license. `eng/Publish.ps1` checks that those two sections exist. The package also changes the `plugin-files.txt` golden file.
- Dependabot pull requests may update `Directory.Packages.props` without every downstream lock file; run the `--force-evaluate` restore on the branch and push the lock files.

## Formatting

[`.editorconfig`](.editorconfig) is the single source of formatting rules: tabs in C#, CRLF line endings, explicit types, file-scoped namespaces, braces, and C# 14 extension blocks for builders.
The build enforces the style (`EnforceCodeStyleInBuild`), and CI runs both `dotnet format` checks.

Run the formatter before every commit:

```powershell
dotnet format style CheatEngine.Mcp.slnx --no-restore --severity warn
dotnet format whitespace CheatEngine.Mcp.slnx --no-restore
```

JetBrains Rider's own formatter disagrees with `.editorconfig`: files reformatted by Rider failed the build with IDE0055 (formatting) and IDE0048 (parentheses).
If you use Rider, run `dotnet format` afterwards, or disable Rider's reformat-on-save for this solution.

## Golden files

`tests/CheatEngine.Mcp.Tests/Contract/Golden` holds reviewed snapshots of the public contract: the gateway and backend `tools/list`, `initialize`, resource and prompt listings (`*-tools.json`, `*-initialize.json`, `*-resources.json`, `*-prompts.json`), the tool lists (`tool-summary.txt`, `net-new-tools.txt`, `open-world-tools.txt`), the historic-name migration map (`legacy-tool-names.txt`, `legacy-tool-map.txt`) and the plugin output file list (`plugin-files.txt`).
The resource listings carry the size of every knowledge document, so editing a document changes them too.
A golden mismatch means the contract changed.

- Regenerate goldens only for an intended change: set `CHEATENGINE_MCP_UPDATE_GOLDEN=1`, run the tests once, remove the variable, and run the tests again without it:

```powershell
$env:CHEATENGINE_MCP_UPDATE_GOLDEN = '1'
dotnet test --solution CheatEngine.Mcp.slnx --no-restore --no-build --filter-not-trait Category=LiveQualification --filter-not-trait Category=NativeLua --fail-skips on
Remove-Item Env:CHEATENGINE_MCP_UPDATE_GOLDEN
dotnet test --solution CheatEngine.Mcp.slnx --no-restore --no-build --filter-not-trait Category=LiveQualification --filter-not-trait Category=NativeLua --fail-skips on
```

- Review every line of `git diff tests/CheatEngine.Mcp.Tests/Contract/Golden` and explain the change in the pull request.
- A tool, resource, prompt or configuration change also updates the knowledge base in [`src/CheatEngine.Mcp.Resources/Knowledge`](src/CheatEngine.Mcp.Resources/Knowledge), the documents in `Documents/` and the workflow bodies in `Workflows/`: `Documents/tool-map.md` (checked by `ToolMapDocumentTests`), the workflow index in `Documents/workflows.md`, and every affected document or workflow body.
  `KnowledgeResourceTests` checks the embedded set, the links and the size budgets.
  `KnowledgeLintTests` checks that the text cites only served tools, parameters, values and resources, that the workflow index lists every prompt with its documents, that each workflow body keeps its sections, links and gates in step with its prompt and fits the prompt budget, and that the sources, READMEs and knowledge text of the Resources and Prompts projects write no count of prompts, workflows or documents.
  `WorkflowPromptTests` checks the prompts themselves: names, titles, arguments, completion and rendering.
- Update `README.md` and the project `README.md` files when behavior that users or contributors see changes.

## Writing tests

- xUnit v3 `[Fact]` and `[Theory]` tests, named `Subject_Condition_Outcome`, for example `MinimumLevel_TransportCategory_IsNeverBelowInformation`.
- Prefer the Client contract doubles and real loopback transport over mocking Cheat Engine internals.
- A gated tool gets a test proving zero mutating Client calls when its gate is off.
- Every fixed Lua script gets a portable check and a NativeLua test.
- Do not equate offline tests with native host verification.

The [test project README](tests/CheatEngine.Mcp.Tests/README.md) describes the layout, the doubles, the harnesses and the categories.

## Branches, commits and pull requests

- `main` is the default branch and the target of every pull request; never push to it directly.
- Branch from `main` with a short topic name such as `feat/pointer-batch`, `fix/scan-status` or `docs/readme-links`.
- Keep one topic per pull request, and keep formatting-only changes separate from behavior changes.
- Write commit subjects in the imperative, in sentence case, for example `Fix debugger captures and guard unsafe VEH reattachment`.
- Fill in the [pull request template](.github/PULL_REQUEST_TEMPLATE.md): the gates you ran, whether goldens changed and why, and which documents and knowledge files you updated.
- The required `build` check (`.github/workflows/build.yml`) requires the Windows V+ job and the Sonda quality gate to pass.
- AI coding agents never commit, push or publish without the maintainer's explicit authorization.

### Static analysis with Sonda

CI follows C# renames within a directory and moves from `libs/` or `srcs/` to `src/` that keep the same relative path.
Git must detect at least 90% similarity. The runner compares the original base files at their new paths so edits
remain visible. It verifies both the exact base contents and the unchanged checkout tree before scanning.
The comparison commits exist only on the runner.

[Sonda](https://github.com/lvaoliveira/sonda) scans the repository on a Linux runner and imports Cobertura coverage from the Debug test run.
The job summary shows the new-code gate, and the `sonda-report` artifact contains the full JSON report, including analyzer warnings.
[`sonda.toml`](sonda.toml) defines the scan scope and thresholds.
Pull requests use the base commit's policy once it contains the configuration.
Tests stay in the scan, while coverage measures product source and generators.

For a local survey, install the version pinned in [the workflow](.github/workflows/sonda.yml) using the [Sonda release instructions](https://github.com/lvaoliveira/sonda/blob/v0.4.1/docs/install.md) and run `sonda scan . --new-code none --no-gate`.
For upgrades, update the version and Linux asset SHA-256 together and verify the upstream GitHub build attestation.

## Documentation

- One fact has one home: link to it instead of repeating it.
- Markdown files are UTF-8 without a byte order mark, ASCII, with CRLF line endings, one sentence per line, and relative links.
- Mark adopted designs that the code does not implement yet as "(v2, in progress)", and remove the mark when the code lands.
- The knowledge base in `src/CheatEngine.Mcp.Resources/Knowledge` is what agents read over MCP; its linking rules are in the [Resources README](src/CheatEngine.Mcp.Resources/README.md).

## License

CheatEngine.Mcp is licensed under the [MIT License](LICENSE); by contributing, you agree that your contribution is licensed under the same terms.
Third-party components keep their own licenses, listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
