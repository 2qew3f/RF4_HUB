$ErrorActionPreference = 'Stop'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('catalog-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($dir)
$inputFile = Join-Path $dir 'input.json'
$servers = Get-Content "$PSScriptRoot/../catalog/servers/stable.json" -Raw | ConvertFrom-Json
@{ schema=1; revision=3; servers=@($servers)[0..0]; enhanced=@() } |
    ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $inputFile -Encoding utf8NoBOM
$signed = Join-Path $dir 'signed.json'
$result = & "$PSScriptRoot/../scripts/sign-catalog.ps1" -InputFile $inputFile -OutputFile $signed -Ephemeral
$verify = "$PSScriptRoot/../scripts/verify-catalog.ps1"
$checked = & $verify $signed $result.PublicKey 3
if ($checked.servers[0].sha256 -ne @($servers)[0].sha256) { throw 'Unexpected server' }
function Assert-CatalogRejected([scriptblock]$Check) {
    try { & $Check } catch { return }
    throw 'Expected catalog rejection'
}
Assert-CatalogRejected { & $verify $signed $result.PublicKey 4 }
$other = & "$PSScriptRoot/../scripts/sign-catalog.ps1" $inputFile (Join-Path $dir 'other.json') -Ephemeral
Assert-CatalogRejected { & $verify $signed $other.PublicKey 3 }
$changed = Get-Content -LiteralPath $signed -Raw | ConvertFrom-Json
$changed.payload = 'AAAA'
$changed | ConvertTo-Json | Set-Content -LiteralPath $signed
Assert-CatalogRejected { & $verify $signed $result.PublicKey 3 }
'Optional catalog signing tests passed'
