#Requires -Version 7.2
[CmdletBinding()]
param(
    [string]$OutDir = 'dist/RF4Hub-Compatibility-Latest',
    [switch]$SkipTests,
    [switch]$Zip
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$compatibility = Join-Path $repo 'compatibility'
if (-not (Test-Path -LiteralPath (Join-Path $compatibility 'go.mod'))) {
    throw "RF4 Hub compatibility module is missing: $compatibility"
}

Push-Location -LiteralPath $compatibility
try {
    if (-not $SkipTests) {
        go test ./...
        if ($LASTEXITCODE) { throw 'RF4 Hub compatibility tests failed.' }
    }
    $target = if ([IO.Path]::IsPathRooted($OutDir)) { $OutDir } else { Join-Path $repo $OutDir }
    if ($Zip) {
        $stage = Join-Path $repo ('artifacts/compatibility/' + [guid]::NewGuid().ToString('N'))
        & (Join-Path $compatibility 'tools/package-launcher.ps1') -OutDir $stage -Zip
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        [IO.File]::Copy("$stage.zip", "$target.zip", $true)
        $target += '.zip'
    } else {
        & (Join-Path $compatibility 'tools/package-launcher.ps1') -OutDir $target
    }
    Write-Host "RF4 Hub compatibility package -> $target"
} finally {
    Pop-Location
}
