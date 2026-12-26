; TideIsle (潮汐岛) for Windows — installer (Inno Setup 6).
; Forked from Atoll 2.5.0 (MIT, https://github.com/Fuwni/dynamic-island-windows).
;
;   dotnet publish DynamicIsland.csproj -c Release -r win-x64 --self-contained true -o publish/DynamicIsland
;   iscc /DAppVer=2.5.0 installer\DynamicIsland.iss          -> dist\TideIsle-2.5.0-setup.exe
;
; Per-user install (no admin rights), Start-menu entry, optional desktop icon and autostart,
; a proper entry in Windows "Installed apps", and an uninstaller that also removes the Claude Code
; hooks and autostart, and offers to delete settings, notes and chat logins.

#ifndef AppVer
  #define AppVer "2.5.0"
#endif
; a beta ("2.3.0-beta.1"): /DAppNum=2.3.0 gives Windows the numbers it wants for the file version
#ifndef AppNum
  #define AppNum AppVer
#endif

[Setup]
AppId={{D957B5D4-1840-4EC9-A8B6-A16209AE018C}
AppName=潮汐岛 TideIsle
AppVersion={#AppVer}
AppVerName=潮汐岛 TideIsle {#AppVer}
AppPublisher=TideIsle
AppPublisherURL=https://github.com/professorkun/tideisle
AppSupportURL=https://github.com/professorkun/tideisle/issues
AppUpdatesURL=https://github.com/professorkun/tideisle/releases
VersionInfoVersion={#AppNum}
DefaultDirName={localappdata}\Programs\TideIsle-Atoll
DisableProgramGroupPage=yes
DisableDirPage=auto
DisableWelcomePage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=TideIsle-{#AppVer}-setup
SetupIconFile=..\Assets\icon.ico
UninstallDisplayIcon={app}\TideIsle.exe
UninstallDisplayName=潮汐岛 TideIsle
WizardStyle=modern
WizardImageFile=wizard.bmp
WizardSmallImageFile=wizard-small.bmp
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=no
ShowLanguageDialog=auto
LicenseFile=..\LICENSE

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "uk"; MessagesFile: "compiler:Languages\Ukrainian.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[CustomMessages]
en.AutoStart=Start TideIsle with Windows
ru.AutoStart=Запускать TideIsle вместе с Windows
uk.AutoStart=Запускати TideIsle разом із Windows
es.AutoStart=Iniciar TideIsle con Windows
de.AutoStart=TideIsle mit Windows starten
pt.AutoStart=Iniciar o TideIsle com o Windows
en.DeleteData=Also delete your settings, notes and chat logins?
ru.DeleteData=Удалить также настройки, заметки и вход в чаты?
uk.DeleteData=Видалити також налаштування, нотатки та вхід у чати?
es.DeleteData=¿Eliminar también los ajustes, las notas y las sesiones de chat?
de.DeleteData=Auch Einstellungen, Notizen und Chat-Anmeldungen löschen?
pt.DeleteData=Excluir também configurações, notas e logins dos chats?
en.Extras=Extras:
ru.Extras=Дополнительно:
uk.Extras=Додатково:
es.Extras=Extras:
de.Extras=Extras:
pt.Extras=Extras:

[Tasks]
Name: "autostart"; Description: "{cm:AutoStart}"; GroupDescription: "{cm:Extras}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:Extras}"; Flags: unchecked

[Files]
Source: "..\publish\DynamicIsland\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\潮汐岛 TideIsle"; Filename: "{app}\TideIsle.exe"
Name: "{autodesktop}\潮汐岛 TideIsle"; Filename: "{app}\TideIsle.exe"; Tasks: desktopicon

[Registry]
; same value the app's own "Start with Windows" switch uses, so both stay in sync
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "DynamicIsland"; \
  ValueData: """{app}\TideIsle.exe"""; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "{app}\TideIsle.exe"; Description: "{cm:LaunchProgram,潮汐岛 TideIsle}"; Flags: nowait postinstall skipifsilent
; auto-update (setup.exe /SILENT /RELAUNCH=1): start the new version straight away
Filename: "{app}\TideIsle.exe"; Flags: nowait; Check: ShouldRelaunch

[UninstallRun]
; the app removes its Claude Code hooks and autostart entry itself
Filename: "{app}\TideIsle.exe"; Parameters: "--uninstall"; Flags: runhidden waituntilterminated; RunOnceId: "Cleanup"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
function ShouldRelaunch(): Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;

{ Close a running island gently (it saves cookies and settings), then make sure it is gone. }
procedure CloseIsland();
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM TideIsle.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(1500);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM TideIsle.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseIsland();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  CloseIsland();
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent) then
    if MsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    begin
      DelTree(ExpandConstant('{userappdata}\DynamicIsland'), True, True, True);
      DelTree(ExpandConstant('{localappdata}\DynamicIsland'), True, True, True);
    end;
end;
