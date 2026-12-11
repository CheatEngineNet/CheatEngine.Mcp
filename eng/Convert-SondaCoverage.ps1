[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $ResultsDirectory
)

$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath (Join-Path $PSScriptRoot '..')).FullName
$rootPrefix = $root.Replace('\', '/').TrimEnd('/') + '/'
$reports = @(Get-ChildItem -LiteralPath $ResultsDirectory -Filter '*.cobertura.xml' -File)
if ($reports.Count -eq 0) {
    throw "No Cobertura coverage reports in $ResultsDirectory."
}

$mapped = 0
foreach ($report in $reports) {
    $document = [System.Xml.XmlDocument]::new()
    $document.Load($report.FullName)
    foreach ($class in $document.SelectNodes('/coverage/packages/package/classes/class')) {
        $filename = $class.GetAttribute('filename').Replace('\', '/')
        if ($filename.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            $filename = $filename.Substring($rootPrefix.Length)
        }

        # Scope line coverage to product code and generators.
        if ($filename -notmatch '^(libs|src|srcs|source-generators|analyzers|native)/') {
            [void] $class.ParentNode.RemoveChild($class)
            continue
        }

        $class.SetAttribute('filename', $filename)
        $mapped += 1
    }
    $document.Save($report.FullName)
}

if ($mapped -eq 0) {
    throw 'Cobertura did not report coverage for any product source.'
}
