<div align="center">

# CheatEngine.Mcp

Connect an MCP client to one or more Cheat Engine 7.7 instances on Windows x64.

[![Build](https://img.shields.io/github/actions/workflow/status/CheatEngineNet/CheatEngine.Mcp/build.yml?branch=main&style=flat-square)](https://github.com/CheatEngineNet/CheatEngine.Mcp/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/CheatEngineNet/CheatEngine.Mcp?style=flat-square)](https://github.com/CheatEngineNet/CheatEngine.Mcp/releases/latest)

[Documentation](https://cheatenginenet.github.io/docs/mcp/) &middot; [Quick start](#install-and-connect) &middot; [Setup guide](docs/setup.md) &middot; [Changelog](CHANGELOG.md) &middot; [Contributing](CONTRIBUTING.md) &middot; [Join the Discord](https://discord.gg/2xRrEEW7H)

</div>

## How it works

The **plugin** runs inside Cheat Engine.
Your AI client starts the **gateway** over stdio.
The gateway lists available instances and routes each request to the one you choose.

<a id="capabilities"></a>

Use the [tool map](src/CheatEngine.Mcp.Resources/Knowledge/Documents/tool-map.md) to find a capability or the [workflow index](src/CheatEngine.Mcp.Resources/Knowledge/Documents/workflows.md) to follow a task.
Only connect clients you trust and use software you own or have permission to work with.
Review the [capability settings](docs/setup.md#configuration) before enabling the plugin.
The four optional capability switches default to enabled.

### Inspect the current instance

Use a matching gateway and plugin build.
Reconnect your MCP client after an upgrade to refresh its tool list.
The gateway advertises 213 tools, including `instance_list`.
Read `cheatengine://tools` for a compact index by domain, then use `tools/list` for the argument schemas.
Discovery starts no scans, callbacks or debugger sessions.

- Ask which table is loaded or whether an attachment is present with `table_get_status`.
  Use `record_get` with `includeDiagnostics: true` to check a record's cached readability and elapsed activation time.
- Check `symbol_get_status` before relying on names.
  Use `code_get_comments` with `includeHeaders: true` to distinguish a line comment from an address header.
  The `paused` flag in `debugger_get_status` is separate from `broken`.
- On a completed independent scanner, save a baseline with `scan_save_results`, list it with `scan_get_details` and pass `savedResultName` to `scan_next`.
  The [scan guide](src/CheatEngine.Mcp.Resources/Knowledge/Documents/value-scans.md) explains the lifetime of a saved result.

## Install and connect

<a id="1-get-the-deployment-files"></a>

Download [CheatEngine.Mcp 2.2.0 for Windows x64](https://github.com/CheatEngineNet/CheatEngine.Mcp/releases/tag/v2.2.0) and extract `CheatEngine.Mcp-2.2.0-win-x64.zip`.
Use the plugin and gateway from the same build.

| Build | Cheat Engine host | Where to start |
| --- | --- | --- |
| 2.2.0 ZIP or default source build | .NET 11 x64 | Follow the steps below. |
| 2.2.0 compatibility build | .NET 10 x64 | [Build from source](docs/setup.md#build-from-source) with SDK 10.0.405. |

If you are upgrading from the .NET 10 release (v2.0.0), check the host configuration before loading the new DLL.
All managed plugins in that installation share the selected runtime.

<a id="2-prepare-cheat-engines-net-host"></a>
<a id="3-enable-the-plugin"></a>
<a id="4-connect-an-ai-client"></a>

1. Put the files together in a permanent folder, such as `C:\Tools\CheatEngine.Mcp`.
2. Close Cheat Engine and [check its host configuration](docs/setup.md#2-prepare-cheat-engines-net-host).
   The release ZIP needs the x64 .NET, Windows Desktop and ASP.NET Core runtimes on 11.0.1 or a later 11.0.x patch.
   The gateway is self-contained.
3. Open **Edit > Settings > Plugins** in Cheat Engine.
   Add and enable **`CheatEngine.Mcp.dll`**.
   Look for **MCP: Enabled** on the menu bar.
4. Configure your client to launch **`CheatEngine.Mcp.Gateway.exe`**.
   For example, run these commands in PowerShell for Codex.

```powershell
codex mcp add cheatengine -- "C:\Tools\CheatEngine.Mcp\CheatEngine.Mcp.Gateway.exe"
codex mcp list
```

See [client configuration examples](docs/setup.md#4-connect-an-ai-client) for other clients.

## First use

Try this read-only check in a new client session.

> List available instances with `instance_list`.
> If several are running, ask me which to use.
> Call `runtime_get_info` with that exact `instanceId` and report the version and active capability settings.

<a id="multiple-cheat-engine-instances"></a>

Each instance gets a new ID after a restart or re-enable.
Refresh the list before sending more requests.
If the list is empty, check **MCP: Enabled** and confirm the gateway and Cheat Engine run under the same Windows account.

<a id="configuration"></a>
<a id="tools-resources-and-prompts"></a>
<a id="troubleshooting"></a>
<a id="updating-or-removing-the-installation"></a>

| I need to... | Guide |
| --- | --- |
| Choose between running instances | [Instance selection](docs/setup.md#multiple-cheat-engine-instances) |
| Control which features are available | [Configuration](docs/setup.md#configuration) |
| Discover supported requests | [Tools, resources and prompts](docs/setup.md#tools-resources-and-prompts) |
| Fix a connection or change versions | [Troubleshooting](docs/setup.md#troubleshooting) and [upgrades](docs/setup.md#updating-or-removing-the-installation) |

## Build from source

Use [SDK 11.0.101](global.json), PowerShell 7 and the Windows C++ build tools for Native AOT.
The source build uses the pinned CheatEngine.SDK 3.1.0 and CheatEngine.Client 2.1.0 projects.
No local NuGet feed is required.
Update the submodules before building so the plugin and Client share one SDK revision.
Run from the repository root.

```powershell
git submodule update --init --recursive
pwsh -NoProfile -File eng/Publish.ps1 -Configuration Release
```

The deployable files are in `artifacts/dist/release/`.
See [build and packaging](docs/setup.md#build-from-source) for the .NET 10 compatibility build and ZIP commands.

<a id="verification"></a>

[Verification](docs/setup.md#verification) explains what the automated checks cover and which host versions still need qualification.

## Repository layout

| Project | Responsibility |
| --- | --- |
| [Core](src/CheatEngine.Mcp.Core/README.md) | Shared composition, contracts, target state, and tool execution. |
| [Tools](src/CheatEngine.Mcp.Tools/README.md) | MCP tools grouped by Cheat Engine operation. |
| [Resources](src/CheatEngine.Mcp.Resources/README.md) | Embedded knowledge and live MCP resources. |
| [Prompts](src/CheatEngine.Mcp.Prompts/README.md) | Guided workflows and server instructions. |
| [Hosting](src/CheatEngine.Mcp.Hosting/README.md) | Backend hosting, discovery, and gateway routing. |
| [Plugin](src/CheatEngine.Mcp.Plugin/README.md) | Cheat Engine entry point, activation lifecycle, Lua bridge, and logging. |
| [Gateway](src/CheatEngine.Mcp.Gateway/README.md) | Stdio executable and composition root. |
| [Tests](tests/CheatEngine.Mcp.Tests/README.md) | Contracts, offline integration, NativeLua, and live qualification. |
| [LiveTarget](tests/CheatEngine.Mcp.LiveTarget/README.md) | Disposable process used by live qualification. |

Each linked README documents its own project's layout, dependencies, and contribution boundaries.

## Migration, contributing, and license

Version 2 is a breaking redesign of CeMCP 1.x.
Use the matching gateway with the bundled plugin DLL.
Update tool names and result handling, and pass an explicit instance ID.
Consult the [tool map](src/CheatEngine.Mcp.Resources/Knowledge/Documents/tool-map.md) when migrating scripts or prompts.

Use CheatEngine.Mcp only on software you own or are authorized to modify.
Read [SECURITY.md](SECURITY.md) for the trust boundary and private vulnerability reporting, and [CONTRIBUTING.md](CONTRIBUTING.md) before submitting changes.
The project uses the [MIT license](LICENSE).
See the dependency licenses and attribution in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
