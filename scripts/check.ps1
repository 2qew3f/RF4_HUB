#Requires -Version 7.2
[CmdletBinding()]
param([switch]$Desktop)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$previousCheck = $env:RF4HUB_UI_CHECK
Push-Location -LiteralPath $repo
try {
    dotnet restore RF4Hub.slnx --locked-mode
    if ($LASTEXITCODE) { throw 'Restore failed. Check global.json and packages.lock.json.' }
    dotnet build RF4Hub.slnx -c Debug --no-restore -warnaserror
    if ($LASTEXITCODE) { throw 'Build failed.' }
    dotnet run --project tests/Hub.Checks.csproj --no-build
    if ($LASTEXITCODE) { throw 'Offline checks failed.' }
    if ($Desktop) {
        $workspace = Join-Path $repo ('artifacts/qa/desktop-' + [guid]::NewGuid().ToString('N'))
        $app = Join-Path $repo 'artifacts/dotnet/bin/RF4Hub/debug_win-x64/RF4Hub.exe'
        $env:RF4HUB_UI_CHECK = '1'
        $job = Start-Process -FilePath $app -ArgumentList @('--workspace', ('"'+$workspace+'"')) -WindowStyle Hidden -PassThru
        if (-not $job.WaitForExit(90000) -or $job.ExitCode) { throw "Desktop checks failed. See $workspace/reports/ui" }
        Write-Host "Desktop captures: $workspace/reports/ui/"
    }
} finally {
    if ($Desktop) { $env:RF4HUB_UI_CHECK = $previousCheck }
    Pop-Location
}
