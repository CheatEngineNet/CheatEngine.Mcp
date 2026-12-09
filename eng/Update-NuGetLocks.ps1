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

function Update-SourceNotices {
    $path = Join-Path (Get-Location) 'THIRD-PARTY-NOTICES.md'
    $original = [IO.File]::ReadAllText($path)
    $updated = $original
    foreach ($component in @('CheatEngine.Client', 'CheatEngine.SDK')) {
        $directory = Join-Path 'externals' $component
        $revision = git -C $directory rev-parse --verify HEAD
        if ($LASTEXITCODE -ne 0 -or $revision -cnotmatch '^[0-9a-f]{40}$') {
            throw "Could not read the checked-out revision for '$component'."
        }

        $name = [regex]::Escape($component)
        $patterns = @(
            "(?m)(^\| $name \| )[0-9a-f]{40}(?= \| MIT \|)",
            "(<https://github\.com/CheatEngineNet/$name/blob/)[0-9a-f]{40}(?=/LICENSE>)"
        )
        foreach ($pattern in $patterns) {
            if ([regex]::Matches($updated, $pattern).Count -ne 1) {
                throw "Expected one source revision row and one license link for '$component' in THIRD-PARTY-NOTICES.md."
            }

            $updated = [regex]::Replace($updated, $pattern, '${1}' + $revision)
        }
    }

    if ($updated -cne $original) {
        [IO.File]::WriteAllText($path, $updated)
    }
}

Invoke-LockRestore 'CheatEngine.Mcp.slnx'
Invoke-LockRestore 'srcs/CheatEngine.Mcp.Gateway' -Properties @('-p:PublishProfile=Standalone')

Invoke-LockRestore 'CheatEngine.Mcp.slnx' -Locked
Invoke-LockRestore 'srcs/CheatEngine.Mcp.Gateway' -Locked -Properties @('-p:PublishProfile=Standalone')
Update-SourceNotices
