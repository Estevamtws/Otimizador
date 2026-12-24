<#
.SYNOPSIS
  Instala, atualiza e desinstala, conferindo arquivos, registro e atalhos.
.DESCRIPTION
  Por padrão usa a variante de -Teste do build-installer.ps1, por usuário, com outra identidade e em pasta temporária.
  -Real testa o instalador de verdade, exige administrador e só roda no GitHub Actions ou em VM descartável.
#>
param([Parameter(Mandatory)] [string] $Setup, [switch] $Real, [switch] $AbrirAplicativo)
$ErrorActionPreference = 'Stop'

if ($Real -and -not $env:GITHUB_ACTIONS -and -not $env:OTIMIZADOR_VM_DESCARTAVEL) {
    throw '-Real só roda no GitHub Actions ou com OTIMIZADOR_VM_DESCARTAVEL=1 em uma VM.'
}

$Setup = (Resolve-Path $Setup).Path
$name = if ($Real) { 'Otimizador' } else { 'Otimizador (teste do instalador)' }
$id = if ($Real) { '{5B0F2B5E-3C52-4C55-9B0A-7E1C5B0A9D41}_is1' } else { '{0C1B7E0B-6C0B-4B0E-9E0D-6C6A0D6D7E57}_is1' }
$hive = if ($Real) { 'HKLM:' } else { 'HKCU:' }
$key = "$hive\Software\Microsoft\Windows\CurrentVersion\Uninstall\$id"
$work = Join-Path ([IO.Path]::GetTempPath()) "otimizador-instalador-$PID"
$dir = if ($Real) { "$env:ProgramFiles\Otimizador" } else { "$work\app" }
$menu = [Environment]::GetFolderPath($(if ($Real) { 'CommonPrograms' } else { 'Programs' }))
$shortcuts = "$menu\$name\$name.lnk", "$menu\$name\Restaurar configurações.lnk"
$version = (Get-Item $Setup).VersionInfo.ProductVersion.Trim()

function Assert($condition, $text) {
    if (-not $condition) { throw "FALHOU: $text" }
    Write-Host "ok  $text"
}

function Invoke-Program($file, $arguments) {
    $process = Start-Process $file -ArgumentList $arguments -PassThru
    [void] $process.Handle # sem isto, o Windows PowerShell perde o código de saída
    if (-not $process.WaitForExit(180000)) { $process.Kill(); throw "Tempo esgotado: $file" }
    $process.ExitCode
}

function Get-RunEntries {
    foreach ($path in 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run', 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run') {
        (Get-Item $path -ErrorAction SilentlyContinue).Property
    }
}

Assert (-not (Test-Path -LiteralPath $key) -and -not (Test-Path $dir)) 'nenhuma instalação anterior'
New-Item -ItemType Directory -Force $work | Out-Null
$startup = @(Get-RunEntries) -join '|'
$options = '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$dir`"", "/LOG=`"$work\instalar.log`""

Assert ((Invoke-Program $Setup $options) -eq 0) 'instalação concluída'
$entry = Get-ItemProperty -LiteralPath $key
Assert (Test-Path "$dir\Otimizador.exe") 'executável instalado'
Assert ($entry.DisplayVersion -eq $version -and $entry.Publisher -eq 'Estevamtws') "registro com versão $version e fornecedor"
Assert (@($shortcuts | Where-Object { Test-Path -LiteralPath $_ }).Count -eq 2) 'atalhos no menu Iniciar'
$desktop = [Environment]::GetFolderPath($(if ($Real) { 'CommonDesktopDirectory' } else { 'Desktop' }))
Assert (-not (Test-Path -LiteralPath "$desktop\$name.lnk")) 'sem atalho na área de trabalho quando não pedido'
Assert ((@(Get-RunEntries) -join '|') -eq $startup) 'sem inicialização automática'

if ($AbrirAplicativo) {
    $app = Start-Process "$dir\Otimizador.exe" -PassThru
    $limit = (Get-Date).AddSeconds(40)
    do { Start-Sleep -Milliseconds 500; $app.Refresh() }
    until ($app.HasExited -or $app.MainWindowTitle -eq 'Otimizador' -or (Get-Date) -gt $limit)
    $opened = -not $app.HasExited -and $app.MainWindowTitle -eq 'Otimizador'
    # Uma caixa de erro tem o mesmo título; a janela principal precisa continuar aberta e responder.
    if ($opened) { Start-Sleep 3; $app.Refresh(); $opened = -not $app.HasExited -and $app.Responding }
    if (-not $app.HasExited) { [void] $app.CloseMainWindow(); if (-not $app.WaitForExit(15000)) { $app.Kill() } }
    $log = Get-ChildItem "$env:LOCALAPPDATA\Otimizador\logs" -Filter *.log | Sort-Object LastWriteTime | Select-Object -Last 1
    $fatal = $log | Select-String -Pattern '\[(FTL|Fatal)' -Quiet
    Assert ($opened -and -not $fatal) 'aplicativo instalado abriu sem erro fatal'
}

# Atualização: repõe o executável, remove resto de outra edição e não mexe em arquivo alheio.
[IO.File]::WriteAllText("$dir\Otimizador.exe", 'versão antiga')
[IO.File]::WriteAllText("$dir\wpfgfx_cor3.dll", 'resto')
[IO.File]::WriteAllText("$dir\arquivo-do-usuario.txt", 'meu')
Assert ((Invoke-Program $Setup $options) -eq 0) 'atualização concluída'
Assert ((Get-Item "$dir\Otimizador.exe").Length -gt 100KB) 'executável substituído'
$leftover = Get-Item "$dir\wpfgfx_cor3.dll" -ErrorAction SilentlyContinue
Assert (-not $leftover -or $leftover.Length -gt 100KB) 'resto da outra edição removido ou substituído'

Assert ((Invoke-Program $entry.UninstallString.Trim('"') @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')) -eq 0) 'desinstalação concluída'
# O desinstalador se copia para a pasta temporária e termina em segundo plano.
$limit = (Get-Date).AddSeconds(30)
while ((Test-Path "$dir\unins000.exe") -and (Get-Date) -lt $limit) { Start-Sleep -Milliseconds 300 }
$remaining = @(Get-ChildItem $dir -Force | ForEach-Object Name) -join ', '
Assert ($remaining -eq 'arquivo-do-usuario.txt') "só o arquivo do usuário ficou na pasta (encontrado: $remaining)"
Assert (-not (Test-Path -LiteralPath $key)) 'registro de desinstalação removido'
Assert (-not (Test-Path -LiteralPath "$menu\$name")) 'atalhos removidos'

Remove-Item "$dir\arquivo-do-usuario.txt"
Remove-Item $dir
Remove-Item $work -Recurse
Write-Host 'Instalador aprovado.'
