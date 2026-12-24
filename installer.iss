[Setup]
AppId=Krusofiya.ScreenPick
AppName=Krusofiya ScreenPick
AppVersion=1.0.5
AppPublisher=Krusofiya
AppPublisherURL=https://github.com/Akulaepta13/Krusofiya-ScreenPick
AppSupportURL=https://github.com/Akulaepta13/Krusofiya-ScreenPick/issues
AppUpdatesURL=https://github.com/Akulaepta13/Krusofiya-ScreenPick/releases
AppMutex=Local\Krusofiya.ScreenPick.Running
VersionInfoVersion=1.0.5.0
DefaultDirName={localappdata}\Programs\Krusofiya\ScreenPick
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.17763
OutputDir=out
OutputBaseFilename=Krusofiya-ScreenPick-1.0.5-x64-Setup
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
ChangesAssociations=yes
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
ru.ReadyLabel1=Установка для текущего пользователя. После запуска можно выбрать ScreenPick по умолчанию и настроить клавиши. Системные «Ножницы» останутся в Windows.
en.ReadyLabel1=Install for your account. Choose your default capture app and shortcuts after setup. Windows Snipping Tool will remain installed. The app interface is in Russian.

[CustomMessages]
ru.ClipDescription=Снимки экрана, выделение текста и запись видео
en.ClipDescription=Screen capture, text selection and screen recording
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

[Registry]
Root: HKCU; Subkey: "Software\Classes\Krusofiya.ScreenPick.Clip"; ValueType: string; ValueData: "Krusofiya ScreenPick"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Krusofiya.ScreenPick.Clip"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Krusofiya.ScreenPick.Clip\DefaultIcon"; ValueType: string; ValueData: """{app}\ScreenPick.exe"",0"
Root: HKCU; Subkey: "Software\Classes\Krusofiya.ScreenPick.Clip\shell\open\command"; ValueType: string; ValueData: """{app}\ScreenPick.exe"" --screenclip ""%1"""
Root: HKCU; Subkey: "Software\Krusofiya\ScreenPick\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "Krusofiya ScreenPick"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Krusofiya\ScreenPick\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "{cm:ClipDescription}"
Root: HKCU; Subkey: "Software\Krusofiya\ScreenPick\Capabilities"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: """{app}\ScreenPick.exe"",0"
Root: HKCU; Subkey: "Software\Krusofiya\ScreenPick\Capabilities\URLAssociations"; ValueType: string; ValueName: "ms-screenclip"; ValueData: "Krusofiya.ScreenPick.Clip"
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "Krusofiya ScreenPick"; ValueData: "Software\Krusofiya\ScreenPick\Capabilities"; Flags: uninsdeletevalue

[Icons]
Name: "{userprograms}\Krusofiya ScreenPick"; Filename: "{app}\ScreenPick.exe"
Name: "{userprograms}\{cm:Preferences}"; Filename: "{app}\ScreenPick.exe"; Parameters: "--settings"

[Run]
Filename: "{app}\ScreenPick.exe"; Parameters: "--install"; Flags: nowait skipifsilent

[Code]
var
  ResumePath: String;

function InitializeSetup(): Boolean;
var
  Key, Folder: String;
  I: Integer;
begin
  Key := ExpandConstant('{param:SCREENPICKUPDATE|}');
  Result := Key = '';
  if Result then Exit;
  if (Length(Key) <> 32) or not WizardSilent then Exit;
  for I := 1 to Length(Key) do
    if Pos(Copy(Key, I, 1), '0123456789abcdef') = 0 then Exit;
  if not RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\Krusofiya.ScreenPick_is1', 'InstallLocation', Folder) then Exit;
  if not FileExists(AddBackslash(Folder) + 'ScreenPick.exe') then Exit;
  if not CheckForMutexes('Local\Krusofiya.ScreenPick.Running') then Exit;
  CreateMutex('Local\Krusofiya.ScreenPick.Ready.' + Key);
  for I := 1 to 300 do begin
    if not CheckForMutexes('Local\Krusofiya.ScreenPick.Running') then begin
      ResumePath := AddBackslash(Folder) + 'ScreenPick.exe';
      Result := True;
      Exit;
    end;
    Sleep(50);
  end;
end;

procedure DeinitializeSetup();
var
  Code: Integer;
begin
  if (ResumePath <> '') and FileExists(ResumePath) then
    if not Exec(ResumePath, '--background', ExtractFileDir(ResumePath), SW_HIDE, ewNoWait, Code) then
      Log('Could not restart ScreenPick. Error ' + IntToStr(Code));
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Value: string;
begin
  if CurUninstallStep <> usUninstall then Exit;
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'ScreenPick', Value) and
     (CompareText(Value, '"' + ExpandConstant('{app}\ScreenPick.exe') + '" --background') = 0) then
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'ScreenPick');
end;
