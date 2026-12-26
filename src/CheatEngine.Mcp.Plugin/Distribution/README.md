# CheatEngine.Mcp plugin

**[Current MCP documentation](https://cheatenginenet.github.io/docs/mcp/getting-started/)**

This distribution contains one Cheat Engine plugin DLL, `CheatEngine.Mcp.dll`, and a separate gateway executable.
The MCP 2.2.0 plugin includes CheatEngine.SDK 3.1.0 and CheatEngine.Client 2.1.0.
The plugin embeds its managed dependencies and native Lua bridge using Costura/Fody; no SDK or Core DLLs, plugin
dependency manifest, or plugin runtime configuration file need to be installed beside it.
Costura extracts the native bridge to its per-user temporary cache when loading it.

## Requirements

Use Cheat Engine 7.7 x64 on Windows x64.
The **2.2.0 release ZIP requires .NET 11** for the plugin.
The gateway is self-contained.
If you are upgrading from 2.0.0, check the host runtime before replacing the DLL.
The host configuration affects every managed plugin in that installation.

1. Run `dotnet --list-runtimes` and check for x64 versions of `Microsoft.NETCore.App`, `Microsoft.AspNetCore.App` and `Microsoft.WindowsDesktop.App`.
   Install patch 11.0.1 or a newer 11.0.x patch for all three.
2. Close Cheat Engine and locate `ce.runtimeconfig.json` beside its executable.
   Before editing it, save a copy outside the installation folder so you can restore custom runtime settings.
   Set `runtimeOptions.tfm` to `net11.0` and all three versions under `runtimeOptions.frameworks` to `11.0.0` with `LatestMinor` roll-forward.
   Preserve unrelated settings.
3. For a [local .NET 10 compatibility build](https://github.com/CheatEngineNet/CheatEngine.Mcp/blob/v2.2.0/docs/setup.md#build-from-source), use the matching x64 10.0.x runtimes, `net10.0` and `10.0.0` instead.

## Enable

In Cheat Engine, open **Edit > Settings > Plugins**, choose **Add new**, and select `CheatEngine.Mcp.dll` in this folder.
Enable its checkbox and close the dialog.
The plugin then starts a local authenticated MCP backend and publishes its instance for the gateway.
It does not attach to a target process on enable.

The AI client must start `CheatEngine.Mcp.Gateway.exe` from this distribution as a local stdio MCP server.
Reconnect after an upgrade to refresh the list of 213 tools.
Read `cheatengine://tools` for a compact index, then check `tools/list` for complete argument schemas.
Use `instance_list` to find the current `instanceId`, then pass that ID to each routed tool call.
Keep the gateway and Cheat Engine under the same Windows user.

## Configuration and updates

Defaults are built in; no configuration file is needed for the default setup.
Put personal settings in `%APPDATA%\CheatEngine.Mcp\appsettings.json` or set `MCP_DATA_DIRECTORY` to an absolute data
directory.
Host-file writes require `Mcp:Files:AllowedRoots`; table load and save require `CheatEngineClient:AllowedTableRoots`.
File reads still require an absolute local path accepted by the path policy, which refuses the data and instance
directories.
The `Mcp:EnableUnsafeLua`, `Mcp:EnableAutoAssembler`, `Mcp:EnableTargetCodeExecution` and `Mcp:EnableKernelAccess`
switches are on by default; set one to `false` to refuse its tools, and read their state in the `gates` of
`runtime_get_info`.
Disable and re-enable the plugin after changing its settings.
Logs are written to the data directory as `CheatEngine.Mcp.<CE PID>.log`.

To update, disable the plugin, close Cheat Engine and stop the gateway.
Follow [Requirements](#requirements) to select .NET 11 in `ce.runtimeconfig.json` before restarting with the 2.2.0 ZIP.
If the 2.1.0 ZIP already works on this host, keep its .NET 11 configuration.
Replace `CheatEngine.Mcp.dll` and `CheatEngine.Mcp.Gateway.exe` together from the same release.
If the gateway warns about a version mismatch, check the plugin entry and the client launch path, then reconnect.
To roll back to the 2.0.0 ZIP, restore both binaries and your saved .NET 10 host settings while Cheat Engine and the gateway are closed.
Remove an old folder-based plugin entry before adding this DLL.
Keep personal settings in the user data directory.

Use the plugin only with software you own or are authorized to inspect or modify.
The `LICENSE` and `THIRD-PARTY-NOTICES.md` files in this folder describe the redistributed components;
`THIRD-PARTY-NOTICES.md` reproduces every license text it cites.
