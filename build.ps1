param([switch]$Test,[switch]$Lab,[switch]$PartsOnly,[switch]$Next,[switch]$Alpha3,[switch]$Alpha4,[switch]$Alpha5,[switch]$Alpha6,[switch]$Alpha7)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$null=[xml][IO.File]::ReadAllText("$PSScriptRoot\src\Guide.xaml")
$bin=if($Alpha7){'bin-alpha7'}elseif($Alpha6){'bin-alpha6'}elseif($Alpha5){'bin-alpha5'}elseif($Alpha4){'bin-alpha4'}elseif($Alpha3){'bin-alpha3'}elseif($Next){'bin-next'}else{'bin'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
New-Item -Path $bin,packages -ItemType Directory -Force | Out-Null
function Restore-PackageFile($name,$version,$hash,$entries){
    $archive="packages\$name.$version.nupkg"
    if(!(Test-Path -LiteralPath $archive)){
        Invoke-WebRequest -UseBasicParsing -Uri "https://api.nuget.org/v3-flatcontainer/$name/$version/$name.$version.nupkg" -OutFile $archive
    }
    if((Get-FileHash $archive -Algorithm SHA256).Hash -ne $hash){throw "Invalid package hash $name"}
    $zip=[IO.Compression.ZipFile]::OpenRead((Resolve-Path $archive).Path)
    try{
        foreach($entry in $entries){
            $file=$zip.GetEntry($entry)
            if(!$file){throw "Missing $entry"}
            $out=Join-Path "$PSScriptRoot\$bin" $file.Name
            [IO.Compression.ZipFileExtensions]::ExtractToFile($file,$out,$true)
        }
    } finally {$zip.Dispose()}
}
Restore-PackageFile microsoft.web.webview2 1.0.4402.50 CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B @('lib/net462/Microsoft.Web.WebView2.Core.dll','lib/net462/Microsoft.Web.WebView2.Wpf.dll','runtimes/win-x64/native/WebView2Loader.dll','LICENSE.txt','NOTICE.txt')
Restore-PackageFile zxing.net 0.16.11 7D39234D668E558B3D374D18116ED57021D7C0DF482801F1E1DB4F1DB9314EC3 @('lib/net48/zxing.dll')
Copy-Item docs\ZXing-LICENSE.txt,GUIDE.ru.md,PLAN.md,BRAND.md,LICENSE -Destination $bin -Force
New-Item -ItemType Directory -Path $bin\docs -Force | Out-Null
$repo='Akulaepta13/Krusofiya-ScreenPick'
$tag='v1.0.5'
foreach($page in 'README.md','README.ru.md'){
    $content=[IO.File]::ReadAllText("$PSScriptRoot\$page")
    $content=$content.Replace('(docs/media/', "(https://raw.githubusercontent.com/$repo/$tag/docs/media/")
    $content=$content.Replace('(docs/', "(https://github.com/$repo/blob/$tag/docs/")
    [IO.File]::WriteAllText("$PSScriptRoot\$bin\$page",$content)
}
Copy-Item docs\ZXing-LICENSE.txt,docs\MEASUREMENTS.md,docs\ALPHA4.md,docs\ALPHA5.md,docs\ALPHA6.md,docs\ALPHA7.md,docs\benchmark.csv -Destination $bin\docs -Force
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs=@('/nologo','/optimize+','/platform:x64','/codepage:65001','/r:System.dll','/r:System.Core.dll','/r:System.Xaml.dll','/r:System.Runtime.Serialization.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll',"/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll","/r:$bin\Microsoft.Web.WebView2.Core.dll","/r:$bin\Microsoft.Web.WebView2.Wpf.dll","/r:$bin\zxing.dll")
$refs+=@('System.Runtime','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime') | ForEach-Object { "/r:$fx\$_.dll" }
$refs+=@('Foundation','Graphics','Media','UI','Globalization','Storage') | ForEach-Object { "/r:$env:WINDIR\System32\WinMetadata\Windows.$_.winmd" }
function Build-Target($name,$sources,$options) {
    & "$fx\csc.exe" @refs @options "/out:$name.exe" @sources
    if($LASTEXITCODE){throw "Compile failed $name"}
}
$app=@('/target:winexe','/win32icon:src\Dove.ico','/resource:src\Dove.png,Dove.png','/resource:src\Motion.xaml,Motion.xaml','/resource:src\Preferences.xaml,Preferences.xaml','/resource:src\Guide.xaml,Guide.xaml','/resource:docs\media\practice.jpg,Practice.jpg')
New-Item -ItemType Directory -Path out -Force | Out-Null
Build-Target out\EntranceArt @('src\Palette.cs','tests\EntranceArt.cs') @('/target:exe')
& .\out\EntranceArt.exe out
if($LASTEXITCODE){throw 'Toolbar render failed'}
$app+=@('/resource:out\Dark.bin,Dark.bin','/resource:out\Light.bin,Light.bin')
$src=@(Get-ChildItem src\*.cs | ForEach-Object FullName)
if(!$PartsOnly){Build-Target $bin\ScreenPick $src $app}
if($Test -or $Lab){
    New-Item -Path out -ItemType Directory -Force | Out-Null
    Copy-Item $bin\*.dll -Destination out -Force
}
if($Test){
    Build-Target out\UpdatesTest @('src\Updates.cs','tests\UpdatesTest.cs') @('/main:UpdatesTest')
    & ".\out\UpdatesTest.exe"
    if($LASTEXITCODE){throw 'Test failed UpdatesTest'}
    Build-Target out\RecordingTest @('src\Recording.cs','tests\RecordingTest.cs') @('/define:RECORDING_TEST','/main:RecordingTest')
    & ".\out\RecordingTest.exe"
    if($LASTEXITCODE){throw 'Test failed RecordingTest'}
    $parts=[ordered]@{OcrTest='Ocr';QrTest='Qr';HotkeysTest='Hotkeys';ShotsTest=@('Shots','Editor');LensCheck='Google'}
    foreach($key in $parts.Keys){
        $inputs=@($parts[$key] | ForEach-Object {"src\$_.cs"})+@("tests\$key.cs")
        Build-Target "out\$key" $inputs @('/define:SHOTS_TEST')
        & ".\out\$key.exe"
        if($LASTEXITCODE){throw "Test failed $key"}
    }
}
if($Lab){
    Build-Target out\SearchFocusTest @('tests\SearchFocusTest.cs','tests\FixtureFocus.cs') @('/target:exe',"/r:$fx\WPF\UIAutomationClient.dll","/r:$fx\WPF\UIAutomationTypes.dll")
    Copy-Item tests\drive.hlsl out
    New-Item -ItemType Directory -Path out\warm5 -Force | Out-Null
    Copy-Item $bin\*.dll -Destination out\warm5 -Force
    Build-Target out\warm5\ScreenPick $src ($app+'/define:WARM_TEST')
    Build-Target out\Startup @('tests\Startup.cs','tests\FixtureFocus.cs','tests\Game.cs','tests\Telemetry.cs') @('/target:winexe')
    Build-Target out\PackageTest @('tests\PackageTest.cs','tests\FixtureFocus.cs') @('/target:winexe','/r:System.Management.dll')
    foreach($name in 'QuickDrag','VideoTest','ScrollTest','GoogleTiming'){
        Build-Target "out\$name" ($src+"tests\$name.cs"+'tests\FixtureFocus.cs') ($app+'/define:PREVIEW')
    }
    Build-Target out\FirstRun $src ($app+'/define:PREFERENCES_TEST')
    Build-Target out\PreferencesTest ($src+'tests\PreferencesTest.cs'+'tests\FixtureFocus.cs') @('/main:PreferencesTest','/resource:src\Dove.png,Dove.png','/define:PREFERENCES_TEST','/resource:src\Motion.xaml,Motion.xaml','/resource:src\Preferences.xaml,Preferences.xaml','/resource:src\Guide.xaml,Guide.xaml','/resource:docs\media\practice.jpg,Practice.jpg')
    Build-Target out\PointerTest ($src+'tests\PointerTest.cs') ($app+'/define:PREVIEW')
    Build-Target out\NativeTest ($src+'tests\NativeTest.cs'+'tests\FixtureFocus.cs') ($app+'/define:PREVIEW')
    Build-Target out\Integrated ($src+'tests\Integrated.cs') ($app+'/define:PREVIEW')
    Build-Target out\Preview ($src+'tests\Preview.cs') ($app+'/define:PREVIEW')
    Build-Target out\Record ($src+'tests\Record.cs') ($app+'/define:PREVIEW,RECORD')
    Build-Target out\Step ($src+'tests\Step.cs') ($app+'/define:PREVIEW,RECORD,STEP')
    Build-Target out\SceneTest @('tests\SceneTest.cs','src\ObjectBounds.cs') @('/main:SceneTest')
    Build-Target out\EdgeTest @('src\EdgeLight.cs','tests\EdgeTest.cs') @('/main:EdgeTest')
    Build-Target out\DeliveryTest @('src\Editor.cs','src\Shots.cs','src\Ocr.cs','tests\DeliveryTest.cs') @('/main:DeliveryTest','/r:Microsoft.CSharp.dll')
    foreach($name in 'DragTest','DragCadence'){
        Build-Target "out\$name" ($src+"tests\$name.cs") @('/define:PREVIEW',"/main:$name",'/resource:src\Motion.xaml,Motion.xaml')
    }
    Build-Target out\MotionRace ($src+@('tests\MotionRace.cs','tests\Compare.cs','tests\Game.cs','tests\Telemetry.cs')) ($app+@('/define:LOAD','/main:SnipTiming'))
}
