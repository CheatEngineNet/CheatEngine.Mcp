# Live-test infrastructure attribution

MCP's live tests use helpers adapted from six files in the MIT-licensed
[CheatEngine.Client test suite](https://github.com/CheatEngineNet/CheatEngine.Client/tree/f88de3d843252c9139f08c71531a02f03c0516bb/tests/CheatEngine.Client.Tests/LiveQualification).
The table maps the original files at commit `f88de3d843252c9139f08c71531a02f03c0516bb` to this directory.

| Original Client file | MCP test files |
| --- | --- |
| `CheatEngineInstallation.cs` | [CheatEngineInstallation.cs](CheatEngineInstallation.cs) |
| `CheatEngineRegistryGuard.cs` | [CheatEngineRegistryGuard.cs](CheatEngineRegistryGuard.cs) |
| `CheatEngineUserState.cs` | [ICheatEngineUserStateGuard.cs](ICheatEngineUserStateGuard.cs) and [ICheatEngineUserStateScope.cs](ICheatEngineUserStateScope.cs) |
| `DebugOutputCapture.cs` | [DebugOutputCapture.cs](DebugOutputCapture.cs) |
| `RegistrySnapshot.cs` | [RegistrySnapshot.cs](RegistrySnapshot.cs) |
| `SandboxLayout.cs` | [SandboxLayout.cs](SandboxLayout.cs) |

Copyright (c) 2026 AriusII, ShadowNineX and CheatEngine.Client contributors.
The [MIT License](../../../../THIRD-PARTY-NOTICES.md#mit-license) applies with the copyright line above.
See the [original license](https://github.com/CheatEngineNet/CheatEngine.Client/blob/f88de3d843252c9139f08c71531a02f03c0516bb/LICENSE).

The helpers copy the installation, capture debug output, back up settings and recover state after a crash.
They use the path checks in MCP's test opt-in policy. The runtime Client assemblies are built separately
from the pinned `externals/CheatEngine.Client` submodule.
