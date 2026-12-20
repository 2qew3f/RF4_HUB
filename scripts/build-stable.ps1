#Requires -Version 7.2
# Build verified release artifacts only. No tags, uploads or changes to installed copies.
[CmdletBinding()]
param([switch]$SkipChecks)
$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    & ./scripts/build.ps1 -SkipChecks:$SkipChecks -SelfTest -Channel stable
    $v = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
    $revision = (& git rev-parse HEAD).Trim().Substring(0,12)
    $stage = Join-Path (Get-Location) ('artifacts/rehearsal/' + [guid]::NewGuid().ToString('N'))
    $dest = Join-Path (Get-Location) "dist/stable/$v-$revision"
    if (Test-Path -LiteralPath $dest) { throw "Choose a fresh release version or move the previous rehearsal: $dest" }
    $legacy = Join-Path $stage 'legacy/RF4-Hub'
    $bundle = Join-Path $stage 'embedded'
    $payload = Join-Path $stage 'helpers.zip'
    $output = Join-Path $stage 'publish'
    $desktop = "RF4-Hub-Desktop-v$v-win-x64.zip"
    $portable = "RF4-Hub-v$v-win-x64.zip"
    [IO.Directory]::CreateDirectory($bundle) | Out-Null
    [IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path "dist/$portable").Path, (Join-Path $stage 'legacy'))
    foreach ($part in @('compatibility','docs')) {
        [IO.Directory]::Move((Join-Path $legacy $part), (Join-Path $bundle $part))
    }
    [IO.Compression.ZipFile]::CreateFromDirectory($bundle,$payload)
    dotnet publish app/RF4Hub.csproj -c Release -p:RestoreLockedMode=true -p:DebugType=None -p:DebugSymbols=false "-p:HubComponents=$payload" "-p:InformationalVersion=$v+stable.$revision" -p:IncludeSourceRevisionInInformationalVersion=false -o $output
    if ($LASTEXITCODE) { throw 'Legacy update build failed' }
    Copy-Item -LiteralPath "$output/RF4Hub.exe" -Destination $legacy -Force
    foreach ($f in Get-ChildItem $legacy -Force -File -Recurse) {
        $item = [IO.Path]::GetRelativePath($legacy,$f.FullName).Replace('\','/')
        if ($item -cnotmatch '\A(?:LICENSE|RF4Hub\.exe|README\.md|web/[a-z0-9/_-]+\.(?:svg|webp|js|html|css)|catalog/[a-z0-9/_.-]+\.json|catalog/themes/[a-z0-9-]+\.rf4theme|notices/[\w.-]+\.(?:txt|md))\z') {
            throw "Not accepted by v0.4.4: $item"
        }
    }
    [IO.Compression.ZipFile]::CreateFromDirectory($legacy,"$stage/$portable",[IO.Compression.CompressionLevel]::Fastest,$true)
    if ((Get-Item "$stage/$portable").Length -gt 256MB) { throw 'Old updater size limit exceeded' }
    foreach ($pass in 1,2) {
        $probe = Join-Path $stage "probe-$pass"
        $job = Start-Process "$legacy/RF4Hub.exe" -ArgumentList @('--check-startup','--workspace',('"'+$probe+'"')) -WindowStyle Hidden -PassThru
        if (!$job.WaitForExit(45000) -or $job.ExitCode -or !(Test-Path "$probe/reports/startup.json")) { throw "Bridge probe $pass failed" }
        $embedded = Join-Path $legacy ('.rf4-components/' + (Get-FileHash $payload).Hash.ToLowerInvariant())
        foreach ($f in Get-ChildItem $bundle -Recurse -File) {
            $installed = Join-Path $embedded ([IO.Path]::GetRelativePath($bundle,$f.FullName))
            if ((Get-FileHash $installed).Hash -ne (Get-FileHash $f.FullName).Hash) { throw 'Helper verification failed' }
        }
    }
    [IO.Directory]::CreateDirectory($dest) | Out-Null
    Copy-Item "dist/$portable" "$dest/$desktop"
    Copy-Item "$stage/$portable" "$dest/$portable"
    foreach ($name in $desktop,$portable) {
        $hash = (Get-FileHash "$dest/$name").Hash.ToLowerInvariant()
        [IO.File]::WriteAllText("$dest/$name.sha256","$hash  $name" + [Environment]::NewLine)
    }
    Write-Host "Verified stable pair: $dest"
} finally { Pop-Location }
