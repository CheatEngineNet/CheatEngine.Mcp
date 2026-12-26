# Native qualification and release checklist

Use the [roadmap](ROADMAP.md) for implemented features and the [all-tool evidence map](docs/qualification/all-tools/README.md)
for native results. This file tracks the remaining evidence needed for a qualified release.

The old 2.0 candidate `69e1a43` verified 200 of its 207 tools. The current gateway lists 213 tools.
Those counts describe different revisions and different tests. The
[focused host checks](src/CheatEngine.Mcp.Hosting/README.md#disposable-host-smoke-check) cover startup,
discovery and routing. They cannot establish native success for all 213 operations.

## Gates for a future qualified release

- [ ] Freeze one clean plugin, Native AOT gateway and matching source pair. Verify the SDK and Client
  revisions, lock files, release manifest and distribution hashes. Keep private test feeds separate.
- [ ] Obtain fresh receipts for the exact candidate, host executable, vendor scripts, CLR and architecture.
  Use the [disposable host matrix](ROADMAP.md#qualification-boundary). Every required native success,
  restart and cleanup case must pass on the frozen candidate before claiming qualification. Only the six
  explicitly deferred kernel operations below were exempt for 2.0. The independent
  `symbol_enable_sources` case remains required. Keep refusals, skipped cases and failures separate.
  CE 7.7.0.10621 remains unverified for this change. Preserve Client's `Unknown/NotExecuted` results.
- [ ] Regenerate the per-tool report from one candidate. Keep `nativeQualificationComplete=false`
  while any native case is unverified, including deferred operations.
- [ ] Obtain independent qualification review. Publishing requires a separate maintainer request.

## Accepted qualification limits for 2.0

On 2026-10-27 the maintainer explicitly deferred kernel/DBVM native qualification because
a suitable environment is unavailable. These six operations remain unqualified and are
excluded from the release-blocking native cases for 2.0:
`kernel_initialize_dbvm`, `kernel_poll_watch`, `kernel_read_physical`, `kernel_start_watch`,
`kernel_translate_address` and `kernel_write_physical`.

Document this limitation in the release; do not count the deferral as a passing native test.
Keep the existing capability gates. Do not change drivers, VBS, Spectre mitigations, boot or
virtualization settings to close this item. The [kernel plan](docs/qualification/all-tools/later-kernel-test.md)
is retained for future work only; resume it only on a new maintainer request with suitable prerequisites.
This deferral does not include `symbol_enable_sources` or the other release gates above.

## Blocked native work

- [ ] **Historical scanner/provider failure:** the earlier `e0420ee` workflow session terminated with
  `C0000409` / corrupt-list-entry fast-fail, and a separate diagnostic observed a negative provider stack top.
  The matching dump has no validated caller stack. A reviewed, isolated diagnostic capture subsequently
  recorded 2,344 healthy observations with no overflow; this is non-reproduction, not a cause or fix.
  The later `69e1a43` scanner session passed, establishing non-reproduction only.
  Preserve its raw trace and the failed receipts. Do not repeat an unchanged diagnostic.
- [ ] **Historical provider-state failure:** establish the cause of the old `-101889`
  state. Resume only with new evidence containing the provider pointer, thread IDs,
  Lua state identity/generation and raw fields, alongside healthy-state calibration.
  Successful replays establish non-reproduction only.
- [ ] **Historical debugger/SDK failures:** establish the monitor-overlap `SEHException`
  cause and account for the earlier frame-restoration/compiler failure. Resume only with
  a matching native dump/stack, event sequence and exact module identities, or another
  concrete new artifact. Do not rerun the unchanged observer scenario.
- [ ] **`symbol_enable_sources`:** obtain a reviewed network-isolated execution path or
  a separately qualified local-only CE API, a matching image/PDB and independent effect
  readback. The audited current CE path selects a public symbol server; existing local
  DLL/PDB registration fixtures do not qualify source enabling. Requested-API preflight and
  kernel-only failure reporting were repaired locally; these do not establish native success.
  See the [source qualification plan](docs/qualification/all-tools/symbol-source-test.md).

## Repository handoff

Named scans remain synchronous under the pinned Client contract.
An asynchronous scan lifecycle needs Client/SDK support and native qualification; moving the current call to a background job would still block Cheat Engine's main thread.
Keep that follow-up separate from the gateway deadline and discovery-diagnostic fixes.

The [November checkpoint](https://github.com/CheatEngineNet/CheatEngine.Mcp/blob/ab8c5d5a22e08009dc839faa8c54494408dd2d9f/TODO.md#evidence-already-recorded)
retains the earlier receipts and investigation history. Preserve ignored qualification artifacts,
rollback binaries and installed CE state. Keep source activation and kernel work deferred. Resume a
blocked investigation only with new evidence and maintainer authorization.
