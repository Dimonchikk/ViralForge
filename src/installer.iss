; Інсталятор ViralForge (Inno Setup 6). Збирається в build.yml: ISCC /DAppVer=1.2.3 src\installer.iss
#ifndef AppVer
  #define AppVer "0.0.0"
#endif

[Setup]
AppId={{4DD974C0-8247-400C-9CC0-51B0E215F3BD}
AppName=ViralForge
AppVersion={#AppVer}
AppVerName=ViralForge {#AppVer}
AppPublisher=Dimonchikk
AppPublisherURL=https://dimonchikk.github.io/ViralForge/
AppSupportURL=https://github.com/Dimonchikk/ViralForge
AppUpdatesURL=https://github.com/Dimonchikk/ViralForge/releases
VersionInfoVersion={#AppVer}
DefaultDirName={localappdata}\Programs\ViralForge
DefaultGroupName=ViralForge
DisableProgramGroupPage=yes
DisableDirPage=auto
DisableReadyPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=ViralForge-Setup
SetupIconFile=app.ico
UninstallDisplayIcon={app}\ViralForge.exe
UninstallDisplayName=ViralForge
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
AppMutex=ViralForge_SingleInstance
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "uk"; MessagesFile: "compiler:Languages\Ukrainian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\dist\ViralForge.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\ViralForge"; Filename: "{app}\ViralForge.exe"; Comment: "Нарізка відео у вертикальні шортси"
Name: "{autodesktop}\ViralForge"; Filename: "{app}\ViralForge.exe"; Tasks: desktopicon; Comment: "Нарізка відео у вертикальні шортси"

[Run]
Filename: "{app}\ViralForge.exe"; Description: "{cm:LaunchProgram,ViralForge}"; Flags: nowait postinstall skipifsilent
; після тихого оновлення з програми — запустити її знову
Filename: "{app}\ViralForge.exe"; Flags: nowait; Check: WizardSilent
