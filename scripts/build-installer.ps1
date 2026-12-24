<#
.SYNOPSIS
  Publica o aplicativo e gera os instaladores e os checksums em artifacts\installer.
.PARAMETER ExigirAssinatura
  Falha se não houver assinatura configurada. Sem ele, a compilação sai sem assinatura e avisa.
.PARAMETER Teste
  Gera, em artifacts\installer-teste, uma variante isolada e por usuário para scripts\test-installer.ps1.
.PARAMETER SemPublicar
  Reaproveita o que já está em artifacts\publish.
#>
param([switch] $ExigirAssinatura, [switch] $Teste, [switch] $SemPublicar, [string] $Iscc)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$output = Join-Path $root $(if ($Teste) { 'artifacts\installer-teste' } else { 'artifacts\installer' })
$version = ([xml] (Get-Content "$root\Directory.Build.props" -Raw -Encoding UTF8)).SelectSingleNode('//Version').InnerText

$signScript = Join-Path $PSScriptRoot 'sign.ps1'
$signing = & $signScript -Consultar
if ($ExigirAssinatura -and -not $signing) { throw 'Assinatura exigida, mas não configurada.' }

if (-not $Iscc) {
    $Iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Iscc) { throw 'Inno Setup 6 não encontrado. Instale-o ou informe -Iscc.' }

# Restos de uma execução anterior não podem entrar no pacote.
if (Test-Path $output) { Remove-Item $output -Recurse }
New-Item -ItemType Directory $output | Out-Null

foreach ($edition in 'win-x64', 'win-x64-completo') {
    $source = Join-Path $root "artifacts\publish\$edition"
    if (-not $SemPublicar) {
        if (Test-Path $source) { Remove-Item $source -Recurse }
        dotnet publish "$root\src\Otimizador.Desktop" "-p:PublishProfile=$edition" -v quiet -nologo
        if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar $edition" }
    }
    if ($signing) { & $signScript -Path "$source\Otimizador.exe" }

    $arguments = @('/Qp', "/O$output", "/DVersao=$version", "/DOrigem=$source")
    if ($edition -eq 'win-x64-completo') { $arguments += '/DCompleto' }
    if ($Teste) { $arguments += '/DTeste' }
    if ($signing) {
        $arguments += '/DAssinar'
        $arguments += "/Sotimizador=powershell.exe -NoProfile -ExecutionPolicy Bypass -File `$q$signScript`$q -Path `$f"
    }
    & $Iscc @arguments "$root\installer\Otimizador.iss"
    if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar o instalador $edition" }
}

$installers = Get-ChildItem $output -Filter *.exe | Sort-Object Name
$lines = foreach ($file in $installers) {
    "$((Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($file.Name)"
}
[IO.File]::WriteAllText("$output\SHA256SUMS.txt", ($lines -join "`n") + "`n")

foreach ($file in $installers) {
    $status = (Get-AuthenticodeSignature $file.FullName).Status
    if ($signing -and $status -ne 'Valid') { throw "$($file.Name) deveria estar assinado, mas o estado é $status" }
    $label = if ($status -eq 'Valid') { 'assinado' } else { 'NÃO ASSINADO' }
    Write-Host ('{0}  {1:N1} MB  {2}' -f $file.Name, ($file.Length / 1MB), $label)
}
