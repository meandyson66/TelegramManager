[Setup]
AppId=TelegramManager.Desktop
AppName=TelegramManager
AppVersion=1.0.0
AppVerName=TelegramManager 1.0.0
DefaultDirName={localappdata}\Programs\TelegramManager
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
WizardStyle=modern
OutputDir=..\dist\installer
OutputBaseFilename=TelegramManager-Setup-1.0.0-x64
SetupIconFile=..\src\Assets\TelegramManager.ico
UninstallDisplayIcon={app}\TelegramManager.exe
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=no
RestartApplications=no

[Languages]
Name: "zhcn"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; Flags: unchecked

[Files]
Source: "..\dist\icon-update\TelegramManager.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\TelegramManager"; Filename: "{app}\TelegramManager.exe"
Name: "{userdesktop}\TelegramManager"; Filename: "{app}\TelegramManager.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\TelegramManager.exe"; Description: "启动 TelegramManager"; Flags: postinstall nowait skipifsilent
