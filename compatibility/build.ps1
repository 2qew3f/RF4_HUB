param(
    [switch]$NoJoin
)

# Build the RF4 Hub compatibility service and one-click join tool. rf4ss server binaries are
# supplied by the server release package and are not compiled from this repo.
$ErrorActionPreference = "Stop"

# Always build relative to the compatibility module, even when invoked by the
# Hub packaging script from another working directory.
Push-Location -LiteralPath $PSScriptRoot
try {

$version = if ($env:RF4_BUILD_ID) { $env:RF4_BUILD_ID } else { "local" }
$buildTs = (Get-Date).ToUniversalTime().ToString("yyyyMMddHHmmss")
$sourceDir = $PSScriptRoot -replace '\\', '/'
$commit = 'unknown'
try {
    $commitSha = (& git rev-parse --short HEAD 2>$null | Select-Object -First 1)
    if ($LASTEXITCODE -eq 0 -and $commitSha) { $commit = ([string]$commitSha).Trim() }
} catch { }

$ldflags = "-X 'github.com/OpenFisherCommunity/RF4_HUB/compatibility/internal/buildinfo.Version=$version'" +
           " -X 'github.com/OpenFisherCommunity/RF4_HUB/compatibility/internal/buildinfo.BuildTs=$buildTs'" +
           " -X 'github.com/OpenFisherCommunity/RF4_HUB/compatibility/internal/buildinfo.GitCommit=$commit'" +
           " -X 'github.com/OpenFisherCommunity/RF4_HUB/compatibility/internal/buildinfo.SourceDir=$sourceDir'"
New-Item -ItemType Directory -Force -Path "bin" | Out-Null

go build -trimpath -ldflags "$ldflags -H=windowsgui" -o "bin/launcher.exe" "./cmd/launcher"
if ($LASTEXITCODE -ne 0) { throw "build launcher failed" }
Write-Host "build bin/launcher.exe ok"

if (-not $NoJoin) {
    $joinExe = & (Join-Path $PSScriptRoot 'tools/join-filename.ps1')
    go build -trimpath -ldflags "$ldflags -H=windowsgui" -o "bin/$joinExe" "./cmd/join"
    if ($LASTEXITCODE -ne 0) { throw "build join failed" }
    Write-Host "build bin/$joinExe ok"
    go build -trimpath -ldflags $ldflags -o "bin/join-config-key.exe" "./tools/join-config-key"
    if ($LASTEXITCODE -ne 0) { throw "build join-config-key failed" }
    Write-Host "build bin/join-config-key.exe ok"
}

Write-Host "done -> bin/"
} finally {
    Pop-Location
}
