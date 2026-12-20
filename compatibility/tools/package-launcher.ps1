param(
    [string]$OutDir = 'dist\RF4Hub-Compatibility-Latest',
    [switch]$Zip
)

# Build the canonical RF4 Hub compatibility package. Server binaries are supplied by
# rf4ss and are never copied into or fetched by this repository.
#
# Keep this file pure ASCII. Windows PowerShell 5.1 decodes a BOM-less UTF-8
# script as ANSI, so any non-ASCII literal (comments included) would be decoded
# differently on every machine codepage. The quick-start body therefore lives in
# tools/quickstart.txt (read as explicit UTF-8 below), and the Chinese output
# filename is assembled from code points.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = if ([IO.Path]::IsPathRooted($OutDir)) { $OutDir } else { Join-Path $root $OutDir }
# Build once. Only copy known files. Never alter local credentials or clean a caller's directory.
& (Join-Path $root 'build.ps1')
$joinExe = & (Join-Path $PSScriptRoot 'join-filename.ps1')
$files = @('launcher.exe', $joinExe, 'join-config-key.exe')
foreach ($name in $files) {
    $src = Join-Path $root "bin\$name"
    if (-not (Test-Path -LiteralPath $src -PathType Leaf)) {
        throw "Missing output after Go build: $src. Check build logs and security software quarantine history."
    }
}
if ((Test-Path -LiteralPath $out) -and (Get-ChildItem -LiteralPath $out -Force)) {
    throw "Choose an empty output directory: $out"
}
[void][IO.Directory]::CreateDirectory((Join-Path $out 'bin'))
foreach ($name in $files) {
    Copy-Item -LiteralPath (Join-Path $root "bin\$name") -Destination (Join-Path $out 'bin')
}

Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $out -Force
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $out -Force
$docs = Join-Path $out 'docs'
New-Item -ItemType Directory -Force -Path $docs | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'docs\README.md') -Destination $docs -Force
Copy-Item -LiteralPath (Join-Path $root 'docs\join-exe.md') -Destination $docs -Force
Copy-Item -LiteralPath (Join-Path $root 'docs\release.md') -Destination $docs -Force
Copy-Item -LiteralPath (Join-Path $root 'docs\packaging.md') -Destination $docs -Force

Copy-Item -LiteralPath (Join-Path $root 'docs/architecture.md') -Destination $docs
Copy-Item -LiteralPath (Join-Path $root 'docs/upgrade.md') -Destination $docs
$commit = (& git -C $root rev-parse HEAD).Trim()
$buildTs = (Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssZ')
$manifest = [ordered]@{
    schema      = 2
    session_protocol = 1
    session_sha256 = (Get-FileHash -LiteralPath (Join-Path $out "bin\$joinExe") -Algorithm SHA256).Hash.ToLowerInvariant()
    process_injection = $false
    channel     = $(if ($env:RF4_BUILD_ID) { ($env:RF4_BUILD_ID.Split('+')[1]).Split('.')[0] } else { 'local' })
    version     = $(if ($env:RF4_BUILD_ID) { $env:RF4_BUILD_ID } else { 'local.' + $commit.Substring(0,12) })
    build_ts    = $buildTs
    git_commit  = $commit
    entrypoints = @(
        'bin/launcher.exe',
        "bin/$joinExe",
        'bin/join-config-key.exe'
    )
}
[IO.File]::WriteAllText(
    (Join-Path $out 'rf4hub-compatibility.json'),
    ($manifest | ConvertTo-Json -Depth 4),
    (New-Object System.Text.UTF8Encoding($false))
)

# The quick-start body has exactly one source: tools/quickstart.txt.
# Only the two placeholders are substituted here; do not inline the body.
$templatePath = Join-Path $root 'tools\quickstart.txt'
if (-not (Test-Path -LiteralPath $templatePath -PathType Leaf)) {
    throw "missing quickstart template: $templatePath"
}
$readme = [IO.File]::ReadAllText($templatePath, [Text.Encoding]::UTF8)
$readme = $readme.Replace('{{VERSION}}', 'latest').Replace('{{COMMIT}}', $commit)
$quickStartName = (-join [char[]](0x5FEB, 0x901F, 0x5F00, 0x59CB)) + '.txt'
# Write with BOM: old Notepad reads BOM-less UTF-8 Chinese as mojibake.
[IO.File]::WriteAllText((Join-Path $out $quickStartName), $readme, (New-Object System.Text.UTF8Encoding($true)))

$zipPath = "$out.zip"
if ($Zip) {
    Compress-Archive -Force -Path (Join-Path $out '*') -DestinationPath $zipPath -CompressionLevel Optimal
    Write-Host "package -> $zipPath"
} else {
    Write-Host "package -> $out"
}
