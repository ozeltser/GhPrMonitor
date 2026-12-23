; Per-user installer. Build with: ISCC /DAppVersion=1.0.0 installer\GhPrMonitor.iss
#ifndef AppVersion
  #error Pass /DAppVersion=x.y.z
#endif

[Setup]
AppId={{6E0B7E0C-5C0B-4B7B-9E0E-2B6B0C1D7A54}
AppName=GhPrMonitor
AppVersion={#AppVersion}
AppPublisher=Oleg Zeltser
AppPublisherURL=https://github.com/ozeltser/GhPrMonitor
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\GhPrMonitor
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile=..\LICENSE
SourceDir=.
OutputDir=..\dist
OutputBaseFilename=GhPrMonitor-{#AppVersion}-win-x64-setup
UninstallDisplayIcon={app}\GhPrMonitor.exe
WizardStyle=modern
CloseApplications=yes

[Tasks]
Name: desktopicon; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\artifacts\GhPrMonitor.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\GhPrMonitor"; Filename: "{app}\GhPrMonitor.exe"
Name: "{autodesktop}\GhPrMonitor"; Filename: "{app}\GhPrMonitor.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\GhPrMonitor.exe"; Description: "{cm:LaunchProgram,GhPrMonitor}"; Flags: nowait postinstall skipifsilent
