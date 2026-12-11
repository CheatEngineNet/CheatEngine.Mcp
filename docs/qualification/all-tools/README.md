# Full tool qualification

**[Current MCP documentation](https://cheatenginenet.github.io/docs/mcp/)**

The current catalog contains 208 backend tools plus gateway `instance_list`. A verified native
case needs exact candidate identity, successful operation receipts, an independent result
or effect oracle, and cleanup evidence where applicable. Routing, refusals, portable tests
and Lua adapter tests do not establish native tool success.

## Current status

### Latest recorded 2.0 candidate - 2026-10-27

Source `69e1a43b5e0afcc5a013b6312044f428c1931afb`, Client `bc60c2dfc906b22bb0d2185ca3775142377d03b2`
and SDK `c8173a7ef45e4e37482a229cb88802f0ee15684e` have a later [per-tool report](../../../artifacts/release-repair-20261027/qualification-final/tool-results.json)
with **200 verified**, **zero failed-session observations** and **seven unverified** tools.
Its SHA-256 is `55104203D086E0F25338234FB996D39E2E1461FC0CCD387C161918820BD17012`.
The [final evidence review](../../../artifacts/release-repair-20261027/final-evidence-review.md) records 19 passing native sessions,
restored user state, unchanged installed CE files and no cleanup failures on that exact candidate.
It includes repeated plugin re-enable, active-resource cleanup and compiler reload evidence.
Portable Debug and Release each passed 6,019 tests, and NativeLua passed 825.

The six deferred kernel/DBVM operations and `symbol_enable_sources` remain unqualified, so `nativeQualificationComplete=false`.
The approved Sol/high review cleared ordinary qualification only; it was not an Astra run or full native qualification.
Passing scanner sessions do not explain the historical fast-fail or negative provider state.
This supersedes the older checkpoint's progress counts below, without erasing its failures.
Later source or binary candidates do not inherit these receipts, including the November stability fixes.
The subsequent SDK pin `9322037` has the same source tree as `c8173a7`; it is still a different recorded revision.

### Earlier frozen 2.0 checkpoint - 2026-10-27

The validated checkpoint is source `e0420eea243d2426d240da61bc1bc4f26ac6ae1d`, with Client
`bc60c2dfc906b22bb0d2185ca3775142377d03b2` and SDK `c8173a7ef45e4e37482a229cb88802f0ee15684e`.
[SDK PR #101](https://github.com/CheatEngineNet/CheatEngine.SDK/pull/101) passed its required checks and merged
upstream, preserving the recorded SDK commit on `main`.

The Debug and Release portable suites each passed **6,017**, NativeLua passed **822**, and SDK repository policy
passed **202**, with zero failures or skips. Three Client AOB properties each exercised 1,000 generated cases.
Style and whitespace verification used SDK 10.0.403, returned exit 0, and reported 0 of 1,711 formattable files changed.
Both configurations passed the isolated plugin-load and Native AOT gateway probes. The five-file Release ZIP,
checksum and source/dependency manifests were verified locally.

| Release checkpoint identity | SHA-256 |
|---|---|
| Plugin | `9E3BC1B309FDA1DA943882B60A36D5D3575463DCC5D86B9C78F4B4877715D605` |
| Gateway | `89E5DC88C40D184D9D7A5AEF9888149DD4267FB9F7897A4AED27C845BA0E2EBB` |
| Resumed per-tool report | `61CA7D5E47450D1A7DFB4584C2CA262657A9E62B9EC9EEB9F71CC3C2BF03A102` |

The checkpoint's resumed [per-tool report](../../../artifacts/final-release-20261027/qualification-resume-native-closeout/tool-results.json)
records **154 verified**, **15 observed only in failed sessions**, and **38 not verified** across 20 ordinary
sessions. Every session restored user state and left installed CE files unchanged. The failed scanner session
lacks graceful menu-disable evidence, which remains a cleanup failure. State workflows passed with the
profile-root run directory; the earlier path refusal still does not identify a raw NTSTATUS or prove its cause.
The three Windows-debugger scenarios, assembler, execution, symbol fixture, process creation, Mono, compiler
and managed injection passed on these exact binaries. Extended compiler reload and plugin re-enable remain
incomplete. The scanner failure and negative provider stack top remain unresolved.

The six kernel/DBVM cases remain the accepted deferral. Of the other 201 tools, **47 remain unqualified**.
`symbol_enable_sources` is still nondeferred and unqualified. The maintainer renewed ordinary CE testing
after the earlier stop instruction and explicitly kept WFP activation pending.

An isolated provider diagnostic subsequently completed with 2,344 records, no overflow and no negative top.
It restored user state and installed files, but uses diagnostic binaries and is excluded from qualification.
The [capture manifest](../../../artifacts/final-release-20261027/provider-capture/manifest.json) records its
source patches and input hashes. Its unscoped epoch/generation labels have a documented provenance
limitation. This healthy capture neither explains nor fixes the earlier failures.

This checkpoint is not final release qualification: `nativeQualificationComplete=false`, and the named Astra
final review remains open. Later documentation or source commits do not inherit this checkpoint's identities
or receipts. The [resumed readiness record](../../../artifacts/final-release-20261027/readiness-resumed-20261027.json) and
[format diagnostics](../../../artifacts/final-release-20261027/format-final-diagnostic.json) retain local evidence.

### Historical bundle 06

The earlier catalog-wide native report is **current-27 (2026-10-21): 200 verified,
7 unverified**, with `nativeQualificationComplete=false`. It applies only to bundle 06:

| Identity | Value |
|---|---|
| Product | `2.0.0-beta.4+1f987742b7fcd7760057a19508ddacbf2aad4bd8` |
| Plugin SHA-256 | `E05A449551716AC485E2C5897397D109584B94CBEC3444FD8C7461432CF0462B` |
| Gateway SHA-256 | `1FEEFE4975AE558C78932B63C93BAE7A97EB6DBA571C76402B87B63B0406467A` |
| Report SHA-256 | `E5A8293487BCCF155C28DBB72311FC86832A9F00FD54901F22B0123AD50C2BCE` |

The local [report](../../../artifacts/all-tools-goal/all-tools-current-27/tool-results.json)
contains the per-tool classifications. The seven open tools are `symbol_enable_sources`
and the six DBK/DBVM-dependent operations listed in [the current checklist](../../../TODO.md).
Later source changes and the separately qualified active-lifecycle scenario do not inherit
bundle 06's catalog-wide result.

## Accepted 2.0 qualification limit

On 2026-10-27 the maintainer deferred native qualification of the six DBK/DBVM operations
in the [kernel plan](later-kernel-test.md). They remain unqualified and are excluded from
the release-blocking native cases for 2.0 because a suitable environment is unavailable.
The deferral leaves their capability gates and historical results intact. Keep the
whole-catalog `nativeQualificationComplete=false`; an accepted release limitation is
separate from evidence that a native operation passed. `symbol_enable_sources` remains
open independently, along with the other [release gates](../../../TODO.md).

## Where to find the evidence

| Record | Purpose |
|---|---|
| [Current checklist](../../../TODO.md) | One list of remaining requirements and the prerequisites for resuming them |
| [Automated double audit](test-audit.md) | All 207 tools mapped to executed tests, assertion review and repaired evidence gaps |
| [Runner contracts](runners.md) | Maintained scenario boundaries and evidence requirements |
| [Kernel qualification plan](later-kernel-test.md) | Suitability, independent oracles and recovery prerequisites |
| [Symbol-source qualification plan](symbol-source-test.md) | Network isolation and independent symbol readback prerequisites |
| [Test project guide](../../../tests/CheatEngine.Mcp.Tests/README.md) | Portable, NativeLua and explicit live test execution |

Old checkpoint documents and release drafts were removed from the active tree. Their local
backups are under `artifacts/cleanup-20261025/document-history/`, and prior committed versions
remain in Git history. Raw evidence stays under ignored `artifacts/`; none of it is a second
work queue. Do not repeat unchanged diagnostic runs or mark an environment blocker passed.

## Reproduce the evidence report

After a locked restore and Release build, create a portable TRX from the repository root:

```powershell
dotnet test --project tests/CheatEngine.Mcp.Tests -c Release --no-restore --no-build --filter-not-trait Category=LiveQualification --filter-not-trait Category=NativeLua --fail-skips on --report-trx --report-trx-filename portable.trx --results-directory artifacts/all-tools/portable
```

The output is `artifacts/all-tools/portable/portable.trx`. This suite includes gateway-routing
tests, so supply that same file to **both** `-GatewayTrx` and `-PortableTrx` when calling
[`eng/Write-AllToolQualificationReport.ps1`](../../../eng/Write-AllToolQualificationReport.ps1):

```powershell
$portableTrx = './artifacts/all-tools/portable/portable.trx'
./eng/Write-AllToolQualificationReport.ps1 -GatewayTrx $portableTrx -PortableTrx $portableTrx -OutputDirectory './artifacts/all-tools/portable-report'
```

Use [the test guide](../../../tests/CheatEngine.Mcp.Tests/README.md) to create a separate
NativeLua TRX and pass its actual path with `-NativeLuaTrx` when that suite has been run.
Use a new output directory for each evidence report; the portable-only example does not
establish NativeLua or native-host qualification.
For native qualification, pass the exact candidate's session summaries with `-LiveSummaries`
as a PowerShell array. Do not combine different plugin/gateway hashes or change a frozen
candidate during a live session.

The output is `tool-results.json`. A failed session is `observed_in_failed_session`, never
`verified`; missing or duplicate required receipts leave the case unqualified. Review each
row and the session restoration/cleanup result before changing the checklist.
