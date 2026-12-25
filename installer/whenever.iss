; Makes Whenever-Setup.exe with Inno Setup. GitHub runs this, see .github/workflows/release.yml and tools/make_setup.py.
; It puts one program in one folder and makes a Start menu entry. It needs no admin rights.

#ifndef Version
  #error Say which version it is: /DVersion=1.0.0
#endif

[Setup]
AppId={{B7A5C1E2-3D0F-4B8E-9A47-52C6E1F0D3B9}
AppName=Whenever
AppVersion={#Version}
AppVerName=Whenever {#Version}
AppPublisher=lwykq
AppPublisherURL=https://github.com/lwykq/whenever
AppSupportURL=https://github.com/lwykq/whenever/issues
AppUpdatesURL=https://github.com/lwykq/whenever/releases
VersionInfoVersion={#Version}
VersionInfoDescription=Whenever setup
DefaultDirName={autopf}\Whenever
DisableWelcomePage=no
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.18362
OutputDir=..\out
OutputBaseFilename=Whenever-Setup
SetupIconFile=..\src\icon.ico
UninstallDisplayIcon={app}\Whenever.exe
UninstallDisplayName=Whenever
LicenseFile=..\LICENSE
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=no

[Messages]
WelcomeLabel2=This puts Whenever on your PC.%n%nIt's one small program in one folder. It needs no admin rights, and you can remove it in the Windows settings like any other app.
FinishedLabel=Done. Whenever sits next to the clock. Click its icon to write your first rule.

[Files]
Source: "..\out\Whenever.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Whenever"; Filename: "{app}\Whenever.exe"; Comment: "Type one sentence and your PC does it from then on"

[Run]
Filename: "{app}\Whenever.exe"; Description: "Start Whenever now"; Flags: postinstall nowait skipifsilent
; After a quiet update it only comes back if it was running before.
Filename: "{app}\Whenever.exe"; Parameters: "--tray"; Flags: nowait skipifnotsilent; Check: WasRunning

[Code]
var
  Running: Boolean;

function WasRunning: Boolean;
begin
  Result := Running;
end;

{ A program that's still running can't be opened for writing. }
function IsFree(Name: String): Boolean;
var
  Stream: TFileStream;
begin
  Result := not FileExists(Name);
  if Result then
    exit;
  try
    Stream := TFileStream.Create(Name, fmOpenReadWrite);
    Stream.Free;
    Result := True;
  except
  end;
end;

{ Whenever puts everything back that a rule changed, and then it ends. }
function CloseIt: Boolean;
var
  Code, I: Integer;
  Name: String;
begin
  Name := ExpandConstant('{app}\Whenever.exe');
  Running := not IsFree(Name);
  Result := not Running;
  if Result then
    exit;
  Exec(Name, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Log('Whenever was running, --quit said ' + IntToStr(Code));
  for I := 1 to 40 do
  begin
    Result := IsFree(Name);
    if Result then
      exit;
    Sleep(250);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not CloseIt then
    Result := 'Whenever is still running. Right-click its icon next to the clock, click Quit and try again.';
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Data, Command: String;
begin
  if Step = usUninstall then
  begin
    CloseIt;
    { "Start with Windows", but only when it leads to this folder. }
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Whenever', Command) then
      if Pos(Lowercase(ExpandConstant('{app}')), Lowercase(Command)) > 0 then
      begin
        RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Whenever');
        RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', 'Whenever');
      end;
  end;
  { Without anybody there to answer, the rules stay. }
  Data := ExpandConstant('{userappdata}\Whenever');
  if (Step = usPostUninstall) and DirExists(Data) and not UninstallSilent then
    if SuppressibleMsgBox('Delete your rules and settings too?' + #13#10#13#10 + 'Pick No if you want to install it again later.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
      DelTree(Data, True, True, True);
end;
