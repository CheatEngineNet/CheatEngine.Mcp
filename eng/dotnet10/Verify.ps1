#requires -Version 7.0
[CmdletBinding()]
param([switch] $RefreshLocks)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Windows x64 is required for Native AOT qualification.' }

# The CLI looks for global.json in the working directory. Keep the release pin and submodules untouched.
Push-Location $PSScriptRoot
try {
    $solution = '../../CheatEngine.Mcp.slnx'
    $gateway = '../../srcs/CheatEngine.Mcp.Gateway'
    $expected = (Get-Content global.json -Raw | ConvertFrom-Json).sdk.version
    if ((dotnet --version) -ne $expected) { throw "Install SDK $expected to run this check." }

    if ($RefreshLocks) {
        dotnet restore $solution --force-evaluate
        if ($LASTEXITCODE) { throw 'SDK 10 lock refresh failed.' }
        dotnet restore $gateway -p:PublishProfile=Standalone --force-evaluate
        if ($LASTEXITCODE) { throw 'SDK 10 Native AOT lock refresh failed.' }
    }
    dotnet restore $gateway -p:PublishProfile=Standalone --locked-mode
    if ($LASTEXITCODE) { throw 'SDK 10 Native AOT restore failed.' }
    dotnet restore $solution --locked-mode
    if ($LASTEXITCODE) { throw 'SDK 10 solution restore failed.' }
    if ($RefreshLocks) { return }

    foreach ($configuration in 'Debug', 'Release') {
        dotnet build $solution -c $configuration --no-restore
        if ($LASTEXITCODE) { throw "SDK 10 $configuration build failed." }
        dotnet test --solution $solution -c $configuration --no-restore --no-build --filter-not-trait Category=LiveQualification --filter-not-trait Category=NativeLua --fail-skips on
        if ($LASTEXITCODE) { throw "SDK 10 $configuration portable tests failed." }
    }
    & ../Publish.ps1 -Sdk10 -Configuration Release -OutputDirectory "$PSScriptRoot/../../artifacts/dist/sdk10"
}
finally { Pop-Location }
