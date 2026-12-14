; Inno Setup — QuotaBarSetup-{version}-{arch}.exe
; CI: pass absolute /DPublishDir (Inno resolves relative paths from this script's folder).

#ifndef MyAppName
  #define MyAppName "QuotaBar"
#endif
#ifndef MyAppExeName
  #define MyAppExeName "TaskbarQuota.exe"
#endif
#ifndef PublishDir
  #define PublishDir "..\src\TaskbarQuota.App\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\publish"
#endif
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif
#ifndef TargetArch
  #define TargetArch "x64"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

#if TargetArch == "arm64"
  #define ArchAllowed "arm64"
  #define ArchInstallMode "arm64"
#else
  #define ArchAllowed "x64compatible"
  #define ArchInstallMode "x64compatible"
#endif

[Setup]
AppId={{D9B3F1A4-6C2E-4E8F-9A1D-5B7C8E2F4A19}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=QuotaBar
AppPublisherURL=https://github.com/gepard1271-dot/QuotaBar
AppSupportURL=https://github.com/gepard1271-dot/QuotaBar/issues
AppUpdatesURL=https://github.com/gepard1271-dot/QuotaBar/releases
DefaultDirName={autopf}\QuotaBar
DefaultGroupName=QuotaBar
DisableProgramGroupPage=yes
OutputDir={#OutputDir}
OutputBaseFilename=QuotaBarSetup-{#MyAppVersion}-{#TargetArch}
SetupIconFile=..\src\TaskbarQuota.App\Assets\TaskBarQuota.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed={#ArchAllowed}
ArchitecturesInstallIn64BitMode={#ArchInstallMode}
MinVersion=10.0.19041
PrivilegesRequired=lowest

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "startup"; Description: "Launch QuotaBar automatically with Windows"; GroupDescription: "Startup:"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "QuotaBar"; ValueType: string; ValueData: """{app}\{#MyAppExeName}"" --startup-widget"; Flags: uninsdeletevalue; Tasks: startup

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--startup-widget"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--startup-widget"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Parameters: "--startup-widget"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
