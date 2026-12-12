# Publishing and release verification must agree on every file and its original checkout path.
$distributionSources = [ordered]@{
    'README.md' = 'src/CheatEngine.Mcp.Plugin/Distribution/README.md'
    'LICENSE' = 'LICENSE'
    'THIRD-PARTY-NOTICES.md' = 'THIRD-PARTY-NOTICES.md'
}
$distributionFiles = @('CheatEngine.Mcp.dll', 'CheatEngine.Mcp.Gateway.exe') + @($distributionSources.Keys)

function Get-GitCommit([string] $Directory) {
    $commit = @(git -C $Directory rev-parse HEAD)
    if ($LASTEXITCODE -ne 0 -or $commit.Count -ne 1 -or $commit[0] -notmatch '^[0-9a-f]{40}$') {
        throw "Could not determine the Git commit for $Directory."
    }
    return $commit[0]
}

function Get-Sha256([string] $Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant()
}

function New-ReleaseFileSnapshot([string] $Path) {
    $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)).ToLowerInvariant()
        $stream.Position = 0
        return [pscustomobject]@{ Path = $Path; Name = [IO.Path]::GetFileName($Path); Length = $stream.Length; Hash = $hash; Stream = $stream }
    }
    catch { $stream.Dispose(); throw }
}

function Assert-ReleaseFileSnapshot($Snapshot) {
    if ($Snapshot.Stream.Length -ne $Snapshot.Length) { throw "Release input changed after it was frozen: $($Snapshot.Name)" }
    $Snapshot.Stream.Position = 0
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Snapshot.Stream)).ToLowerInvariant()
    $Snapshot.Stream.Position = 0
    if ($hash -cne $Snapshot.Hash) { throw "Release input changed after it was frozen: $($Snapshot.Name)" }
}

function Assert-ChecksumSnapshot($ZipSnapshot, $ChecksumsSnapshot) {
    Assert-ReleaseFileSnapshot $ZipSnapshot
    Assert-ReleaseFileSnapshot $ChecksumsSnapshot
    $reader = [IO.StreamReader]::new($ChecksumsSnapshot.Stream, [Text.UTF8Encoding]::new($false), $true, 1024, $true)
    try { $text = $reader.ReadToEnd() }
    finally { $reader.Dispose(); $ChecksumsSnapshot.Stream.Position = 0 }
    if ($text -cne "$($ZipSnapshot.Hash)  $($ZipSnapshot.Name)`n") {
        throw 'SHA256SUMS.txt does not match the frozen ZIP input.'
    }
}

function Assert-UploadedAsset($Asset, $Snapshot) {
    Assert-ReleaseFileSnapshot $Snapshot
    $hash = 'sha256:' + $Snapshot.Hash
    if ($Asset.state -ne 'uploaded' -or $Asset.size -ne $Snapshot.Length -or
        $Asset.digest -ne $hash) { throw "GitHub asset does not match the frozen local file: $($Snapshot.Name)" }
}
