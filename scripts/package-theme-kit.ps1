#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$stage = Join-Path $repo ('artifacts/release/' + [guid]::NewGuid().ToString('N'))
$out = Join-Path $stage 'theme-kit'
$dist = Join-Path $repo 'dist'
[void][IO.Directory]::CreateDirectory($dist)
foreach ($dir in @($dist, (Join-Path $repo 'artifacts'))) {
    if ((Get-Item -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Linked output directory: $dir"
    }
}

# Keep the author's working copy and any local additions out of the release.
node (Join-Path $PSScriptRoot 'build-theme-kit.cjs') $out
if ($LASTEXITCODE) { throw 'Theme kit build failed.' }
foreach ($item in @('README.md', 'starter', 'RF4-Free-Preview.html', 'LICENSE')) {
    if (!(Test-Path -LiteralPath (Join-Path $out $item))) { throw "Missing $item" }
}
$version = ([xml](Get-Content -Raw (Join-Path $repo 'Directory.Build.props'))).Project.PropertyGroup.Version
$name = "RF4-Hub-Theme-Kit-v$version.zip"
$newZip = Join-Path $stage $name
$zip = Join-Path $dist $name
[IO.Compression.ZipFile]::CreateFromDirectory($out, $newZip, [IO.Compression.CompressionLevel]::Optimal, $false)
[IO.File]::Copy($newZip, $zip, $true)
$sha = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$zip.sha256","$sha  $name" + [Environment]::NewLine)
Write-Host "ZIP:   $zip"
Write-Host "SHA:   $sha"
