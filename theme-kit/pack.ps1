param(
    [Parameter(Mandatory,Position=0)][string]$Source,
    [Parameter(Mandatory,Position=1)][string]$OutputFile
)
$ErrorActionPreference = 'Stop'
$dir = (Resolve-Path -LiteralPath $Source).Path
$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputFile)
if (!$outputPath.EndsWith('.rf4theme') -or $outputPath.StartsWith($dir + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a new .rf4theme file outside the theme directory.'
}
$manifest = & node (Join-Path $PSScriptRoot 'check-free.cjs') $dir
if ($LASTEXITCODE -ne 0) { throw 'Invalid theme' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$stream = [IO.MemoryStream]::new()
try {
    $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
    try {
        foreach ($key in ($manifest | ConvertFrom-Json)) {
            $filePath = Join-Path $dir $key
            if ($key -in 'base.css','vendor.js' -and !(Test-Path -LiteralPath $filePath)) {
                $filePath = Join-Path $PSScriptRoot "reference/$key"
            }
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $filePath, $key)
        }
    } finally { $zip.Dispose() }
    $file = [IO.File]::Open($outputPath, 'CreateNew', 'Write')
    try { $stream.WriteTo($file) } finally { $file.Dispose() }
} finally { $stream.Dispose() }
Get-Item -LiteralPath $outputPath
