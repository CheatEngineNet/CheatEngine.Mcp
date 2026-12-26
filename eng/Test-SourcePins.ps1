# Check a coordinated SDK -> Client -> MCP update against the two upstream merge commits.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string] $SdkCommit,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string] $ClientCommit
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Distribution.ps1')
$root = Split-Path -Parent $PSScriptRoot

function Assert-SourcePin([string] $Parent, [string] $Name, [string] $Expected) {
    $path = "externals/CheatEngine.$Name"
    $recorded = @(git -C $Parent ls-tree HEAD -- $path)
    if ($LASTEXITCODE -ne 0 -or $recorded.Count -ne 1 -or
        $recorded[0] -ne "160000 commit $Expected`t$path") {
        throw "$Parent must record $path at the reviewed commit $Expected."
    }

    $checkout = Join-Path $Parent $path
    if (!(Test-Path -LiteralPath (Join-Path $checkout '.git')) -or
        (Get-GitCommit $checkout) -ne $Expected) {
        throw "Initialize $checkout at $Expected with git submodule update --init --recursive."
    }
    $status = @(git -C $checkout status --porcelain --untracked-files=all --ignore-submodules=none)
    if ($LASTEXITCODE -ne 0 -or $status.Count -ne 0) {
        throw "The dependency checkout at $checkout must be clean."
    }
}

Assert-SourcePin $root 'SDK' $SdkCommit
Assert-SourcePin $root 'Client' $ClientCommit
Assert-SourcePin (Join-Path $root 'externals/CheatEngine.Client') 'SDK' $SdkCommit
[pscustomobject]@{
    Mcp = Get-GitCommit $root
    Client = $ClientCommit
    Sdk = $SdkCommit
}
