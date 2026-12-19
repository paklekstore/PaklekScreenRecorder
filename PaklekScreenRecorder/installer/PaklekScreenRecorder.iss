; Skrip Inno Setup 6 untuk membuat Installer Windows resmi Paklek Screen Recorder
; Menghasilkan file Setup (.exe) dengan shortcut Start Menu, Desktop, dan Uninstaller.

#define MyAppName "Paklek Screen Recorder"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Paklek"
#define MyAppExeName "PaklekScreenRecorder.exe"
#define PublishDir "..\publish\win-x64"

[Setup]
; GUID unik agar Windows mengenali upgrade versi di Add/Remove Programs
AppId={{8F6D4A2E-5C1B-49A3-B7E2-3D9F0A1C6E42}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
AllowNoIcons=yes
; Bisa diinstal untuk semua user (Program Files) atau user aktif saja
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist-installer
OutputBaseFilename=PaklekScreenRecorder-Setup-v{#MyAppVersion}
SetupIconFile=..\assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes

[Languages]
Name: "indonesian"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Buat ikon pintasan di Desktop"; GroupDescription: "Ikon Tambahan:"; Flags: unchecked

[Files]
; Seluruh hasil dotnet publish win-x64 (termasuk .exe, DLL, dan assets\app.ico)
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Jika ffmpeg.exe ada di folder proyek atau publish, ikut dibundel ke folder instalasi
#if FileExists("..\ffmpeg.exe")
Source: "..\ffmpeg.exe"; DestDir: "{app}"; Flags: ignoreversion
#endif

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\assets\app.ico"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\assets\app.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Jalankan {#MyAppName} sekarang"; Flags: nowait postinstall skipifsilent
