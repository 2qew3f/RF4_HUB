#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$InputFile,
    [Parameter(Mandatory)][string]$PublicKey,
    [Parameter(Mandatory)][long]$Revision
)
$ErrorActionPreference = 'Stop'
if ((Get-Item -LiteralPath $InputFile).Length -gt 2MB) { throw 'Catalog too large' }
$envelope = Get-Content -LiteralPath $InputFile -Raw | ConvertFrom-Json
$payload = [Convert]::FromBase64String($envelope.payload)
$spki = [Convert]::FromBase64String($PublicKey)
$key = [Security.Cryptography.ECDsa]::Create()
try {
    $read = 0
    $key.ImportSubjectPublicKeyInfo($spki, [ref]$read)
    if ($read -ne $spki.Length -or $key.ExportParameters($false).Curve.Oid.Value -ne '1.2.840.10045.3.1.7' -or
        !$key.VerifyData($payload, [Convert]::FromBase64String($envelope.signature),
            [Security.Cryptography.HashAlgorithmName]::SHA256,
            [Security.Cryptography.DSASignatureFormat]::IeeeP1363FixedFieldConcatenation)) { throw 'Invalid signature' }
    $catalog = [Text.Encoding]::UTF8.GetString($payload) | ConvertFrom-Json
    if ($Revision -lt 1 -or $catalog.revision -ne $Revision -or $catalog.schema -ne 1) { throw 'Unexpected revision' }
    $catalog
} finally { $key.Dispose() }
