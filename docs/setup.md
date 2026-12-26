# CheatEngine.Mcp setup and reference

[Project overview](../README.md) | [Installation](#install-and-connect) | [First use](#first-use) | [Configuration](#configuration) | [Troubleshooting](#troubleshooting) | [Development](#build-from-source)

Use this guide with CheatEngine.Mcp 2.2.0.
For a release download, start with the README in the ZIP and use the runtime requirements for that version.

## Capabilities

CheatEngine.Mcp 2.2.0 exposes **213 tools**, including 212 Cheat Engine tools and the gateway's `instance_list`.

| Area | Supported workflows |
| --- | --- |
| Processes and instances | Discover multiple hosts, page a stable process snapshot, select a target, and inspect modules, threads, and regions. |
| Memory | Read and write typed values and batches; sample values over time; compare, copy, hash, and snapshot bounded ranges. |
| Search | Run value scans and AOB searches; discover UTF-8 and UTF-16LE strings with filtering and pagination. |
| Pointers | Follow and validate chains with per-hop evidence; scan, rescan, and manage pointer maps. |
| Code analysis | Disassemble and decode instructions; inspect references, function graphs, and explicitly addressed vtable slots. |
| Structures and records | Define, compare, import, and export layouts. Manage address-list records and freezes. Browse and search saved tables before loading. |
| Symbols and managed runtimes | Resolve and manage symbols; inspect supported Mono and .NET targets. |
| Investigation | Preserve versioned notes with observations, confidence, and module-relative bindings; search imported offline IL2CPP metadata. |
| Debugging and execution | Use supported debugger operations, patches, assembly, Lua, and compiled-code workflows subject to capability settings. |
| Session management | Inspect jobs and retained resources, monitor progress, and release or restore owned state. |

The [tool map](../src/CheatEngine.Mcp.Resources/Knowledge/Documents/tool-map.md) lists domains and capability requirements.
The live MCP schema defines the exact arguments and results for the connected build.
Runtime-specific tools require the corresponding Cheat Engine and target support; see [Verification](#verification) for the distinction between automated coverage and live qualification.

Feature contracts: [persistent notes](../docs/investigation-notes.md), [offline IL2CPP](../docs/offline-il2cpp.md),
[structure interchange](../docs/structure-interchange.md), and [process pagination](../docs/process-pagination.md).

## How it works

```text
AI client --stdio--> CheatEngine.Mcp.Gateway.exe
                         |
                         +-- authenticated loopback HTTP --> plugin in Cheat Engine A
                         +-- authenticated loopback HTTP --> plugin in Cheat Engine B
```

Each enabled plugin starts a backend on `127.0.0.1` with an automatically assigned port and a fresh access token.
It publishes a per-activation discovery record for the current Windows user.
The gateway verifies the backend's identity and routes calls by the explicit `instanceId` returned by `instance_list`.
It does not start Cheat Engine, select a process, or choose an instance for you.
Documents and prompts remain available through the gateway even when Cheat Engine is closed.

The default setup discovers instances automatically: no fixed port, backend URL, or manually configured access token is needed.
Run the gateway and Cheat Engine under the same Windows user account.

## Install and connect

### 1. Get the deployment files

Download [CheatEngine.Mcp 2.2.0 for Windows x64](https://github.com/CheatEngineNet/CheatEngine.Mcp/releases/tag/v2.2.0).
The release contains `CheatEngine.Mcp-2.2.0-win-x64.zip` and `SHA256SUMS.txt`.
The plugin in this ZIP requires **.NET 11 x64**.
If your v2.1.0 plugin already uses .NET 11, keep the same host configuration.
The older [v2.0.0 ZIP](https://github.com/CheatEngineNet/CheatEngine.Mcp/releases/tag/v2.0.0) used .NET 10.
For 2.2.0 on a .NET 10 host, use the [compatibility build](#build-from-source).

1. Compare the ZIP's SHA-256 hash with its entry in `SHA256SUMS.txt`.
   In PowerShell, run `Get-FileHash -Algorithm SHA256 .\CheatEngine.Mcp-2.2.0-win-x64.zip` from the download folder.
2. If you are upgrading, disable the plugin, close Cheat Engine and stop the gateway.
3. Extract the ZIP to a stable location, such as `C:\Tools\CheatEngine.Mcp`.
   Keep the plugin and gateway together from the same build.

| Item | Purpose |
| --- | --- |
| `CheatEngine.Mcp.dll` | Cheat Engine plugin, including its managed dependencies and native Lua bridge. |
| `CheatEngine.Mcp.Gateway.exe` | Standalone Windows x64 MCP server launched by your AI client. |
| `README.md` | Installation and configuration instructions. |
| `LICENSE` and `THIRD-PARTY-NOTICES.md` | License and dependency notices for the distribution. |

Keep the DLL name unchanged.
The DLL includes its SDK and Client dependencies.
Costura extracts the native Lua bridge to its per-user temporary cache when loading it.
The host supplies the runtime configuration.

### 2. Prepare Cheat Engine's .NET host

Use **Cheat Engine 7.7 x64** on Windows.
The SDK lists 7.7.0.10621 as the minimum host and 7.7.3.10978 as the newest observed reference.
See [verification](#verification) for the exact builds tested. Treat other builds as unverified.
The managed plugin runs inside Cheat Engine.
Match all three **x64** runtimes to the DLL you choose.
Run `dotnet --list-runtimes` and look for `Microsoft.NETCore.App`, `Microsoft.AspNetCore.App` and `Microsoft.WindowsDesktop.App`.

| Plugin build | Host TFM | Version for each framework | Installed runtimes |
|---|---|---|---|
| v2.2.0 ZIP or default source build | `net11.0` | `11.0.0` | 11.0.1 or later 11.0.x |
| v2.0.0 ZIP or .NET 10 build in `artifacts/dist/sdk10` | `net10.0` | `10.0.0` | 10.0.x |

The gateway executable is self-contained and does not use Cheat Engine's runtime configuration.

Close Cheat Engine before editing `ce.runtimeconfig.json` beside its executable.
The selection applies to every managed plugin.
Preserve unrelated settings.
Use the following configuration for the .NET 11 build.
If you built the .NET 10 compatibility version, use the TFM and versions from the second row instead.

```json
{
  "runtimeOptions": {
    "tfm": "net11.0",
    "rollForward": "LatestMinor",
    "frameworks": [
      { "name": "Microsoft.NETCore.App", "version": "11.0.0" },
      { "name": "Microsoft.WindowsDesktop.App", "version": "11.0.0" },
      { "name": "Microsoft.AspNetCore.App", "version": "11.0.0" }
    ]
  }
}
```

Changes take effect when Cheat Engine restarts. If you are upgrading, replace the plugin and gateway before restarting.
Installing another runtime leaves the selected major version unchanged.

### 3. Enable the plugin

In Cheat Engine, open **Edit > Settings > Plugins**, add the deployed `CheatEngine.Mcp.dll`, and enable it.
The menu bar shows **MCP: Enabled** after the backend starts and its instance is published.
Click the indicator for its instance name, listening address, and log location.
Enabling the plugin does not attach Cheat Engine to a target process.

Enable the plugin separately in every Cheat Engine process you want to use.
Leave the port at its default `0` so each process gets a free port.

### 4. Connect an AI client

Register **one local stdio server** whose command is the absolute path to `CheatEngine.Mcp.Gateway.exe`.
For Codex, for example:

```powershell
codex mcp add cheatengine -- "C:\Tools\CheatEngine.Mcp\CheatEngine.Mcp.Gateway.exe"
codex mcp list
```

For a client that uses an `mcpServers` JSON object:

```json
{
  "mcpServers": {
    "cheatengine": {
      "command": "C:/Tools/CheatEngine.Mcp/CheatEngine.Mcp.Gateway.exe"
    }
  }
}
```

Use your client's equivalent command-based stdio setting if its format differs.
Restart the client session after changing MCP registration.
The client launches the gateway; double-clicking the executable does not configure a client.
A remote or browser-only client needs a Windows-local component capable of launching the gateway.

Cheat Engine 7.7.3 includes its own **AI Tools MCP** server, which is off by default.
See [connection setup and troubleshooting](../src/CheatEngine.Mcp.Resources/Knowledge/Documents/connection-troubleshooting.md#set-up-once) to verify this plugin and gateway connection.

## First use

Ask the client to **list Cheat Engine instances and inspect the selected target without changing memory**.
The intended call sequence is:

1. `instance_list()` returns verified plugin instances with `instanceId`, display name, Cheat Engine process ID, and plugin version, plus aggregate diagnostics for missing or rejected instances.
2. Choose the intended instance and pass its exact `instanceId` to `runtime_get_info` and `runtime_get_overview`.
3. Check whether Cheat Engine has a target process open.
   The instance's `processId` is Cheat Engine's PID; the target has its own PID.
4. Select a target in Cheat Engine or request a process attach through the tools exposed by the live MCP schema.
   Confirm the target before reading or changing it.

The gateway-local `instance_list` needs no `instanceId`; every routed Cheat Engine tool does.
There is no default or shared selected instance.
An empty list means the gateway is connected but has not found a verified, enabled plugin.
An ID changes when Cheat Engine restarts or the plugin is disabled and enabled again, so refresh `instance_list` before reusing one.

The server also offers the `attach_and_orient` guided prompt and the `cheatengine://docs/getting-started` resource.
The [tool map](../src/CheatEngine.Mcp.Resources/Knowledge/Documents/tool-map.md) describes tool domains and capability requirements; the live MCP schema is authoritative for this build's exact names and arguments.

## Multiple Cheat Engine instances

Open more than one Cheat Engine process and enable the plugin in each.
One gateway discovers them all.
Display names may repeat, so select by the returned `instanceId` and Cheat Engine PID.

The default name includes the Cheat Engine PID.
To give each process a label, set `MCP_INSTANCE_NAME` **before launching that process**:

```powershell
# First PowerShell window
$env:MCP_INSTANCE_NAME = 'game-a'
& 'C:\Program Files\Cheat Engine\cheatengine-x86_64.exe'
```

```powershell
# Second PowerShell window
$env:MCP_INSTANCE_NAME = 'game-b'
& 'C:\Program Files\Cheat Engine\cheatengine-x86_64.exe'
```

These are display labels, not routing keys.
An instance that stops is never replaced automatically by another one, even when their labels match.
Keep `Mcp:Port` at `0`; a fixed port must be unique across running instances.
The [connection guide](../src/CheatEngine.Mcp.Resources/Knowledge/Documents/connection-troubleshooting.md) explains discovery and stale IDs in more detail.

## Configuration

The defaults work without creating a file.
To change plugin settings, create `%APPDATA%\CheatEngine.Mcp\appsettings.json` and disable/re-enable the plugin.
The plugin reads, in increasing priority: built-in defaults, an optional `appsettings.json` beside the DLL, the user file, then the dedicated `MCP_*` environment overrides. No settings file is required for the default setup.
It reads settings once per activation.
Keep personal changes in the user file so updates preserve them.

A small optional user file looks like this:

```json
{
  "Mcp": {
    "EnableUnsafeLua": false,
    "Files": {
      "AllowedRoots": ["C:\\CheatEngine\\Files"]
    }
  },
  "CheatEngineClient": {
    "AllowedTableRoots": ["C:\\CheatEngine\\Tables"]
  }
}
```

The four capability switches `EnableUnsafeLua`, `EnableAutoAssembler`, `EnableTargetCodeExecution`, and `EnableKernelAccess` are `true` by default.
Set a switch to `false` to refuse its covered tools; `runtime_get_info.gates` reports the effective values.
The file and table allowed-root lists are empty by default, so host-file writes and table load/save need explicit local folders.
Capability switches refuse covered operations when disabled; they are not a sandbox for enabled operations.
See the [configuration reference](../src/CheatEngine.Mcp.Resources/Knowledge/Documents/configuration.md) and [safety guide](../src/CheatEngine.Mcp.Resources/Knowledge/Documents/safety.md) for every key and its effect.

| Override | Used by | When to set it |
| --- | --- | --- |
| `MCP_INSTANCE_NAME` | Plugin | Label one Cheat Engine process before launching it. |
| `MCP_DATA_DIRECTORY` | Plugin | Use a separate absolute directory for that process's user settings and logs. |
| `MCP_INSTANCE_DIRECTORY` | Plugin and gateway | Move the discovery registry; **both sides must use the same absolute directory**. |
| `MCP_HOST`, `MCP_PORT` | Plugin | Listener overrides; keep the loopback host and automatic port for normal use. |
| `MCP_GATEWAY_CALL_TIMEOUT_SECONDS` | Gateway | Set a routed-call timeout from 5 to 3600 seconds; default 45. |

The gateway also accepts `--instance-directory <absolute path>` and `--call-timeout-seconds <5..3600>`.
The call timeout includes discovery lookup, identity verification, connection setup and forwarding.
A timeout before forwarding reports `not_started`; after forwarding the host effect is `unknown` and the gateway never replays the operation.
Arguments override its environment variables.
If you move the registry, set `MCP_INSTANCE_DIRECTORY` for both the Cheat Engine and AI-client processes, or pass the matching directory to the gateway.
Do not set it to an empty value.
The default registry is `%LOCALAPPDATA%\CheatEngine.Mcp\instances`; its records contain access tokens and should stay private to the current user.

## Tools, resources, and prompts

Tools return structured results, including operation-specific failures and partial outcomes.
Some operations change Cheat Engine or target state; consult each tool's annotations, capability requirements, result, and cleanup guidance.

For a quick list of tool names, ask the client to read `cheatengine://tools`.
The gateway builds this Markdown index from its catalog and can serve it before a plugin connects.
For example, an initialized MCP client can send the following request without an `instanceId`.

```json
{"jsonrpc":"2.0","id":1,"method":"resources/read","params":{"uri":"cheatengine://tools"}}
```

Use `tools/list` for complete argument schemas. After selecting an instance, check `runtime_get_info` for its active settings.
The index alone cannot tell you whether an operation is available on that host.

The gateway serves project knowledge as `cheatengine://docs/{slug}` resources and guided prompts even without a running plugin.
Examples include [getting started](../src/CheatEngine.Mcp.Resources/Knowledge/Documents/getting-started.md), [workflows](../src/CheatEngine.Mcp.Resources/Knowledge/Documents/workflows.md), and [errors and recovery](../src/CheatEngine.Mcp.Resources/Knowledge/Documents/errors-and-recovery.md).
With an instance selected, live resources expose read-only snapshots under `cheatengine://instances/{instanceId}/...`.
Clients with resource completion support can suggest recently verified instance IDs and instance-specific names.

Resources created by MCP, such as named scans, jobs, allocations, and patches, have an activation lifetime.
Cheat Engine-owned state can persist after plugin disable.
Before switching targets or ending a session, inspect `runtime_list_resources` and use the relevant release or restore tools.
The [session workflows](../src/CheatEngine.Mcp.Resources/Knowledge/Documents/workflows.md) describe cleanup and recovery.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| The client shows no CheatEngine.Mcp tools | Confirm the gateway path and stdio registration, then inspect the client's MCP startup log. The gateway writes diagnostics to stderr. |
| `instance_list` is empty | Enable the plugin in Cheat Engine, confirm **MCP: Enabled**, use the same Windows account, and check that both sides use the same instance directory. |
| Cheat Engine cannot load the plugin | Check Cheat Engine 7.7 x64, `CheatEngine.Mcp.dll`, all three x64 .NET 11 runtimes for the release DLL, and CE's `ce.runtimeconfig.json`. |
| One of several instances fails to start | Leave the port at `0`, or give each process a distinct fixed port. |
| A previously working ID is unavailable | Refresh `instance_list`; restart and re-enable create new IDs. Do not redirect a failed call to another instance. |
| The gateway warns about a different or unknown plugin version | Check the plugin DLL and the executable path in your MCP client. Replace both from one ZIP, reconnect, then refresh `instance_list`. The warning leaves routing available. |
| A managed job stop reports `stop_pending` | The job is still stopping. Wait briefly, then repeat `runtime_stop_job` with the same job ID if the response is retryable. |
| A tool reports no target | Select the intended target in Cheat Engine or attach through the chosen instance's process tools. |
| Attaching after opening a file is refused | Select the process in Cheat Engine or restart Cheat Engine before attaching again. The refusal preserves the open file. |
| A setting prevents enable | Correct the named `Mcp` key or `MCP_*` variable, then re-enable the plugin. |
| A routed call times out | Inspect the instance and the target before repeating a mutation; its host effect may be unknown. |

Plugin logs are written per Cheat Engine PID to `%APPDATA%\CheatEngine.Mcp\CheatEngine.Mcp.<pid>.log`, or to `MCP_DATA_DIRECTORY` when set.
A load failure can occur before that log exists.
See [connection troubleshooting](../src/CheatEngine.Mcp.Resources/Knowledge/Documents/connection-troubleshooting.md) for status details and recovery steps.
Its [support report checklist](../src/CheatEngine.Mcp.Resources/Knowledge/Documents/connection-troubleshooting.md#support-report-checklist) lists the versions, error fields and redacted excerpts to include when reporting a problem.

### Updating or removing the installation

1. Finish task cleanup, disable the plugin, close Cheat Engine and stop the client's MCP connection.
2. Before editing `ce.runtimeconfig.json`, keep a copy outside the installation folder so you can restore any custom runtime settings.
   [Prepare Cheat Engine's .NET host](#2-prepare-cheat-engines-net-host) for the new DLL.
   When upgrading from the 2.0.0 ZIP to the 2.2.0 ZIP, install all three x64 .NET 11 runtimes and select .NET 11 in `ce.runtimeconfig.json`.
   This setting affects every managed plugin in the installation.
3. Replace the plugin DLL and gateway together from one build.
4. Restart Cheat Engine, enable the plugin and reconnect the client to refresh its tool list.
   Call `instance_list` again to get the current instance IDs.

User settings survive because they are outside the distribution.
Keep the previous matching package and client registration as a rollback copy.
To roll back to the 2.0.0 ZIP, close Cheat Engine, stop the gateway and restore the previous plugin and gateway together.
Restore your saved .NET 10 host settings, including any custom `rollForward` policy, before restarting.
For a locked gateway, partial upgrade or rollback, follow the [recovery steps](../src/CheatEngine.Mcp.Resources/Knowledge/Documents/connection-troubleshooting.md#several-instances-updates-and-removal) before resuming work.

To remove the integration, release or manually restore task-owned state, disable the plugin, remove the gateway registration from the AI client, and then delete the deployment files.
Disabling the plugin does not automatically undo every Cheat Engine-owned change.

## Build from source

The default Debug and Release builds use [.NET SDK 11.0.101](../global.json).
By default, all MCP projects target `net11.0`.
The standalone Native AOT gateway includes its runtime.
Only the plugin needs the host frameworks listed above.
PowerShell 7 and the Windows C++ build tools are needed for the Native AOT distribution.
Clone with `git clone --recurse-submodules`, or initialize the recorded dependency revisions from an existing checkout:

```powershell
git submodule update --init --recursive
dotnet restore CheatEngine.Mcp.slnx --locked-mode
dotnet build CheatEngine.Mcp.slnx -c Release --no-restore
dotnet test --solution CheatEngine.Mcp.slnx -c Release --no-restore --no-build --filter-not-trait Category=LiveQualification --filter-not-trait Category=NativeLua --fail-skips on
pwsh -NoProfile -File eng/Publish.ps1 -Configuration Release
```

For a .NET 10 host, install [SDK 10.0.405](../eng/dotnet10/global.json) and run `pwsh -NoProfile -File eng/dotnet10/Verify.ps1` from the repository root.
The script restores locked dependencies, builds and tests Debug and Release, then checks the plugin and Native AOT gateway in `artifacts/dist/sdk10`.
Keep both files from this local compatibility build together.
Only the .NET 11 distribution ships on GitHub for 2.2.0.
Run a fresh locked restore with the root SDK when switching back to development.

MCP 2.2.0 builds CheatEngine.SDK 3.1.0 and CheatEngine.Client 2.1.0 from the Git submodules in [`externals/`](../.gitmodules).
The [source notices](../THIRD-PARTY-NOTICES.md#source-dependencies) list the exact commits for this build.
Normal builds use the recorded commits.
Update both submodules together so the plugin and Client share one SDK revision.
Other NuGet dependencies are centrally versioned in [`Directory.Packages.props`](../Directory.Packages.props) and locked per project.
The plugin is framework-dependent inside Cheat Engine; the gateway is published as a self-contained Windows x64 Native AOT executable.
The [contributor guide](../CONTRIBUTING.md#build-and-test) covers CI checks, formatting, contract snapshots, and packaging.

To build and package the standard release downloads, use:

```powershell
pwsh -NoProfile -File eng/Release.ps1
```

This runs the publish pipeline and writes one verified ZIP plus `SHA256SUMS.txt` under `artifacts/releases/<version>/`.
To package an already published distribution without rebuilding it, pass `-DistributionPath artifacts/dist/release`.
For GitHub upload, that prebuilt distribution must also supply its sibling `artifacts/dist/release.release-manifest.json` and an independently reviewed SHA-256 digest; see [Releases](../CONTRIBUTING.md#releases).
GitHub upload is explicit; see [Releases](../CONTRIBUTING.md#releases).

## Verification

The [qualification checklist](../TODO.md) tracks outstanding evidence for this release.
The [disposable host checks](../src/CheatEngine.Mcp.Hosting/README.md#disposable-host-smoke-check) used earlier binaries.
They covered the tool index and a routed overview on CE 7.7.3.10978 x64, with separate .NET 11 and .NET 10 sessions.

Before the source layout change, both the .NET 10 and .NET 11 builds passed the isolated smoke test on Cheat Engine **7.7.3.10978 x64**.
The .NET 11 smoke test at [`a098e7c`](https://github.com/CheatEngineNet/CheatEngine.Mcp/commit/a098e7ccce2dd6a2daf16dccc18fcb026403f962) also confirmed discovery of all 213 tools on that host.
The test starts two private copies, loads the plugin in both and verifies that the gateway continues serving the remaining instance when the other shuts down.
Discovery alone does not verify every tool operation.
The older **7.7.0.10621** endpoint still needs a separate run.

Verification is split by the boundary being exercised:

| Layer | What it verifies |
| --- | --- |
| Portable tests | Tool behavior against Client doubles, input validation, contracts, resource limits, and real local HTTP/stdio routing. |
| Seeded fuzz tests | Bounded generated cases for value encoding, malformed input, pointer files, IL2CPP dumps, string discovery, vtables, and pointer chains. Seeds make failures reproducible. |
| NativeLua tests | The Lua bridge against a Lua 5.3 x64 DLL, without starting Cheat Engine or attaching to a target. |
| Live qualification | Known-value workflows in private Cheat Engine copies with disposable targets, plus isolation, restart, and cleanup checks. Requires explicit opt-in. |
| Distribution checks | Loading the bundled plugin in isolation and checking the published gateway's MCP protocol. |

The [all-tool qualification report](../docs/qualification/all-tools/README.md) distinguishes positive adapter evidence, routing checks, expected refusals, and verified native behavior for each tool.
A passing portable suite or successful routing call does not establish native success for every tool.
See the [test project guide](../tests/CheatEngine.Mcp.Tests/README.md) and [live qualification instructions](../CONTRIBUTING.md#live-qualification) for prerequisites and commands.

For 2.0, native qualification of six optional DBK/DBVM operations is deferred because a suitable
environment is unavailable. They remain unqualified under their existing capability gates;
this is an accepted release limitation. See the [qualification scope](../docs/qualification/all-tools/README.md#accepted-20-qualification-limit)
for the affected operations and the remaining release gates.
