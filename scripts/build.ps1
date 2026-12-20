#Requires -Version 7.2
[CmdletBinding()]
param([switch]$SkipChecks, [switch]$SelfTest, [string]$OfflineServerZip,
    [ValidateSet('local','stable','preview')][string]$Channel = $(if ($env:GITHUB_ACTIONS) {'preview'} else {'local'}))

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
Push-Location -LiteralPath $repo
try {
    & (Join-Path $PSScriptRoot 'prepare-samples.ps1')
    if (-not $SkipChecks) { & (Join-Path $PSScriptRoot 'check.ps1') }

    $stage = Join-Path $repo ('artifacts/release/' + [guid]::NewGuid().ToString('N'))
    $output = Join-Path $stage 'publish'
    $clean = Join-Path $stage 'RF4-Hub'
    $dist = Join-Path $repo 'dist'
    $local = Join-Path $dist 'RF4-Hub'
    foreach ($dir in @($output, $clean, $dist, $local)) {
        [void][IO.Directory]::CreateDirectory($dir)
        if ((Get-Item -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Linked output directory: $dir"
        }
    }
    $revision = (& git rev-parse HEAD).Trim()
    if ($revision -cnotmatch '^[0-9a-f]{40}$') { throw 'Missing build revision' }
    $version = ([xml](Get-Content -Raw -LiteralPath 'Directory.Build.props')).Project.PropertyGroup.Version
    $identity = "$version+$Channel.$($revision.Substring(0,12))"
    dotnet publish app/RF4Hub.csproj "-p:InformationalVersion=$identity" -p:IncludeSourceRevisionInInformationalVersion=false -c Release -p:RestoreLockedMode=true -p:RequireBundledSamples=true -p:DebugType=None -p:DebugSymbols=false -o $output
    if ($LASTEXITCODE) { throw 'Publish failed.' }

    # The desktop package is the single user-facing entry point. Keep the
    # legacy-compatible login and service tools inside the same archive so a
    # server package can extract them without a second repository download.
    $compatibility = Join-Path $stage 'compatibility'
    $previous = $env:RF4_BUILD_ID
    try {
        $env:RF4_BUILD_ID = $identity
        & (Join-Path $PSScriptRoot 'build-compatibility.ps1') -SkipTests:$SkipChecks -OutDir $compatibility
    } finally { $env:RF4_BUILD_ID = $previous }
    if ($LASTEXITCODE) { throw 'Compatibility package failed.' }

    # Build archives from a new directory, never from a local installation.
    foreach ($item in @('RF4Hub.exe','WebView2Loader.dll','web','catalog','docs')) {
        Copy-Item -LiteralPath (Join-Path $output $item) -Destination $clean -Recurse
    }
    Copy-Item -LiteralPath $compatibility -Destination (Join-Path $clean 'compatibility') -Recurse
    Copy-Item -LiteralPath 'docs/guide.md' -Destination (Join-Path $clean 'README.md')
    Copy-Item -LiteralPath 'LICENSE' -Destination $clean
    $third = Join-Path $clean 'notices'
    [void][IO.Directory]::CreateDirectory($third)
    $pin = ([xml](Get-Content -Raw -LiteralPath 'integrations/OfcmBaseline.props')).Project.PropertyGroup.OfcmCommit
    Copy-Item -LiteralPath "artifacts/ofcm-samples/$pin/OFCM-license.txt" -Destination $third
    Copy-Item -LiteralPath 'docs/third-party.md' -Destination $third

    $assets = Get-Content -LiteralPath 'artifacts/dotnet/obj/RF4Hub/project.assets.json' -Raw | ConvertFrom-Json -AsHashtable
    $deps = @($assets.project.frameworks.Values)[0].downloadDependencies
    $runtime = ($deps | Where-Object name -eq 'Microsoft.NETCore.App.Runtime.win-x64').version.TrimStart('[').Split(',')[0]
    $sdk = ($assets.libraries.Keys | Where-Object { $_ -like 'Microsoft.Web.WebView2/*' } | Select-Object -First 1).Split('/')[1]
    function Notice([string] $path, [string] $file) {
        foreach ($cache in $assets.packageFolders.Keys) {
            $source = Join-Path $cache $path
            if (Test-Path -LiteralPath $source -PathType Leaf) {
                Copy-Item -LiteralPath $source -Destination (Join-Path $third $file)
                return
            }
        }
        throw "Missing third party notice: $path"
    }
    Notice "microsoft.web.webview2/$sdk/LICENSE.txt" 'WebView2-license.txt'
    Notice "microsoft.web.webview2/$sdk/NOTICE.txt" 'WebView2-notice.txt'
    Notice "microsoft.netcore.app.runtime.win-x64/$runtime/LICENSE.TXT" 'dotnet-license.txt'
    Notice "microsoft.netcore.app.runtime.win-x64/$runtime/THIRD-PARTY-NOTICES.TXT" 'dotnet-notices.txt'
    Notice "microsoft.windowsdesktop.app.runtime.win-x64/$runtime/LICENSE" 'desktop-license.txt'

    foreach ($file in Get-ChildItem -LiteralPath $clean -File -Recurse -Force) {
        $item = [IO.Path]::GetRelativePath($clean, $file.FullName).Replace('\','/')
        if ($item -notmatch '^(LICENSE|RF4Hub\.exe|WebView2Loader\.dll|README\.md|web/[a-z0-9/_-]+\.(?:svg|webp|js|html|css)|catalog/[a-z0-9/_.-]+\.json|catalog/themes/[a-z0-9-]+\.rf4theme|docs/(?:unified-entry|migration-from-ofcl)\.md|notices/[\w.-]+\.(?:txt|md)|compatibility/(?:bin/(?:launcher|join|join-config-key)\.exe|docs/(?:README|join-exe|release|packaging|architecture|upgrade)\.md|README\.md|LICENSE|rf4hub-compatibility\.json|快速开始\.txt|发布说明\.md))$') {
            throw "Unexpected package file: $item"
        }
    }
    if ($SelfTest) {
        $test = Join-Path $stage 'test-workspace'
        # Exercise the fallback without writing a profile into the ZIP staging directory.
        $probe = Join-Path $stage 'startup-probe'
        Copy-Item -LiteralPath $clean -Destination $probe -Recurse
        $info = [Diagnostics.ProcessStartInfo]::new((Join-Path $probe 'RF4Hub.exe'))
        $info.UseShellExecute = $false
        $info.WindowStyle = 'Hidden'
        $info.WorkingDirectory = $probe
        foreach ($arg in @('--check-startup','--workspace',$test)) { $info.ArgumentList.Add($arg) }
        foreach ($key in @('TMP','TEMP','DOTNET_BUNDLE_EXTRACT_BASE_DIR')) {
            $info.Environment[$key] = Join-Path $probe 'LICENSE'
        }
        $job = [Diagnostics.Process]::Start($info)
        try {
            if (-not $job.WaitForExit(45000)) { $job.Kill($true); throw 'Release startup check timed out.' }
            if ($job.ExitCode) { throw "Release startup check failed ($($job.ExitCode)). See $test/reports." }
        } finally { $job.Dispose() }
        $report = Get-Content (Join-Path $test 'reports/startup.json') -Raw
        if (($report | ConvertFrom-Json).bundledSamples -ne 4) { throw 'Missing OFCM sample in published app' }
        if (($report | ConvertFrom-Json).bundledThemes -ne 10) { throw 'Missing free theme in published app' }
        Write-Host $report
    }
    $version = ([xml](Get-Content -Raw -LiteralPath 'Directory.Build.props')).Project.PropertyGroup.Version
    $name = "RF4-Hub-v$version-win-x64.zip"
    $newZip = Join-Path $stage $name
    $zip = Join-Path $dist $name
    [IO.Compression.ZipFile]::CreateFromDirectory($clean, $newZip, [IO.Compression.CompressionLevel]::Fastest, $true)
    $archive = [IO.Compression.ZipFile]::OpenRead($newZip)
    try {
        foreach ($entry in @('RF4Hub.exe', 'WebView2Loader.dll', 'compatibility/bin/launcher.exe', 'compatibility/bin/join.exe', 'compatibility/bin/join-config-key.exe')) {
            if (!$archive.GetEntry("RF4-Hub/$entry")) {
                throw "Missing package file: $entry. Check build logs and security software quarantine history."
            }
        }
    } finally { $archive.Dispose() }
    [IO.File]::Copy($newZip, $zip, $true)
    $sha = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText("$zip.sha256","$sha  $name" + [Environment]::NewLine)
    foreach ($item in Get-ChildItem -LiteralPath $clean) {
        Copy-Item -LiteralPath $item.FullName -Destination $local -Recurse -Force
    }
    if ($OfflineServerZip) {
        # Never package the user's installation or an extracted server directory.
        & python (Join-Path $PSScriptRoot 'build-offline.py') (Resolve-Path -LiteralPath $OfflineServerZip).Path $zip $sha
        if ($LASTEXITCODE) { throw 'Offline packaging failed.' }
    }
    Write-Host "Local: $local\RF4Hub.exe"
    Write-Host "ZIP:   $zip"
    Write-Host "SHA:   $sha"
} finally {
    Pop-Location
}
