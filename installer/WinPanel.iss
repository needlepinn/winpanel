; Builds the Windows installer with Inno Setup 6. Run tools\Build-Installer.ps1, which fills in the version and folders.

#ifndef AppVersion
  #error Run tools\Build-Installer.ps1 instead of compiling this file directly.
#endif
; Another name lets a test install live beside the real one.
#ifndef AppName
  #define AppName "WinPanel"
#endif

[Setup]
#if AppName == "WinPanel"
AppId={{8C0B6C0E-6E0B-4F0B-9C53-3B1B6D5D7A41}
; The app holds this while it runs, so setup asks to quit it first.
AppMutex=Local\WinPanel.SingleInstance
#else
AppId={#AppName}
#endif
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Edi Ruhiat
AppPublisherURL=https://ediruhiat.com
AppCopyright=Copyright (c) 2026 Edi Ruhiat
VersionInfoVersion={#AppVersion}
LicenseFile=..\LICENSE
SetupIconFile=..\src\WinPanel\winpanel.ico
UninstallDisplayIcon={app}\WinPanel.exe
WizardStyle=modern

; For the current user only, so it needs no administrator.
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto

; Windows 11
MinVersion=10.0.22000
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

OutputDir={#OutputDir}
OutputBaseFilename={#AppName}-{#AppVersion}-setup
Compression=lzma2/max
SolidCompression=yes

[InstallDelete]
; Files of an older version that the new one no longer has.
Type: files; Name: "{app}\*.dll"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\WinPanel.exe"

[Run]
Filename: "{app}\WinPanel.exe"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
// "Start with Windows" is a switch in Panel Settings. Remove it only when it starts this copy.
procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Command: String;
begin
  if (Step = usPostUninstall)
    and RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#AppName}', Command)
    and (CompareText(RemoveQuotes(Command), ExpandConstant('{app}\WinPanel.exe')) = 0) then
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#AppName}');
end;
