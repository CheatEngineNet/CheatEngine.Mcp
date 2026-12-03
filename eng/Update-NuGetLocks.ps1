[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Run this helper on Windows to regenerate Native AOT locks.' }
Set-Location (Join-Path $PSScriptRoot '..')

function Invoke-LockRestore {
    param([string] $Target, [switch] $Locked, [string[]] $Properties = @())
    $mode = if ($Locked) { '--locked-mode' } else { '--force-evaluate' }
    dotnet restore $Target $mode @Properties
    if ($LASTEXITCODE -ne 0) { throw "Restore of '$Target' failed (exit $LASTEXITCODE)." }
}

Invoke-LockRestore 'CheatEngine.Mcp.slnx'
Invoke-LockRestore 'srcs/CheatEngine.Mcp.Gateway' -Properties @('-p:PublishProfile=Standalone')

Invoke-LockRestore 'CheatEngine.Mcp.slnx' -Locked
Invoke-LockRestore 'srcs/CheatEngine.Mcp.Gateway' -Locked -Properties @('-p:PublishProfile=Standalone')
