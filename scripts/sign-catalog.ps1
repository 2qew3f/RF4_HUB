#Requires -Version 7.2
[CmdletBinding(DefaultParameterSetName='File')]
param(
    [Parameter(Mandatory,Position=0)][string]$InputFile,
    [Parameter(Mandatory,Position=1)][string]$OutputFile,
    [Parameter(Mandatory,ParameterSetName='File')][string]$EncryptedPem,
    [Parameter(Mandatory,ParameterSetName='Test')][switch]$Ephemeral
)
$ErrorActionPreference = 'Stop'
$bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $InputFile).Path)
$catalog = [Text.Encoding]::UTF8.GetString($bytes) | ConvertFrom-Json
if ($catalog.schema -ne 1 -or $catalog.revision -lt 1 -or !$catalog.servers.Count -or
    $null -eq $catalog.enhanced -or $bytes.Length -gt 1MB) { throw 'Invalid catalog' }
$key = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
try {
    if (!$Ephemeral) {
        $secret = Read-Host 'Encrypted PKCS#8 password' -AsSecureString
        try {
            $key.ImportFromEncryptedPem((Get-Content -LiteralPath $EncryptedPem -Raw),
                [Net.NetworkCredential]::new('', $secret).Password)
        } finally { $secret.Dispose() }
    }
    if ($key.ExportParameters($false).Curve.Oid.Value -ne '1.2.840.10045.3.1.7') { throw 'Expected P-256' }
    $signature = $key.SignData($bytes, [Security.Cryptography.HashAlgorithmName]::SHA256,
        [Security.Cryptography.DSASignatureFormat]::IeeeP1363FixedFieldConcatenation)
    $json = @{payload=[Convert]::ToBase64String($bytes);signature=[Convert]::ToBase64String($signature)} | ConvertTo-Json
    $stream = [IO.File]::Open([IO.Path]::GetFullPath($OutputFile), 'CreateNew', 'Write', 'None')
    try { $stream.Write([Text.Encoding]::UTF8.GetBytes($json)) } finally { $stream.Dispose() }
    [pscustomobject]@{ PublicKey=[Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo())
        Revision=$catalog.revision; TestOnly=[bool]$Ephemeral }
} finally { $key.Dispose() }
