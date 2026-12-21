#Requires -Version 7.2
# Opt-in test. Only terminate a WebView2 process owned by this fresh workspace.
param([switch]$Renderer)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$app = Join-Path $repo 'artifacts/dotnet/bin/RF4Hub/debug_win-x64/RF4Hub.exe'
$workspace = Join-Path $repo ('artifacts/qa/exit-' + [guid]::NewGuid().ToString('N'))
$reports = Join-Path $workspace 'reports/ui'
$ready = Join-Path $reports 'ready.json'
$info = [Diagnostics.ProcessStartInfo]::new($app)
$info.UseShellExecute = $false
$info.WindowStyle = 'Hidden'
$info.Environment['RF4HUB_UI_CHECK'] = '1'
$info.Environment['RF4HUB_BROWSER_EXIT_CHECK'] = if ($Renderer) { 'renderer' } else { 'browser' }
$info.Environment.Remove('WEBVIEW2_USER_DATA_FOLDER') | Out-Null
$info.ArgumentList.Add('--workspace')
$info.ArgumentList.Add($workspace)
Write-Host "Isolated browser check: $reports"
$hub = [Diagnostics.Process]::Start($info)
try {
    for ($i = 0; $i -lt 300 -and !$hub.HasExited -and !(Test-Path -LiteralPath $ready); $i++) {
        Start-Sleep -Milliseconds 100
    }
    $request = Get-Content -LiteralPath $ready -Raw | ConvertFrom-Json
    $browser = Get-Process -Id $request.browser
    $record = Get-CimInstance Win32_Process -Filter "ProcessId=$($browser.Id)"
    if ($hub.HasExited -or $browser.ProcessName -ne 'msedgewebview2' -or
        $browser.StartTime -lt $hub.StartTime -or $record.ParentProcessId -ne $hub.Id -or
        !$record.CommandLine.Contains($request.profile, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Cannot confirm private WebView2 process ownership'
    }
    $target = $browser
    if ($Renderer) {
        $target = Get-Process -Id $request.target
        $child = Get-CimInstance Win32_Process -Filter "ProcessId=$($target.Id)"
        if ($browser.HasExited -or $child.ParentProcessId -ne $browser.Id -or
            $target.ProcessName -ne 'msedgewebview2' -or $child.CommandLine -notmatch '--type=renderer\b') {
            throw 'Cannot confirm private renderer ownership'
        }
    }
    Write-Host "Terminating test WebView2 process $($target.Id) owned by Hub $($hub.Id)"
    $target.Kill()
    if (!$hub.WaitForExit(40000) -or $hub.ExitCode) {
        Get-Content (Join-Path $reports 'failed.txt') -ErrorAction SilentlyContinue
        throw "Browser recovery failed. See $reports"
    }
    Get-Content -LiteralPath (Join-Path $reports 'browser-exit.txt')
} finally {
    $hub.Dispose()
}
