; Chamado por publicar.ps1, que informa Nome, Versao, Autor, Canal, Origem e Destino.
#define Id "{{6E0B6C1D-93C5-4C0E-9A0B-5B1B7D0F6A52}"

[Setup]
AppId={#Id}
AppName={#Nome}
AppVersion={#Versao}
AppVerName={#Nome} {#Versao}
AppPublisher={#Autor}
AppPublisherURL={#Canal}
DefaultDirName={autopf}\{#Nome}
DisableProgramGroupPage=yes
DisableDirPage=auto
; Só para o usuário atual: não pede senha de administrador.
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir={#Destino}
OutputBaseFilename={#Nome}-{#Versao}-instalador
SetupIconFile=..\src\WINscreenShot.App\Assets\app.ico
UninstallDisplayIcon={app}\{#Nome}.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern dynamic
; O mesmo nome que o app usa para abrir uma vez só: pede para fechá-lo antes de instalar ou remover.
AppMutex=Local\{#Nome}.SingleInstance

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked
Name: "autostart"; Description: "Iniciar com o Windows"; Flags: unchecked

[InstallDelete]
; Restos de uma versão anterior que a nova não usa mais.
Type: files; Name: "{app}\*.dll"

[Files]
Source: "{#Origem}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#Nome}"; Filename: "{app}\{#Nome}.exe"
Name: "{autodesktop}\{#Nome}"; Filename: "{app}\{#Nome}.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#Nome}"; ValueData: """{app}\{#Nome}.exe"""; Tasks: autostart

[Run]
Filename: "{app}\{#Nome}.exe"; Description: "{cm:LaunchProgram,{#Nome}}"; Flags: nowait postinstall skipifsilent

[Code]
{ O app também liga essa opção sozinho; ao remover, só apaga se ela apontar para esta instalação. }
procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Command: String;
begin
  if Step = usUninstall then
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#Nome}', Command) then
      if CompareText(Command, '"' + ExpandConstant('{app}\{#Nome}.exe') + '"') = 0 then
        RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#Nome}');
end;
