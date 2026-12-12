#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Simulator,
    [Parameter(Mandatory)] [string] $World,
    [string] $Go = 'go.exe'
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$sim = (Resolve-Path -LiteralPath $Simulator).Path
$fixture = (Resolve-Path -LiteralPath $World).Path
$test = (Resolve-Path -LiteralPath (Join-Path $repo 'tests/hub_handshake_test.go')).Path
$inject = Join-Path $sim 'internal/ofcmgateway/hub_handshake_test.go'
if (-not (Test-Path -LiteralPath (Split-Path $inject)) -or (Test-Path -LiteralPath $inject)) {
    throw 'Use the pinned simulator working copy after applying the community OFCM overlay.'
}
foreach ($rel in @('client/Mods/OFCM','server/ofcm-mods')) {
    if (-not (Test-Path -LiteralPath (Join-Path $fixture $rel) -PathType Container)) {
        throw "Fixture requires: $rel"
    }
}
$art = Join-Path $repo 'artifacts/qa'
[void][IO.Directory]::CreateDirectory($art)
$map = Join-Path $art 'ofcm-test.json'
@{ Replace = @{ $inject = $test } } | ConvertTo-Json | Set-Content -LiteralPath $map -Encoding utf8
$prior = $env:HUB_FIXTURE
try {
    $env:HUB_FIXTURE = $fixture
    & $Go -C $sim test "-overlay=$map" -count=1 -run '^TestHubDeployment$' -v ./internal/ofcmgateway
    if ($LASTEXITCODE) { throw 'OFCM handshake test failed.' }
} finally {
    $env:HUB_FIXTURE = $prior
}
