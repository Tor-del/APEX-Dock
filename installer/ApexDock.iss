#ifndef ProjectDir
  #define ProjectDir SourcePath + ".."
#endif
#ifndef PayloadDir
  #define PayloadDir ProjectDir + "\artifacts\installer-payload"
#endif
#ifndef ProductVersion
  #error ProductVersion must be provided by Build-Installer.ps1
#endif
#ifdef InstallerTest
  #define ProductId "APEX.Dock.InstallerTest." + TestId
  #define ProductName "APEX Dock Installer Test"
  #define StartupKey "Software\ApexDock.InstallerTests\" + TestId + "\Run"
  #define StartupName "ApexDock.Test"
  #define ProductMutex "Local\ApexDock.InstallerTest"
  #define DataDir "{app}\SettingsFixture"
  #define OutputName "ApexDock-Installer-Test-" + TestId
#else
  #define ProductId "APEX.Dock"
  #define ProductName "APEX Dock"
  #define StartupKey "Software\Microsoft\Windows\CurrentVersion\Run"
  #define StartupName "ApexDock"
  #define ProductMutex "Local\ApexDock.Prototype"
  #define DataDir "{localappdata}\ApexDock"
  #define OutputName "ApexDock-Setup-" + ProductVersion + "-x64"
#endif

[Setup]
AppId={#ProductId}
AppName={#ProductName}
AppVersion={#ProductVersion}
AppPublisher=Tor-del
AppPublisherURL=https://github.com/Tor-del/APEX-Dock
AppUpdatesURL=https://github.com/Tor-del/APEX-Dock/releases
DefaultDirName={localappdata}\Programs\APEX Dock
DefaultGroupName={#ProductName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir={#ProjectDir}\artifacts\installer
OutputBaseFilename={#OutputName}
SetupIconFile={#ProjectDir}\src\ApexDock\Assets\apex-dock.ico
UninstallDisplayIcon={app}\ApexDock.exe
WizardStyle=modern dark
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
AppMutex={#ProductMutex}
SetupLogging=yes
UsePreviousTasks=no
ShowLanguageDialog=yes

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "autostart"; Description: "{cm:Autostart}"; Flags: unchecked
Name: "cleaninstall"; Description: "{cm:CleanInstall}"; Flags: unchecked
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; Flags: unchecked

[Files]
Source: "{#PayloadDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#ProductName}"; Filename: "{app}\ApexDock.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\{#ProductName}"; Filename: "{app}\ApexDock.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "{#StartupKey}"; ValueType: string; ValueName: "{#StartupName}"; ValueData: """{app}\ApexDock.exe"""; Tasks: autostart

[Run]
Filename: "{app}\ApexDock.exe"; Description: "{cm:Launch}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[CustomMessages]
ru.Autostart=Запускать APEX Dock при входе в Windows
ru.DesktopIcon=Создать ярлык на рабочем столе
ru.Launch=Запустить APEX Dock
ru.CleanInstall=Чистая установка — удалить настройки, закрепления и таймеры
ru.RemoveSettings=Удалить также настройки, закрепления и таймеры
ru.RemoveTitle=Удаление APEX Dock
ru.RemovePrompt=Настройки можно сохранить для последующей установки.
ru.Continue=Продолжить
ru.Cancel=Отмена
ru.CleanError=Не удалось удалить настройки. Закройте APEX Dock и повторите попытку.
en.Autostart=Start APEX Dock when signing in to Windows
en.DesktopIcon=Create a desktop shortcut
en.Launch=Launch APEX Dock
en.CleanInstall=Clean installation — remove settings, pins and reminders
en.RemoveSettings=Also remove settings, pins and reminders
en.RemoveTitle=Uninstall APEX Dock
en.RemovePrompt=You can keep your settings for a future installation.
en.Continue=Continue
en.Cancel=Cancel
en.CleanError=Unable to delete settings. Close APEX Dock and try again.

[Code]
var RemoveSettings: Boolean;

function InitializeUninstall: Boolean;
var
  Form: TSetupForm;
  Check: TNewCheckBox;
  Info: TNewStaticText;
  NextButton, CancelButton: TNewButton;
begin
  RemoveSettings := ExpandConstant('{param:REMOVESETTINGS|0}') = '1';
  Result := True;
  if UninstallSilent then Exit;
  Form := CreateCustomForm(460, 175, True, True);
  try
    Form.Caption := CustomMessage('RemoveTitle');
    Form.Position := poScreenCenter;
    Info := TNewStaticText.Create(Form); Info.Parent := Form;
    Info.SetBounds(ScaleX(22), ScaleY(20), ScaleX(416), ScaleY(40));
    Info.Caption := CustomMessage('RemovePrompt'); Info.WordWrap := True;
    Check := TNewCheckBox.Create(Form); Check.Parent := Form;
    Check.SetBounds(ScaleX(22), ScaleY(70), ScaleX(416), ScaleY(32));
    Check.Caption := CustomMessage('RemoveSettings'); Check.Checked := False;
    NextButton := TNewButton.Create(Form); NextButton.Parent := Form;
    NextButton.SetBounds(ScaleX(220), ScaleY(125), ScaleX(105), ScaleY(28));
    NextButton.Caption := CustomMessage('Continue'); NextButton.Default := True; NextButton.ModalResult := mrOk;
    CancelButton := TNewButton.Create(Form); CancelButton.Parent := Form;
    CancelButton.SetBounds(ScaleX(335), ScaleY(125), ScaleX(105), ScaleY(28));
    CancelButton.Caption := CustomMessage('Cancel'); CancelButton.Cancel := True; CancelButton.ModalResult := mrCancel;
    Result := Form.ShowModal = mrOk;
    if Result then RemoveSettings := Check.Checked;
  finally
    Form.Free;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var DataPath: String;
begin
  DataPath := ExpandConstant('{#DataDir}');
  if (CurStep = ssInstall) and WizardIsTaskSelected('cleaninstall') then
    if DirExists(DataPath) then
      if not DelTree(DataPath, True, True, True) then RaiseException(CustomMessage('CleanError'));
  if CurStep = ssPostInstall then begin
    ForceDirectories(DataPath);
    if not SaveStringToFile(DataPath + '\language.ini', ExpandConstant('{language}'), False) then
      RaiseException('Unable to save application language.');
  end;
end;
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var Current: String;
begin
  if (CurUninstallStep = usPostUninstall) and RemoveSettings then
    if not DelTree(ExpandConstant('{#DataDir}'), True, True, True) then
      MsgBox(CustomMessage('CleanError'), mbError, MB_OK);
  if CurUninstallStep = usUninstall then
    if RegQueryStringValue(HKCU, '{#StartupKey}', '{#StartupName}', Current) then
      if CompareText(Current, '"' + ExpandConstant('{app}\ApexDock.exe') + '"') = 0 then
        RegDeleteValue(HKCU, '{#StartupKey}', '{#StartupName}');
end;
