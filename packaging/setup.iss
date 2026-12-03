#define AppName "Miami Graphics"
#ifndef Flavor
#error Flavor is required
#endif
#ifndef InputDir
#error InputDir is required
#endif
[Setup]
AppId=MiamiGraphics-2.4.2-{#Flavor}
AppName={#AppName} ({#Flavor})
AppVersion=2.4.2
DefaultDirName={localappdata}\Programs\Miami Graphics {#Flavor}
DefaultGroupName=Miami Graphics {#Flavor}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\outputs\releases
OutputBaseFilename=MiamiGraphics-2.4.2-{#Flavor}-Setup
Compression=lzma2/fast
SolidCompression=yes
UninstallDisplayIcon={app}\Miami Graphics.exe
[Files]
Source: "{#InputDir}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion
[Icons]
Name: "{group}\Miami Graphics"; Filename: "{app}\Miami Graphics.exe"
[Run]
Filename: "{app}\Miami Graphics.exe"; Description: "Launch Miami Graphics"; Flags: nowait postinstall skipifsilent
