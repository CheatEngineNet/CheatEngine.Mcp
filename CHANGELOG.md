# Changelog

## Unreleased

### Client tools

- Rebuild both binaries from the same revision and refresh the MCP tool list.
  Existing calls keep their defaults.
  The four new calls are `scan_save_results`, `scan_get_details`, `symbol_get_status` and `table_get_status`.
- Independent scans can use a saved comparison with `scan_next.savedResultName`.
  Resetting or deleting the scanner discards its baselines.
  The visible scanner still compares to its previous results.
- Request `record_get.includeDiagnostics` or `code_get_comments.includeHeaders` for additional metadata.
  The optional `debugger_get_status.paused` flag describes a target pause.
  Keep using `broken` for a stopped context.
  Supplied-byte previews use the Client decoder when available.

### Choosing a build

- Source builds use CheatEngine.SDK 3 and CheatEngine.Client 2.
  After pulling, run `git submodule update --init --recursive` and rebuild the full distribution.
  The default build uses Microsoft.Extensions 11.0.1 and the .NET 10 build keeps 10.0.16.
  The plugin configuration and MCP protocol are unchanged.
  Developers extending the plugin can keep their Client `Configure` override.
  Direct SDK plugins must [update both lifecycle callbacks](https://github.com/CheatEngineNet/CheatEngine.SDK/blob/7ca41f85eb31a31cd10299514fb6964c88809c35/MIGRATION.md).
- The default source build, including Release, produces a `net11.0` plugin. Use .NET SDK `11.0.101` to build it.
  Check the [host setup](docs/setup.md#2-prepare-cheat-engines-net-host) before switching. The host configuration
  selects the runtime for every managed plugin in that Cheat Engine installation.
- The published **v2.0.0 ZIP** still targets .NET 10. For a .NET 10 source build, run
  `pwsh -NoProfile -File eng/dotnet10/Verify.ps1` with SDK `10.0.405` installed. Use the resulting
  `artifacts/dist/sdk10` directory. Always install the plugin and gateway from the same build.

### Updating a source checkout

1. Update direct project references, solution filters, scripts and CI path filters using the table below.
   The solution name and deployed filenames are unchanged.
2. Run `git submodule update --init --recursive` at the repository root. This checks out the reviewed
   SDK and Client commits in `externals/`. Keep that folder at the repository root.
   The plugin resolves analyzers and generators in the new `src/` layout and in older checkouts
   with separate `analyzers/` and `source-generators/` folders. No manual project edits are needed.
3. Run `dotnet restore CheatEngine.Mcp.slnx --locked-mode`, then
   `dotnet build CheatEngine.Mcp.slnx -c Release --no-restore`. Follow the
   [source build instructions](README.md#build-from-source) to publish the complete distribution.

| Previous path | Current path |
| --- | --- |
| `libs/CheatEngine.Mcp.Core/` | [`src/CheatEngine.Mcp.Core/`](src/CheatEngine.Mcp.Core/) |
| `srcs/CheatEngine.Mcp.Plugin/` | [`src/CheatEngine.Mcp.Plugin/`](src/CheatEngine.Mcp.Plugin/) |
| `srcs/CheatEngine.Mcp.Gateway/` | [`src/CheatEngine.Mcp.Gateway/`](src/CheatEngine.Mcp.Gateway/) |
| `srcs/` for Hosting, Prompts, Resources and Tools | [`src/`](src/) with the same project names |

### Fixes

- Gateway schema generation now preserves case-sensitive property names. When adding the required
  `instanceId` argument, the gateway keeps an existing `InstanceId` property distinct and removes duplicate
  requirements for the exact routing key. Existing clients can keep their tool calls and settings.
- The plugin retains directory handles for the duration of native calls. Publication and ZIP creation now
  check the same file inventory, hashes and source revisions.
