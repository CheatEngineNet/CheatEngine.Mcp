#requires -Version 7.0
<#
.SYNOPSIS
Inspects an installed Cheat Engine and optionally runs the isolated MCP smoke test.
.DESCRIPTION
Omit DistributionDirectory to compare the install with the checked-in reference without starting anything.
For a changed install, review the reported files and pass the displayed ReviewedCandidateSha256 on the next run.
UpdateBaseline saves the reviewed candidate after the smoke test passes. The install is only read.
#>
[CmdletBinding(DefaultParameterSetName = 'Inspect')]
param(
    [string] $CheatEngineDirectory = (Join-Path $env:ProgramFiles 'Cheat Engine'),
    [Parameter(Mandatory, ParameterSetName = 'Smoke')][string] $DistributionDirectory,
    [Parameter(ParameterSetName = 'Smoke')][ValidatePattern('^[0-9A-Fa-f]{64}$')][string] $ReviewedCandidateSha256,
    [Parameter(ParameterSetName = 'Smoke')][switch] $UpdateBaseline
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$baselinePath = Join-Path $PSScriptRoot 'CheatEngineSmokeHost.json'
$baselineHash = (Get-FileHash -LiteralPath $baselinePath).Hash
$baseline = Get-Content -LiteralPath $baselinePath -Raw | ConvertFrom-Json -AsHashtable
$installation = (Resolve-Path -LiteralPath $CheatEngineDirectory).ProviderPath
$executable = Join-Path $installation 'cheatengine-x86_64.exe'
$hostVersion = [version]([Diagnostics.FileVersionInfo]::GetVersionInfo($executable).FileVersion)
$image = [Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead($executable))
try {
    if ($image.PEHeaders.CoffHeader.Machine -ne 'Amd64' -or $hostVersion -lt [version]'7.7' -or $hostVersion.Revision -lt 0) {
        throw 'The smoke test requires an AMD64 Cheat Engine executable with a file version of 7.7 or later.'
    }
}
finally { $image.Dispose() }

$candidate = [ordered]@{
    hostFileVersion = $hostVersion.ToString()
    hostSha256 = (Get-FileHash -LiteralPath $executable).Hash
    autorunSha256 = [ordered]@{}
}
foreach ($file in 'celib.lua', 'monoscript.lua', 'SpeedhackV3.lua') {
    $candidate.autorunSha256[$file] = (Get-FileHash -LiteralPath (Join-Path $installation "autorun/$file")).Hash
}

$rows = @(
    [pscustomobject]@{ Input = 'Host file version'; Reviewed = $baseline.hostFileVersion; Installed = $candidate.hostFileVersion }
    [pscustomobject]@{ Input = 'Host SHA-256'; Reviewed = $baseline.hostSha256; Installed = $candidate.hostSha256 }
    foreach ($file in $candidate.autorunSha256.Keys) {
        [pscustomobject]@{ Input = $file; Reviewed = $baseline.autorunSha256[$file]; Installed = $candidate.autorunSha256[$file] }
    }
)
$changes = @($rows | Where-Object { $_.Reviewed -cne $_.Installed })
$candidateJson = ($candidate | ConvertTo-Json -Depth 3) + "`n"
$candidateBytes = [Text.Encoding]::UTF8.GetBytes($candidateJson)
$candidateHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($candidateBytes))
if ($changes.Count -gt 0) {
    $changes | Format-List | Out-Host
    Write-Host "ReviewedCandidateSha256 $candidateHash"
} else {
    Write-Host "Cheat Engine $hostVersion matches the reviewed smoke-test reference."
}

if ($PSCmdlet.ParameterSetName -eq 'Inspect') { return }
if ($changes.Count -gt 0 -and $candidateHash -ine $ReviewedCandidateSha256) {
    throw 'Review the changed inputs, then supply their displayed ReviewedCandidateSha256 to run the smoke test.'
}

$distribution = (Resolve-Path -LiteralPath $DistributionDirectory).ProviderPath
$testAssembly = Join-Path $repository 'artifacts/bin/CheatEngine.Mcp.Tests/release/CheatEngine.Mcp.Tests.dll'
if (!(Test-Path -LiteralPath $testAssembly -PathType Leaf)) {
    throw 'Build the MCP test project in Release before starting smoke qualification.'
}

$prefix = 'CHEATENGINE_MCP_LIVE_QUALIFICATION'
$savedEnvironment = @{}
Get-ChildItem Env: | Where-Object Name -Like "$prefix*" | ForEach-Object {
    $savedEnvironment[$_.Name] = $_.Value
    [Environment]::SetEnvironmentVariable($_.Name, $null, 'Process')
}
$variables = @{
    $prefix = 'I_AUTHORIZE_CE77_LIVE_PROBES_ON_A_DISPOSABLE_TARGET'
    "${prefix}_CE_DIRECTORY" = $installation
    "${prefix}_DISTRIBUTION_DIRECTORY" = $distribution
    "${prefix}_SCENARIO" = 'smoke'
    "${prefix}_TARGET_ARCHITECTURE" = 'x64'
}
$temporary = $null
Push-Location $repository
try {
    if ($changes.Count -gt 0) {
        $temporaryDirectory = Join-Path $repository 'artifacts'
        $temporary = Join-Path $temporaryDirectory "ce-smoke-host-$([guid]::NewGuid().ToString('N')).json"
        [IO.File]::WriteAllBytes($temporary, $candidateBytes)
        $variables["${prefix}_REVIEWED_HOST"] = $temporary
        $variables["${prefix}_REVIEWED_HOST_SHA256"] = $candidateHash
    }
    foreach ($entry in $variables.GetEnumerator()) {
        [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value, 'Process')
    }
    Write-Host "Starting isolated MCP smoke qualification for the installed Cheat Engine $hostVersion."
    dotnet $testAssembly --filter-trait Category=LiveQualification --filter-class '*McpLiveQualificationTests' --fail-skips on
    if ($LASTEXITCODE -ne 0) { throw "MCP smoke qualification failed (exit $LASTEXITCODE)." }

    if ($UpdateBaseline -and $temporary) {
        if ((Get-FileHash -LiteralPath $baselinePath).Hash -cne $baselineHash) {
            throw 'The smoke reference changed during qualification. Inspect it before applying this candidate.'
        }
        [IO.File]::Move($temporary, $baselinePath, $true)
        Write-Host "Updated $baselinePath"
    }
}
finally {
    foreach ($key in $variables.Keys) { [Environment]::SetEnvironmentVariable($key, $null, 'Process') }
    foreach ($entry in $savedEnvironment.GetEnumerator()) {
        [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value, 'Process')
    }
    if ($temporary -and [IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
    Pop-Location
}
