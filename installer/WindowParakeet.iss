; Makes dist\WindowParakeet-Setup.exe from dist\WindowParakeet. Run scripts\publish.ps1 -Installer instead of compiling this directly.
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
; Never change AppId: Windows uses it to recognise an update.
AppId={{6C0F3C0B-7D3F-4B0E-9C55-2B1E6E0A5D17}
AppName=WindowParakeet
AppVersion={#AppVersion}
AppVerName=WindowParakeet {#AppVersion}
VersionInfoVersion={#AppVersion}
AppPublisher=WindowParakeet contributors
AppPublisherURL=https://github.com/anik1617/windowsparakeet
AppSupportURL=https://github.com/anik1617/windowsparakeet/issues
AppUpdatesURL=https://github.com/anik1617/windowsparakeet/releases
; Installs for one person, so Windows never asks for an administrator.
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\WindowParakeet
DisableProgramGroupPage=yes
DisableDirPage=yes
DisableReadyPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
; The app holds this mutex while it runs. Setup waits for the person to quit, so it can never cut off a recording.
AppMutex=Local\WindowParakeet.Running
CloseApplications=no
ChangesEnvironment=yes
UninstallDisplayIcon={app}\WindowParakeet.exe
SetupIconFile=..\src\WindowParakeet.App\Assets\app.ico
WizardStyle=modern dark
WizardImageFile=side.png
WizardSmallImageFile=icon.png
OutputDir=..\dist
OutputBaseFilename=WindowParakeet-Setup
Compression=lzma2/max
SolidCompression=yes

[Messages]
WizardSelectTasks=Install WindowParakeet
SelectTasksDesc=It installs for your account only and needs about 200 MB.
SelectTasksLabel2=Both of these are optional.
FinishedHeadingLabel=Ready to talk
FinishedLabel=WindowParakeet is in your Start menu. The first time it opens, it offers to download its speech model (488 MB).
SetupAppRunningError=WindowParakeet is open. Right-click its icon near the clock and choose Quit, then click OK.
UninstallAppRunningError=WindowParakeet is open. Right-click its icon near the clock and choose Quit, then click OK.
ConfirmUninstall=Remove WindowParakeet from this PC?%n%nYour recordings, transcripts, settings and speech models stay in %LOCALAPPDATA%\WindowParakeet.

[Tasks]
Name: desktopicon; Description: "Add a desktop shortcut"; Flags: unchecked
Name: addtopath; Description: "Add the windowparakeet-cli command, for use in a terminal"; Flags: unchecked

[InstallDelete]
; Files an older version had and this one does not.
Type: filesandordirs; Name: "{app}\ui"
Type: files; Name: "{app}\*.dll"

[Files]
Source: "..\dist\WindowParakeet\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{userprograms}\WindowParakeet"; Filename: "{app}\WindowParakeet.exe"
Name: "{userdesktop}\WindowParakeet"; Filename: "{app}\WindowParakeet.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Environment"; ValueType: expandsz; ValueName: "Path"; ValueData: "{code:PathWithApp}"; Tasks: addtopath; Check: not IsOnPath
; "Start with Windows" is switched on inside the app. Uninstalling has to switch it off.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "WindowParakeet"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{tmp}\MicrosoftEdgeWebview2Setup.exe"; Parameters: "/silent /install"; StatusMsg: "Installing Microsoft Edge WebView2..."; Check: WasWebViewDownloaded
Filename: "{app}\WindowParakeet.exe"; Description: "Open WindowParakeet"; Flags: nowait postinstall skipifsilent

[Code]
const
  WebViewKey = 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  WebViewUrl = 'https://go.microsoft.com/fwlink/p/?LinkId=2124703';

var
  WebViewDownloaded: Boolean;

function HasVersion(Root: Integer; Key: String): Boolean;
var
  Version: String;
begin
  Result := RegQueryStringValue(Root, Key, 'pv', Version) and (Version <> '') and (Version <> '0.0.0.0');
end;

procedure CurPageChanged(Page: Integer);
begin
  if Page = wpSelectTasks then WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

{ Windows 11 includes WebView2. A few Windows 10 PCs do not have it. }
function HasWebView: Boolean;
begin
#ifdef PretendNoWebView
  Result := False;
#else
  Result := HasVersion(HKLM32, 'SOFTWARE\' + WebViewKey) or HasVersion(HKCU, 'Software\' + WebViewKey);
#endif
end;

function WasWebViewDownloaded: Boolean;
begin
  Result := WebViewDownloaded;
end;

{ Without a connection the app still installs. It says what is missing when it opens. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if HasWebView then Exit;
  try
    DownloadTemporaryFile(WebViewUrl, 'MicrosoftEdgeWebview2Setup.exe', '', nil);
    WebViewDownloaded := True;
  except
    Log('WebView2 could not be downloaded: ' + GetExceptionMessage);
  end;
end;

function UserPath: String;
begin
  if not RegQueryStringValue(HKCU, 'Environment', 'Path', Result) then Result := '';
end;

function IsOnPath: Boolean;
begin
  Result := Pos(';' + Lowercase(ExpandConstant('{app}')) + ';', ';' + Lowercase(UserPath) + ';') > 0;
end;

function PathWithApp(Param: String): String;
begin
  Result := UserPath;
  if (Result <> '') and (Result[Length(Result)] <> ';') then Result := Result + ';';
  Result := Result + ExpandConstant('{app}');
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Path: String;
  At: Integer;
begin
  if (Step <> usPostUninstall) or not IsOnPath then Exit;
  Path := ';' + UserPath + ';';
  At := Pos(';' + Lowercase(ExpandConstant('{app}')) + ';', Lowercase(Path));
  Delete(Path, At, Length(ExpandConstant('{app}')) + 1);
  RegWriteExpandStringValue(HKCU, 'Environment', 'Path', Copy(Path, 2, Length(Path) - 2));
end;
