<#
.SYNOPSIS
  Assina arquivos com Authenticode, SHA-256 e carimbo de tempo, e confere o resultado.
.DESCRIPTION
  A configuração vem de variáveis de ambiente; nenhum segredo fica no repositório.
    Microsoft Artifact Signing: ARTIFACT_SIGNING_ENDPOINT, ARTIFACT_SIGNING_ACCOUNT, ARTIFACT_SIGNING_PROFILE e
                                ARTIFACT_SIGNING_DLIB (caminho de Azure.CodeSigning.Dlib.dll)
    Certificado no Windows:     SIGNING_CERT_THUMBPRINT (inclui token físico) e, se quiser, SIGNING_TIMESTAMP_URL
.PARAMETER Consultar
  Só informa se há uma configuração de assinatura.
#>
param([string[]] $Path, [switch] $Consultar)
$ErrorActionPreference = 'Stop'

$artifact = $env:ARTIFACT_SIGNING_ENDPOINT -and $env:ARTIFACT_SIGNING_ACCOUNT -and $env:ARTIFACT_SIGNING_PROFILE
$certificate = [bool] $env:SIGNING_CERT_THUMBPRINT
if ($Consultar) { return [bool] ($artifact -or $certificate) }
if (-not ($artifact -or $certificate)) { throw 'Assinatura não configurada. Consulte docs/distribuicao.md.' }

$signtool = $env:SIGNTOOL_PATH
if (-not $signtool) {
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $signtool = Get-ChildItem $kits -Directory -Filter '10.*' -ErrorAction SilentlyContinue |
        Sort-Object { [version] $_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName 'x64\signtool.exe' } | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $signtool) { throw 'signtool.exe não encontrado. Instale o Windows SDK ou defina SIGNTOOL_PATH.' }

$metadata = $null
try {
    if ($artifact) {
        if (-not $env:ARTIFACT_SIGNING_DLIB -or -not (Test-Path $env:ARTIFACT_SIGNING_DLIB)) {
            throw 'ARTIFACT_SIGNING_DLIB não aponta para um arquivo.'
        }
        $metadata = [IO.Path]::GetTempFileName()
        $json = @{
            Endpoint               = $env:ARTIFACT_SIGNING_ENDPOINT
            CodeSigningAccountName = $env:ARTIFACT_SIGNING_ACCOUNT
            CertificateProfileName = $env:ARTIFACT_SIGNING_PROFILE
        } | ConvertTo-Json
        [IO.File]::WriteAllText($metadata, $json)
        $options = '/tr', 'http://timestamp.acs.microsoft.com', '/dlib', $env:ARTIFACT_SIGNING_DLIB, '/dmdf', $metadata
    }
    else {
        $timestamp = if ($env:SIGNING_TIMESTAMP_URL) { $env:SIGNING_TIMESTAMP_URL } else { 'http://timestamp.digicert.com' }
        $options = '/tr', $timestamp, '/sha1', $env:SIGNING_CERT_THUMBPRINT
    }

    & $signtool sign /fd SHA256 /td SHA256 @options $Path
    if ($LASTEXITCODE -ne 0) { throw "signtool terminou com o código $LASTEXITCODE" }
}
finally {
    if ($metadata) { Remove-Item $metadata }
}

foreach ($file in $Path) {
    $signature = Get-AuthenticodeSignature -LiteralPath $file
    if ($signature.Status -ne 'Valid') { throw "Assinatura inválida em ${file}: $($signature.StatusMessage)" }
    if (-not $signature.TimeStamperCertificate) { throw "Assinatura sem carimbo de tempo em $file" }
    Write-Host "Assinado: $file ($($signature.SignerCertificate.Subject))"
}
