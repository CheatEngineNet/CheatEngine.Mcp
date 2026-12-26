# CheatEngine.Mcp roadmap

MCP 2.2.0 pairs CheatEngine.SDK 3.1.0 with CheatEngine.Client 2.1.0.
Follow [setup](docs/setup.md) for the plugin and gateway,
[contributing](CONTRIBUTING.md) for source builds and the [release checklist](TODO.md) for outstanding
native evidence. Build with .NET 11 by default. Keep the .NET 10 compatibility checks.

## Implemented in source

| Area | Behavior and maintenance |
| --- | --- |
| Connection pool | [#72](https://github.com/CheatEngineNet/CheatEngine.Mcp/pull/72) and [#74](https://github.com/CheatEngineNet/CheatEngine.Mcp/pull/74) cover cancellation while renting a connection, including a full pool. Check cancellation before eviction and keep instance identities separate. |
| Operator diagnostics | A verified instance with a different or unknown plugin version produces a warning. Keep selection explicit and use the plugin and gateway from one ZIP. See [troubleshooting](docs/setup.md#troubleshooting). |
| Tool discovery | [Read-only workflows](src/CheatEngine.Mcp.Hosting/README.md#choose-a-read-only-tool) connect the compact index, task map and full schemas. The [loopback checks](src/CheatEngine.Mcp.Hosting/README.md#verification) compare serialized sizes and verify coverage of the catalog. Availability depends on the selected instance. |
| Jobs | A poll reads results, counters, progress and terminal state together. Cancellation before a stop preserves the job. Cancellation after the signal can leave a retryable partial effect. See [regression tests](tests/CheatEngine.Mcp.Tests/Core/JobRegistryTests.cs). |
| Build provenance | SDK owns CE integration. Client owns plugin workflows. MCP owns routing and transport. Follow the [pin and lock procedure](CONTRIBUTING.md) and check `eng/Test-SourcePins.ps1` against the upstream merges. Verify the five-file distribution and manifest on each build. |
| Transport comparison | [Private loopback measurements](src/CheatEngine.Mcp.Hosting/README.md#private-transport-comparison) found lower cost for a typed synthetic RPC. Keep the current authenticated backend and public MCP stdio protocol. The trial did not cover end-to-end CE workload or feature parity. |

## Qualification boundary

The [offline smoke checks](src/CheatEngine.Mcp.Hosting/README.md#disposable-host-smoke-check) on CE
7.7.3.10978 x64 cover plugin loading, instance discovery, the index and a routed overview. CE
7.7.0.10621 remains **unverified for these changes**. Check exact host, script and distribution hashes.
For a release, verify the declared minimum and newest official builds separately. Include relevant
intermediate builds whenever available. Use a fresh disposable Windows Sandbox or VM and a disposable
development target for each session. Leave the maintainer's installation untouched and keep CE binaries
and vendor scripts private. Do not infer native qualification from a matching version, a tested range's
endpoints or a list of 213 tools.

[Release evidence](TODO.md) is tracked separately. A release needs its own candidate and review.
Preserve existing gates, default capability settings and retained-resource cleanup. Visual dashboards
and CE interface customization are outside the functional scope.
