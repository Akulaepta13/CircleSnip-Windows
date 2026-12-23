param([string]$Installer = 'out\Krusofiya-ScreenPick-1.0.1-x64-Setup.exe')
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$target = Join-Path "$PWD\out" ('install-' + [guid]::NewGuid().ToString('N'))
$reg = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Krusofiya.ScreenPick_is1'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$prog = 'HKCU:\Software\Classes\Krusofiya.ScreenPick.Clip'
$caps = 'Software\Krusofiya\ScreenPick\Capabilities'
$registered = 'HKCU:\Software\RegisteredApplications'
function Get-CaptureEntry {
    (Get-ItemProperty -Path $registered -Name 'Krusofiya ScreenPick' -ErrorAction SilentlyContinue).'Krusofiya ScreenPick'
}
if ((Get-CaptureEntry) -or (Test-Path $prog) -or (Test-Path "HKCU:\$caps")) { throw 'Existing ScreenPick protocol registration' }
$menu = [Environment]::GetFolderPath('Programs')
$links = @('Krusofiya ScreenPick.lnk','ScreenPick Settings.lnk','Настройки ScreenPick.lnk')
if ((Test-Path $reg) -or (Get-Process -Name ScreenPick -ErrorAction SilentlyContinue)) { throw 'Use a test account without an existing ScreenPick installation.' }
foreach ($item in $links) {
    if (Test-Path -LiteralPath (Join-Path $menu $item)) { throw "Existing shortcut: $item" }
}
function Get-StartupEntries {
    foreach ($name in 'CircleSnip','ScreenPick') {
        (Get-ItemProperty -Path $run -Name $name -ErrorAction SilentlyContinue).$name
    }
}
function Invoke-Package([string]$File,[string]$Options) {
    $process = Start-Process -FilePath $File -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART $Options" -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "$File returned $($process.ExitCode)" }
}
$before = @(Get-StartupEntries) -join '|'
try {
    Invoke-Package (Resolve-Path $Installer).Path ('/LANG=en /DIR="' + $target + '"')
    if ((Get-ItemProperty $reg).InstallLocation.TrimEnd('\') -ne $target) { throw 'Unexpected installation path' }
    $shell = New-Object -ComObject WScript.Shell
    foreach ($item in $links[0..1]) {
        $shortcut = $shell.CreateShortcut((Join-Path $menu $item))
        if ($shortcut.TargetPath -ne "$target\ScreenPick.exe") { throw "Invalid shortcut: $item" }
    }
    if ($shortcut.Arguments -ne '--settings') { throw 'Missing settings argument' }
    foreach ($name in 'ScreenPick.exe','WebView2Loader.dll','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.Wpf.dll','zxing.dll','LICENSE','LICENSE.txt','NOTICE.txt','BRAND.md','ZXing-LICENSE.txt') {
        if ((Get-FileHash "$target\$name").Hash -ne (Get-FileHash "bin\$name").Hash) { throw "Changed file: $name" }
    }
    if ((Get-Item "$target\ScreenPick.exe").VersionInfo.FileVersion -ne '1.0.1.0') { throw 'Version mismatch' }
    if ((Get-CaptureEntry) -ne $caps -or (Get-Item "HKCU:\$caps\URLAssociations").GetValue('ms-screenclip') -ne 'Krusofiya.ScreenPick.Clip') { throw 'Missing capture registration' }
    if ((Get-Item "$prog\shell\open\command").GetValue('') -ne ('"' + $target + '\ScreenPick.exe" --screenclip "%1"')) { throw 'Unexpected capture command' }
    if ((Get-Item $prog).GetValueNames() -notcontains 'URL Protocol') { throw 'Missing protocol marker' }
    Write-Output 'PASS per-user install, entry, shortcuts, version, binaries and notices'
} finally {
    if (Test-Path -LiteralPath "$target\unins000.exe") {
        Invoke-Package "$target\unins000.exe" ''
    }
}
if ((Test-Path $reg) -or (Test-Path "$target\ScreenPick.exe")) { throw 'Uninstall incomplete' }
foreach ($item in $links) {
    if (Test-Path -LiteralPath (Join-Path $menu $item)) { throw "Shortcut not removed: $item" }
}
if ((Get-CaptureEntry) -or (Test-Path $prog) -or (Test-Path "HKCU:\$caps")) { throw 'Capture registration not removed' }
if ($before -ne (@(Get-StartupEntries) -join '|')) { throw 'Startup entry changed' }
Write-Output 'PASS uninstall and startup preservation'
