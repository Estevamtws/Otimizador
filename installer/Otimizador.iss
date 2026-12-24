; Compile com scripts\build-installer.ps1, que informa os parâmetros abaixo.
;   Versao    versão semântica, igual à de Directory.Build.props
;   Origem    pasta publicada
;   Completo  definido quando o .NET está incluído
;   Assinar   definido quando há assinatura configurada
;   Teste     instalação isolada, por usuário, usada só pelos testes locais

#ifndef Versao
  #error Use scripts\build-installer.ps1
#endif

#define Fornecedor "Estevamtws"
#define Site "https://github.com/Estevamtws/Otimizador"
#define Exe "Otimizador.exe"

#ifdef Teste
  #define Nome "Otimizador (teste do instalador)"
  #define Id "{{0C1B7E0B-6C0B-4B0E-9E0D-6C6A0D6D7E57}"
#else
  #define Nome "Otimizador"
  #define Id "{{5B0F2B5E-3C52-4C55-9B0A-7E1C5B0A9D41}"
#endif

[Setup]
AppId={#Id}
AppName={#Nome}
AppVersion={#Versao}
AppVerName={#Nome} {#Versao}
AppPublisher={#Fornecedor}
AppPublisherURL={#Site}
AppSupportURL={#Site}/issues
AppUpdatesURL={#Site}/releases
AppCopyright=Copyright © 2026 {#Fornecedor}
VersionInfoVersion={#Versao}
VersionInfoCompany={#Fornecedor}
VersionInfoDescription=Instalador do {#Nome}
VersionInfoProductName={#Nome}
VersionInfoProductVersion={#Versao}
DefaultDirName={autopf}\{#Nome}
DefaultGroupName={#Nome}
DisableProgramGroupPage=yes
DisableDirPage=no
UninstallDisplayName={#Nome}
UninstallDisplayIcon={app}\{#Exe}
SetupIconFile=..\src\Otimizador.Desktop\Assets\otimizador.ico
#ifdef Completo
OutputBaseFilename=Otimizador-Setup-x64-completo
#else
OutputBaseFilename=Otimizador-Setup-x64
#endif
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.19045
#ifdef Teste
PrivilegesRequired=lowest
#else
; Em Program Files, só administradores alteram os arquivos que o aplicativo executa com elevação.
PrivilegesRequired=admin
AppMutex=Local\Otimizador.Desktop
#endif
#ifdef Assinar
SignTool=otimizador $f
SignedUninstaller=yes
#endif

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; Restos da edição com o .NET incluído, ao trocar para a edição comum.
Type: files; Name: "{app}\D3DCompiler_47_cor3.dll"
Type: files; Name: "{app}\PenImc_cor3.dll"
Type: files; Name: "{app}\PresentationNative_cor3.dll"
Type: files; Name: "{app}\vcruntime140_cor3.dll"
Type: files; Name: "{app}\wpfgfx_cor3.dll"

[Files]
Source: "{#Origem}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#Nome}"; Filename: "{app}\{#Exe}"
Name: "{group}\Restaurar configurações"; Filename: "{app}\{#Exe}"; Parameters: "--restaurar"
Name: "{autodesktop}\{#Nome}"; Filename: "{app}\{#Exe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#Exe}"; Description: "{cm:LaunchProgram,{#Nome}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
const
  RuntimeUrl = 'https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe';
  RuntimePage = 'https://dotnet.microsoft.com/download/dotnet/10.0';
  RuntimeFile = 'windowsdesktop-runtime.exe';

var
  RuntimeChoice: TInputOptionWizardPage;
  DownloadPage: TDownloadWizardPage;

function RuntimeInstalled: Boolean;
#ifndef Completo
var
  Found: TFindRec;
#endif
begin
#ifdef Completo
  Result := True;
#else
  Result := False;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), Found) then
  try
    repeat
      // Versões de prévia têm hífen no nome e não atendem ao aplicativo.
      if (Found.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0) and (Pos('-', Found.Name) = 0) then
        Result := True;
    until Result or not FindNext(Found);
  finally
    FindClose(Found);
  end;
#endif
end;

procedure InitializeWizard;
begin
  RuntimeChoice := CreateInputOptionPage(wpSelectTasks, 'Componente necessário',
    'O .NET Desktop Runtime 10 (x64) não foi encontrado.',
    'O Otimizador precisa desse componente gratuito da Microsoft. Como deseja continuar?', True, False);
  RuntimeChoice.Add('Baixar do site da Microsoft e instalar agora');
  RuntimeChoice.Add('Instalar depois, por conta própria: ' + RuntimePage);
  RuntimeChoice.SelectedValueIndex := 0;
  DownloadPage := CreateDownloadPage('Baixando o .NET Desktop Runtime', 'Origem: ' + RuntimeUrl, nil);
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = RuntimeChoice.ID) and RuntimeInstalled;
end;

// Sem assistente, o download só acontece com o parâmetro /BAIXARRUNTIME.
function RuntimeAccepted: Boolean;
var
  Index: Integer;
begin
  Result := (not WizardSilent) and (RuntimeChoice.SelectedValueIndex = 0);
  for Index := 1 to ParamCount do
    if CompareText(ParamStr(Index), '/BAIXARRUNTIME') = 0 then
      Result := True;
end;

function SignedByMicrosoft(const FileName: String): Boolean;
var
  Command: String;
  Code: Integer;
begin
  Command := 'Import-Module ($PSHOME + ''\Modules\Microsoft.PowerShell.Security''); ' +
    '$s = Get-AuthenticodeSignature -LiteralPath ''' + FileName + '''; ' +
    'if ($s.Status -eq ''Valid'' -and $s.SignerCertificate.Subject -match ''O=Microsoft Corporation,'') { exit 0 }; exit 1';
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -Command "' + Command + '"', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

function InstallRuntime(var NeedsRestart: Boolean): String;
var
  FileName: String;
  Code: Integer;
begin
  Result := '';
  FileName := ExpandConstant('{tmp}\') + RuntimeFile;
  try
    if WizardSilent then
      DownloadTemporaryFile(RuntimeUrl, RuntimeFile, '', nil)
    else begin
      DownloadPage.Clear;
      DownloadPage.Add(RuntimeUrl, RuntimeFile, '');
      DownloadPage.Show;
      try
        DownloadPage.Download;
      finally
        DownloadPage.Hide;
      end;
    end;
  except
    Result := 'Não foi possível baixar o .NET Desktop Runtime: ' + GetExceptionMessage + #13#10#13#10 +
      'Instale-o por ' + RuntimePage + ' ou use o instalador completo.';
    Exit;
  end;

  if not SignedByMicrosoft(FileName) then
    Result := 'O arquivo baixado não tem uma assinatura válida da Microsoft e não foi executado.'
  else if not Exec(FileName, '/install /passive /norestart', '', SW_SHOW, ewWaitUntilTerminated, Code) then
    Result := 'Não foi possível abrir o instalador do .NET: ' + SysErrorMessage(Code)
  else if (Code = 3010) or (Code = 1641) then
    NeedsRestart := True
  else if Code <> 0 then
    Result := 'O instalador do .NET terminou com o código ' + IntToStr(Code) + '.';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if RuntimeInstalled then
    Exit;
  if RuntimeAccepted then
    Result := InstallRuntime(NeedsRestart)
  else
    Log('Runtime ausente; a instalação dele ficou para depois.');
end;

#ifndef Teste
function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpSelectDir) and
     (Pos(Lowercase(ExpandConstant('{commonpf64}\')), Lowercase(AddBackslash(WizardDirValue))) <> 1) then
    Result := SuppressibleMsgBox('Fora de Arquivos de Programas, outros programas podem conseguir alterar os arquivos que o ' +
      'Otimizador executa como administrador.' + #13#10#13#10 + 'Usar esta pasta mesmo assim?',
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES;
end;
#endif

function InitializeUninstall: Boolean;
var
  Code: Integer;
begin
  Result := True;
  if UninstallSilent then
    Exit;

  case MsgBox('As otimizações aplicadas continuam no Windows depois da desinstalação.' + #13#10#13#10 +
    'Deseja abrir o Otimizador para desfazê-las antes? A desinstalação será cancelada; ao terminar, desinstale novamente.',
    mbConfirmation, MB_YESNOCANCEL) of
    IDYES:
      begin
        // O Explorer abre o atalho com o usuário da sessão, sem a elevação do desinstalador.
        Exec(ExpandConstant('{win}\explorer.exe'), '"' + ExpandConstant('{group}\Restaurar configurações.lnk') + '"',
          '', SW_SHOW, ewNoWait, Code);
        Result := False;
      end;
    IDCANCEL:
      Result := False;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and not UninstallSilent then
    MsgBox('O histórico, com os valores originais das configurações alteradas, foi mantido em ' +
      '%LOCALAPPDATA%\Otimizador. Apague essa pasta se não precisar mais dele.', mbInformation, MB_OK);
end;
