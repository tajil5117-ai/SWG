; SWG 安装包脚本（Inno Setup 6）
; 编译：ISCC.exe build\installer\swg.iss
; 前置：先跑 build/publish.sh dist/publish，把自包含单文件产物放到 dist/publish
;
; 约定：
; - 只装当前用户（{localappdata}\Programs\SWG），不弹 UAC，不需要管理员。
; - 用户数据在 %LOCALAPPDATA%\SWG（数据库、日志、缩略图缓存），卸载时不动。

#define AppName "SWG"
#define AppFullName "SWG — Steam Workshop Guardian"
#define AppVersion "0.1.0"
#define AppExe "SWG.exe"

[Setup]
AppId={{C4E1A0B2-7B3D-4F6A-9C1E-2D5F8A3B6E01}
AppName={#AppFullName}
AppVersion={#AppVersion}
AppVerName={#AppFullName} {#AppVersion}
AppPublisher=SWG
DefaultDirName={localappdata}\Programs\SWG
DefaultGroupName=SWG
DisableProgramGroupPage=yes
DisableWelcomePage=no
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\..\dist
OutputBaseFilename=SWG-Setup-{#AppVersion}
SetupIconFile=..\..\src\Swg.App\Assets\swg.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppFullName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no
AllowNoIcons=yes

[Languages]
Name: "cn"; MessagesFile: "ChineseSimplified.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："; Flags: checkedonce

[Files]
Source: "..\..\dist\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
Name: "{group}\卸载 {#AppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "立即启动 {#AppName}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Messages]
cn.WelcomeLabel2=即将在你的电脑上安装 [name/ver]。%n%n安装目录在 %1，只装当前用户，不需要管理员权限。%n%n你的模组数据、保护副本和数据库都不在这个目录里，卸载时不会被动到。
cn.FinishedHeadingLabel=安装完成
cn.FinishedLabel=SWG 已经装好。第一次启动会把现有数据库升级到新结构，保护副本和备份都留在原处。
