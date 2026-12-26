# Changelog

## 2.2.0

### Upgrading from 2.1.0

Replace `CheatEngine.Mcp.dll` and `CheatEngine.Mcp.Gateway.exe` together from the Windows x64 ZIP.
Reconnect your MCP client and refresh `instance_list` to get the current instance IDs.
Existing tool names, arguments, capability defaults and .NET 11 host settings stay the same.
For a .NET 10 host, use the [compatibility build](docs/setup.md#build-from-source).

### Discovery and job recovery

- Read `cheatengine://tools` for a compact index of all 213 tools by domain, even while Cheat Engine is closed.
  Use `tools/list` for argument schemas and `runtime_get_info` for the selected instance's capabilities.
- The gateway warns if a verified plugin reports a different or unrecognized version.
  Routing remains available.
  Check the client launch path and plugin DLL against the same ZIP.
- Cancelling a request while it waits for a shared connection preserves healthy connections, including in a full pool.
- Managed job polls now return items, progress and completion state from one snapshot.
  If a stop request is cancelled before the worker gets the signal, the job remains available.
  After the signal, a retryable `partial_effect` with `stop_pending` means cleanup is still in progress.
  Retry `runtime_stop_job` with the same job ID.

### Source builds

The plugin bundles CheatEngine.SDK 3.1.0 and CheatEngine.Client 2.1.0 from pinned source revisions.
After pulling, run `git submodule update --init --recursive` and restore with `--locked-mode`.
Maintainers updating the pins can [check all three Git references](CONTRIBUTING.md#updating-client-and-sdk-sources)
with `eng/Test-SourcePins.ps1`.
ZIP users need no separate SDK or Client packages.

The [native qualification checklist](TODO.md) separates earlier host checks from release-specific verification.
The minimum CE 7.7.0.10621 host and full tool catalog remain unverified for this release.

## 2.1.0

### Upgrading from 2.0.0

The Windows x64 ZIP now requires **.NET 11** for the Cheat Engine plugin.
Check the [host setup](docs/setup.md#2-prepare-cheat-engines-net-host) before replacing the DLL.
The host runtime applies to every managed plugin in the same Cheat Engine installation.
Replace the plugin and gateway together, then reconnect your MCP client to refresh its tool list.
The gateway is self-contained.
Existing tool calls and configuration keep their defaults.

### Client tools

The gateway now advertises 213 tools, including four new calls.

- Save the results of a completed independent scan with `scan_save_results`.
  Use `scan_get_details` to see the available names, then pass `savedResultName` to `scan_next` to compare against one.
  Resetting or deleting the scanner discards its saved results.
  The visible scanner still compares to its previous results.
- Check symbol readiness with `symbol_get_status`.
- Check a loaded table's format version or look up an attachment with `table_get_status`.

Existing calls expose more detail.

- Request `record_get.includeDiagnostics` for cached readability and elapsed activation time.
- Set `code_get_comments.includeHeaders` to read address headers separately from comments.
  Supplied-byte previews use the Client decoder when available.
- Read `debugger_get_status.paused` for a target pause.
  Keep using `broken` for a stopped debugger context.

### Choosing a build

- Source builds use CheatEngine.SDK 3 and CheatEngine.Client 2.
  After pulling, run `git submodule update --init --recursive` and rebuild the full distribution.
  The default build uses Microsoft.Extensions 11.0.1 and the .NET 10 build keeps 10.0.16.
  The plugin configuration and MCP protocol are unchanged.
  Developers extending the plugin can keep their Client `Configure` override.
  Direct SDK plugins must [update both lifecycle callbacks](https://github.com/CheatEngineNet/CheatEngine.SDK/blob/v3.0.0/MIGRATION.md).
- Use SDK `11.0.101` for the default `net11.0` build.
- For a .NET 10 host, run `pwsh -NoProfile -File eng/dotnet10/Verify.ps1` with SDK `10.0.405` installed.
  Use the plugin and gateway from `artifacts/dist/sdk10`.

### Updating a source checkout

1. Update direct project references, solution filters, scripts and CI path filters using the table below.
   The solution name and deployed filenames are unchanged.
2. Run `git submodule update --init --recursive` at the repository root.
   This checks out the reviewed SDK and Client commits in `externals/`.
   Keep that folder at the repository root.
   The plugin resolves analyzers and generators in the new `src/` layout and in older checkouts with separate `analyzers/` and `source-generators/` folders.
3. Run `dotnet restore CheatEngine.Mcp.slnx --locked-mode`, then `dotnet build CheatEngine.Mcp.slnx -c Release --no-restore`.
   Follow the [source build instructions](README.md#build-from-source) to publish the complete distribution.

| Previous path | Current path |
| --- | --- |
| `libs/CheatEngine.Mcp.Core/` | [`src/CheatEngine.Mcp.Core/`](src/CheatEngine.Mcp.Core/) |
| `srcs/CheatEngine.Mcp.Plugin/` | [`src/CheatEngine.Mcp.Plugin/`](src/CheatEngine.Mcp.Plugin/) |
| `srcs/CheatEngine.Mcp.Gateway/` | [`src/CheatEngine.Mcp.Gateway/`](src/CheatEngine.Mcp.Gateway/) |
| `srcs/` for Hosting, Prompts, Resources and Tools | [`src/`](src/) with the same project names |

### Fixes

- The gateway now identifies itself to the plugin with the running build's version during initialization.
- Gateway schema generation preserves case-sensitive property names.
  When adding the required `instanceId` argument, the gateway keeps an existing `InstanceId` property distinct and removes duplicate requirements for the exact routing key.
- The plugin retains directory handles for the duration of native calls.
  Publication and ZIP creation now check the same file inventory, hashes and source revisions.

### Live test coverage

The Windows x64 test host for this release is Cheat Engine 7.7.3.10978 with .NET 11.
The minimum host 7.7.0.10621 was unavailable.
The six kernel and DBVM operations and external symbol-source activation remain outside the verified live coverage.
