#Requires -Version 7.2
[CmdletBinding()]
param([switch]$Desktop)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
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
        $reports = Join-Path $workspace 'reports/ui'
        New-Item -ItemType Directory -Path $workspace | Out-Null
        $info = [Diagnostics.ProcessStartInfo]::new($app)
        $info.UseShellExecute = $false
        $info.WindowStyle = 'Hidden'
        $info.ArgumentList.Add('--workspace')
        $info.ArgumentList.Add($workspace)
        $info.Environment['RF4HUB_UI_CHECK'] = '1'
        $info.Environment.Remove('WEBVIEW2_USER_DATA_FOLDER') | Out-Null
        $info.Environment.Remove('RF4HUB_BROWSER_EXIT_CHECK') | Out-Null
        $info.Environment.Remove('GITHUB_OUTPUT') | Out-Null
        $timeoutSeconds = 180
        $job = $null
        $status = 'Could not start desktop check'
        try {
            $job = [Diagnostics.Process]::Start($info)
            $status = "Desktop check timed out after $timeoutSeconds seconds"
            if (!$job.WaitForExit($timeoutSeconds * 1000)) {
                $job.Kill($true)
                $job.WaitForExit(5000) | Out-Null
                throw $status
            }
            $status = "Desktop exit code: $($job.ExitCode)"
            if ($job.ExitCode -ne 0) { throw $status }
            $status = 'Expected nonempty success.txt and no failed.txt'
            $success = Join-Path $reports 'success.txt'
            if ((Test-Path -LiteralPath (Join-Path $reports 'failed.txt')) -or
                !(Test-Path -LiteralPath $success -PathType Leaf) -or
                [string]::IsNullOrWhiteSpace((Get-Content -LiteralPath $success -Raw))) {
                throw $status
            }
            Write-Host "Desktop captures: $reports/"
        } catch {
            # failed.txt can contain page text. Export only counts and known source locations.
            $captures = @(Get-ChildItem -LiteralPath $reports -File -Filter '*.png' -ErrorAction SilentlyContinue)
            $lines = Get-Content -LiteralPath (Join-Path $reports 'failed.txt') -TotalCount 100 -ErrorAction SilentlyContinue
            $locations = foreach ($line in $lines) {
                if ($line -cmatch '\b(WindowChecks|HubForm)\.cs:(line |行 )?[0-9]{1,5}$') { $Matches[0] }
            }
            $summary = @($status; "Captures: $($captures.Count)"; $locations) -join "`n"
            if ($env:GITHUB_ACTIONS -eq 'true') {
                # Never pass an upload path through a step output or reuse an existing file.
                $path = Join-Path $env:RUNNER_TEMP 'desktop-check.txt'
                New-Item -ItemType File -Path $path -Value $summary | Out-Null
                'diagnostics=true' >> $env:GITHUB_OUTPUT
            } else {
                Set-Content -LiteralPath (Join-Path $workspace 'desktop-check.txt') -Value $summary
            }
            throw "Desktop checks failed. $status. See $reports."
        } finally {
            if ($job) { $job.Dispose() }
        }
    }
} finally {
    Pop-Location
}
