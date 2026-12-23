[Setup]
AppId=Krusofiya.ScreenPick
AppName=Krusofiya ScreenPick
AppVersion=1.0.0
AppPublisher=Krusofiya
AppPublisherURL=https://github.com/Akulaepta13/CircleSnip-Windows
AppSupportURL=https://github.com/Akulaepta13/CircleSnip-Windows/issues
AppUpdatesURL=https://github.com/Akulaepta13/CircleSnip-Windows/releases
AppMutex=Local\Krusofiya.ScreenPick.Running
VersionInfoVersion=1.0.0.0
DefaultDirName={localappdata}\Programs\Krusofiya\ScreenPick
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.17763
OutputDir=out
OutputBaseFilename=Krusofiya-ScreenPick-1.0.0-x64-Setup
SetupIconFile=src\Dove.ico
UninstallDisplayIcon={app}\ScreenPick.exe
WizardStyle=modern
DisableWelcomePage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=no
DisableFinishedPage=yes
ShowLanguageDialog=no
CloseApplications=no
RestartApplications=no
Compression=lzma2/max
SolidCompression=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Messages]
ru.SetupAppRunningError=ScreenPick работает. Откройте «Настройки ScreenPick» в меню «Пуск», завершите запись или редактирование и нажмите «Выйти из ScreenPick».%n%nЗатем нажмите «ОК».
en.SetupAppRunningError=ScreenPick is running. Open ScreenPick Settings in Start, finish any recording or edit and choose Exit (Выйти из ScreenPick). Then press OK.
ru.UninstallAppRunningError=В меню «Пуск» откройте «Настройки ScreenPick», завершите запись или редактирование и нажмите «Выйти из ScreenPick». Затем продолжите удаление.
en.UninstallAppRunningError=Open ScreenPick Settings in Start, finish any recording or edit and choose Exit (Выйти из ScreenPick) before uninstalling.
ru.ReadyLabel1=Установка для текущего пользователя. После запуска можно выбрать сочетания «Ножниц» и автозапуск. Системные «Ножницы» останутся в Windows.
en.ReadyLabel1=Install for your account. Choose shortcuts and startup in the app. Windows Snipping Tool will remain installed. The app interface is in Russian.

[CustomMessages]
ru.Preferences=Настройки ScreenPick
en.Preferences=ScreenPick Settings

[Files]
Source: "bin\ScreenPick.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\Microsoft.Web.WebView2.Core.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\Microsoft.Web.WebView2.Wpf.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\WebView2Loader.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\zxing.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\LICENSE"; DestDir: "{app}"
Source: "bin\LICENSE.txt"; DestDir: "{app}"
Source: "bin\NOTICE.txt"; DestDir: "{app}"
Source: "bin\ZXing-LICENSE.txt"; DestDir: "{app}"
Source: "bin\BRAND.md"; DestDir: "{app}"
Source: "bin\GUIDE.ru.md"; DestDir: "{app}"

Source: "bin\PLAN.md"; DestDir: "{app}"
Source: "bin\docs\*.md"; DestDir: "{app}\docs"
Source: "bin\docs\benchmark.csv"; DestDir: "{app}\docs"
Source: "bin\docs\ZXing-LICENSE.txt"; DestDir: "{app}\docs"

[Icons]
Name: "{userprograms}\Krusofiya ScreenPick"; Filename: "{app}\ScreenPick.exe"
Name: "{userprograms}\{cm:Preferences}"; Filename: "{app}\ScreenPick.exe"; Parameters: "--settings"

[Run]
Filename: "{app}\ScreenPick.exe"; Parameters: "--install"; Flags: nowait skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Value: string;
begin
  if CurUninstallStep <> usUninstall then Exit;
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'ScreenPick', Value) and
     (CompareText(Value, '"' + ExpandConstant('{app}\ScreenPick.exe') + '" --background') = 0) then
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'ScreenPick');
end;
