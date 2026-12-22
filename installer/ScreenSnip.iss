#ifndef AppVersion
  #define AppVersion "1.1.0"
#endif

[Setup]
AppId={{8F3E9C1A-4B2D-4E7A-9C51-7D6A2E8F1B04}
AppName=Screen Snip
AppVersion={#AppVersion}
AppPublisher=Screen Snip
AppPublisherURL=https://github.com/shdajshdjk/antigravity-screen-snip
DefaultDirName={localappdata}\Programs\Screen Snip
DefaultGroupName=Screen Snip
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=..\assets\logo.ico
UninstallDisplayIcon={app}\ScreenSnip.exe
UninstallDisplayName=Screen Snip
OutputDir=..\dist
OutputBaseFilename=ScreenSnip-Setup-v{#AppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "startup"; Description: "Start Screen Snip automatically when Windows starts"; GroupDescription: "Startup:"; Flags: checkedonce
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\dist\screen-snip\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Screen Snip\Screen Snip"; Filename: "{app}\ScreenSnip.exe"
Name: "{autoprograms}\Screen Snip\Configure AI Integrations"; Filename: "{app}\ScreenSnip.exe"; Parameters: "--configure-integrations"
Name: "{autodesktop}\Screen Snip"; Filename: "{app}\ScreenSnip.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "ScreenSnip"; ValueData: """{app}\ScreenSnip.exe"""; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\ScreenSnip.exe"; Description: "Launch Screen Snip"; Flags: nowait postinstall skipifsilent

[Code]
var
  IntegrationsPage: TInputOptionWizardPage;
  HostIds: array[0..4] of String;

function NodeInstalled(): Boolean;
begin
  Result :=
    (FileSearch('node.exe', GetEnv('PATH')) <> '') or
    FileExists('C:\Program Files\nodejs\node.exe') or
    FileExists('C:\Program Files (x86)\nodejs\node.exe');
end;

procedure StopRunningInstances();
var
  ExePath: String;
  ResultCode: Integer;
begin
  ExePath := ExpandConstant('{app}\ScreenSnip.exe');
  if FileExists(ExePath) then
  begin
    Exec(ExePath, '--quit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Sleep(300);
  end;
  Exec('taskkill.exe', '/F /IM ScreenSnip.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec('taskkill.exe', '/F /IM snip-hotkey.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure InitializeWizard();
var
  UserHome: String;
  UserAppData: String;
  SubCaption: String;
  Detected: array[0..4] of Boolean;
  Names: array[0..4] of String;
  I: Integer;
  Suffix: String;
begin
  UserHome := GetEnv('USERPROFILE');
  UserAppData := ExpandConstant('{userappdata}');

  HostIds[0] := 'antigravity';
  HostIds[1] := 'deepseek';
  HostIds[2] := 'claude';
  HostIds[3] := 'cursor';
  HostIds[4] := 'windsurf';

  Names[0] := 'Antigravity';
  Names[1] := 'DeepSeek Harness';
  Names[2] := 'Claude Desktop';
  Names[3] := 'Cursor';
  Names[4] := 'Windsurf';

  Detected[0] := DirExists(UserHome + '\.gemini');
  Detected[1] := DirExists(UserHome + '\.dsh');
  Detected[2] := DirExists(UserAppData + '\Claude');
  Detected[3] := DirExists(UserHome + '\.cursor');
  Detected[4] := DirExists(UserHome + '\.codeium\windsurf');

  SubCaption := 'Screen Snip works standalone anywhere via Alt + A. Select detected AI apps below to wire up MCP integration (you can change this later from the tray icon).';
  if not NodeInstalled() then
    SubCaption := SubCaption + #13#10 + 'Note: Node.js 18+ was not detected on PATH. Standalone capture works without Node.js, but MCP integrations require Node.js 18+ from nodejs.org.';

  IntegrationsPage := CreateInputOptionPage(
    wpSelectTasks,
    'AI Integrations',
    'Connect Screen Snip to your installed AI desktop apps.',
    SubCaption,
    False,
    False
  );

  for I := 0 to 4 do
  begin
    if Detected[I] then
      Suffix := ' (Detected)'
    else
      Suffix := ' (Not detected)';
    IntegrationsPage.Add(Names[I] + Suffix);
    IntegrationsPage.Values[I] := Detected[I];
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRunningInstances();
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  I: Integer;
  SelectedIds: String;
  ResultCode: Integer;
begin
  if CurStep = ssPostInstall then
  begin
    SelectedIds := '';
    for I := 0 to 4 do
    begin
      if IntegrationsPage.Values[I] then
      begin
        if SelectedIds <> '' then
          SelectedIds := SelectedIds + ',';
        SelectedIds := SelectedIds + HostIds[I];
      end;
    end;

    if SelectedIds <> '' then
    begin
      Exec(
        ExpandConstant('{app}\ScreenSnip.exe'),
        '--apply-integrations ' + SelectedIds,
        '',
        SW_HIDE,
        ewWaitUntilTerminated,
        ResultCode
      );
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ExePath: String;
  DataDir: String;
  ResultCode: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    ExePath := ExpandConstant('{app}\ScreenSnip.exe');
    if FileExists(ExePath) then
    begin
      Exec(ExePath, '--quit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
      Sleep(300);
      Exec(ExePath, '--remove-all-integrations', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    end;
    Exec('taskkill.exe', '/F /IM ScreenSnip.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Exec('taskkill.exe', '/F /IM snip-hotkey.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{localappdata}\Screen Snip');
    if DirExists(DataDir) and (not UninstallSilent) then
    begin
      if MsgBox(
        'Do you also want to delete your saved screenshots and settings in ' + DataDir + '?',
        mbConfirmation,
        MB_YESNO or MB_DEFBUTTON2
      ) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;
  end;
end;
