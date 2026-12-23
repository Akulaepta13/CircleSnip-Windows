using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

sealed partial class Motion {
#if PREFERENCES_TEST
    const string Wake=@"Local\Krusofiya.ScreenPick.Test.Activate";
    const string SettingsSignal=@"Local\Krusofiya.ScreenPick.Test.Settings";
    const string VideoSignal=@"Local\Krusofiya.ScreenPick.Test.Video";
#else
    const string Wake=@"Local\Krusofiya.CircleSnip.Activate";
    const string SettingsSignal=@"Local\Krusofiya.ScreenPick.Settings";
    const string VideoSignal=@"Local\Krusofiya.ScreenPick.Video";
#endif
    const int SleepNormal=41,SleepLocal=42;

    static void ReadShortcuts(string[] lines,out string key,out bool enabled){
        key="";enabled=true;
        foreach(string line in lines){
            if(line.StartsWith("key=",StringComparison.Ordinal))key=line.Substring(4);
            if(line.StartsWith("snip=",StringComparison.Ordinal))enabled=line=="snip=1";
        }
    }
    static RegisteredWaitHandle Listen(EventWaitHandle wake,Action action){
        var dispatcher=Dispatcher.CurrentDispatcher;
        return ThreadPool.RegisterWaitForSingleObject(wake,delegate{dispatcher.BeginInvoke(action);},null,Timeout.Infinite,false);
    }

    static string updateCache {get{return Path.ChangeExtension(settingsFile,"updates");}}
    static DateTime nextCheck;
    static void CheckWhenIdle(object unused){
        try{
            if(DateTime.UtcNow<nextCheck)return;
            nextCheck=DateTime.UtcNow.AddHours(1);
            if(!Updates.Due(settingsFile,updateCache) || !DefaultCapture.Installed())return;
            var check=Process.Start(new ProcessStartInfo(Forms.Application.ExecutablePath,"--check-updates"){
                UseShellExecute=false,CreateNoWindow=true});
            if(check!=null)check.Dispose();
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.ComponentModel.Win32Exception){}
    }
    static bool NeedsGuide(){
        try{return !File.Exists(settingsFile) || Array.IndexOf(File.ReadAllLines(settingsFile),"guide=1")<0;}
        catch(IOException){return true;}catch(UnauthorizedAccessException){return true;}
    }
    // One resident process owns the shortcuts, the UI exits after the last window and write.
    static void RunDesktop(string[] args){
        if(args.Length>=2 && args[0]=="--session"){
            EventWaitHandle existing;
            if(EventWaitHandle.TryOpenExisting(Wake,out existing)){
                using(existing)RunSession(existing,args,args[1]);
                return;
            }
        }
        bool owner,newSettings;
        string clip=null;
        if(args.Length>0 && args[0]=="--screenclip"){
            clip=DefaultCapture.ActionFor(args);
            if(clip==null)return;
            args=new string[0];
        }
        bool prefs=Array.IndexOf(args,"--settings")>=0;
        bool install=Array.IndexOf(args,"--install")>=0;
        using(var wake=new EventWaitHandle(false,EventResetMode.AutoReset,Wake,out owner))
        using(var videoWake=new EventWaitHandle(false,EventResetMode.AutoReset,VideoSignal))
        using(var settingsWake=new EventWaitHandle(false,EventResetMode.AutoReset,SettingsSignal,out newSettings)){
            if(!owner){
                if(install)Forms.MessageBox.Show("Выйдите из уже работающей копии через настройки, затем откройте ScreenPick в меню «Пуск».","Krusofiya ScreenPick");
                else if(clip=="video")videoWake.Set();
                else if(prefs){
                    if(newSettings)Forms.MessageBox.Show("Сначала закройте CircleSnip через настройки.","Krusofiya ScreenPick");
                    else settingsWake.Set();
                }else if(Array.IndexOf(args,"--background")<0 && Array.IndexOf(args,"--tray")<0)wake.Set();
                return;
            }
#if WARM_TEST
            if(Array.IndexOf(args,"--warm")>=0){RunSession(wake,args,"warm");return;}
#endif
            bool background=Array.IndexOf(args,"--tray")>=0 || Array.IndexOf(args,"--background")>=0;
            string initial=prefs?"settings":!background && NeedsGuide()?"welcome":clip??"capture";
            bool local=false;
            string flags=(Array.IndexOf(args,"--enter")>=0?" --enter":"")+(Array.IndexOf(args,"--engine")>=0?" --engine":"");
            while(true){
                string options=flags+(local?" --local":"");
                using(var child=background?WaitForShortcut(wake,settingsWake,videoWake,options):StartSession(initial,options,false)){
                    if(child==null)return;
                    child.WaitForExit();
                    if(child.ExitCode!=SleepNormal && child.ExitCode!=SleepLocal){
                        Environment.ExitCode=child.ExitCode;
                        return;
                    }
                    local=child.ExitCode==SleepLocal;
                }
                background=true;
            }
        }
    }

    static Process StartSession(string action,string options,bool immediate){
        return Process.Start(new ProcessStartInfo(Forms.Application.ExecutablePath,
            "--session "+action+options+(immediate?" --frame":"")){UseShellExecute=false,
            RedirectStandardInput=immediate,RedirectStandardOutput=immediate,CreateNoWindow=true});
    }
    static Process WaitForShortcut(EventWaitHandle wake,EventWaitHandle settingsWake,EventWaitHandle videoWake,string options){
        string[] settings=new string[0];
        string key="";bool enabled=true;
        try{if(File.Exists(settingsFile))settings=File.ReadAllLines(settingsFile);
            ReadShortcuts(settings,out key,out enabled);}
        catch(IOException){}catch(UnauthorizedAccessException){}
        double invoked=0;
        string request=null;
        var loop=new DispatcherFrame();
        Action<string> next=value=>{if(loop.Continue){invoked=Immediate.Now;request=value;loop.Continue=false;}};
        Action capture=()=>next("capture");
        using(var first=new Immediate(settings))
        using(var bindings=new Hotkeys(null,()=>next("extra")))
        {
            bindings.Bind(key);
            bindings.VideoKey=RegionVideo.Available();
            if(enabled)bindings.Snipping(next);
            var registration=Listen(wake,capture);
            var preferences=Listen(settingsWake,()=>next("settings"));
            var video=Listen(videoWake,()=>next("video"));
            using(var timer=new System.Threading.Timer(CheckWhenIdle,null,90000,3600000))
            try{Dispatcher.PushFrame(loop);}
            finally{registration.Unregister(null);preferences.Unregister(null);video.Unregister(null);}
            if(request==null)return null;
            bindings.Bind("");
            if(request=="settings" || request=="video")return StartSession(request,options,false);
            bindings.Cancel=first.Cancel;
            try{first.Open(request,invoked,key);}
            catch(InvalidOperationException){return StartSession(request,options,false);}
            var child=StartSession(request,options,true);
            try{first.Transfer(child);}
            catch(IOException){if(!child.HasExited)Forms.MessageBox.Show("Не удалось открыть кадр","ScreenPick");}
            return child;
        }
    }

    static void WaitForFrame(int frames){
        // Rendering precedes composition. Multiple callbacks can share the same timestamp.
        var painted=new DispatcherFrame();
        var fallback=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(85)};
        fallback.Tick+=delegate{painted.Continue=false;};
        TimeSpan? previous=null;
        EventHandler next=(s,e)=>{
            var time=((RenderingEventArgs)e).RenderingTime;
            if(time==previous)return;
            previous=time;
            if(--frames==0)painted.Continue=false;
        };
        CompositionTarget.Rendering+=next;
        fallback.Start();
        try{Dispatcher.PushFrame(painted);}
        finally{fallback.Stop();CompositionTarget.Rendering-=next;}
        FlushDesktop();
    }

    static void RunSession(EventWaitHandle wake,string[] args,string request){
        double entered=0;
        bool free=ButtonState(1)>=0;
        IntPtr source=GetForegroundWindow();
        var screen=Forms.Screen.FromHandle(source).Bounds;
        System.Windows.Media.Imaging.BitmapSource early=null;
        var pipe=Array.IndexOf(args,"--frame")>=0?new BinaryReader(Console.OpenStandardInput()):null;
        if(pipe!=null){
            try{early=ReadPixels(pipe,out source,out screen,out entered);}
            catch(IOException){
                Environment.ExitCode=Array.IndexOf(args,"--local")>=0?SleepLocal:SleepNormal;return;
            }
        }
        else if(request!="warm" && request!="settings" && request!="welcome"){
            try{early=Grab(screen);}
            catch(InvalidOperationException){} // Retry once with the current monitor after initialization.
        }
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        // Initial capture starts async work before Application.Run installs WPF's context.
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
        var ui=new Motion(true){desktop=true,localSession=Array.IndexOf(args,"--local")>=0};
        ui.LoadSettings();
        if(Array.IndexOf(args,"--enter")>=0)ui.preload.IsChecked=false;
        ui.primeHome=Array.IndexOf(args,"--engine")<0;
        if(request=="welcome" && !ui.Guide(null))return;
        ui.Setup();
        if(request=="welcome")ui.Persist();
        if(early!=null && Forms.Screen.FromHandle(source).Bounds==screen){
            ui.earlyFrame=early;ui.earlyButtonFree=free;ui.previous=source;
        }
        var settingsWake=new EventWaitHandle(false,EventResetMode.AutoReset,SettingsSignal);
        var videoWake=new EventWaitHandle(false,EventResetMode.AutoReset,VideoSignal);
        Action openVideo=delegate{if(!ui.Recording)ui.VideoMode();};
        var video=Listen(videoWake,openVideo);
        var registration=Listen(wake,ui.Capture);
        var preferences=Listen(settingsWake,ui.OpenPrefs);
        var idle=new DispatcherTimer(DispatcherPriority.ApplicationIdle){Interval=TimeSpan.FromSeconds(1)};
        var sinceUse=Stopwatch.StartNew();
        ui.host.IsVisibleChanged+=delegate{sinceUse.Restart();};
        idle.Tick+=delegate{
            if(ui.Recording || Shots.Busy || app.Windows.Count!=1 || ui.host.IsVisible){sinceUse.Restart();return;}
            if(sinceUse.Elapsed.TotalSeconds<6)return;
            Environment.ExitCode=ui.localSession?SleepLocal:SleepNormal;
            ui.Quit();
        };
        try{
            if(pipe!=null){
                Console.WriteLine("ready");
                if(!pipe.ReadBoolean() || ui.earlyFrame==null){
                    Environment.ExitCode=ui.localSession?SleepLocal:SleepNormal;
                    return;
                }
                ui.earlyButtonFree=false;
                ui.fastEntry=entered>0;
                ui.firstLight=entered;
                ui.host.Topmost=false;
                ui.host.ShowActivated=false;
            }
            switch(request){
#if WARM_TEST
                case "warm":
                    var pixels=System.Windows.Media.Imaging.BitmapSource.Create(2,2,96,96,System.Windows.Media.PixelFormats.Bgr32,null,new int[4],8);
                    pixels.Freeze();ui.StartFrame(pixels);ui.Dismiss(false);break;
#endif
                case "welcome":
                    if(ui.snipKeys)Shots.Status("ScreenPick готов","Win + Shift + S   ·   Сделать снимок");
                    else ui.OpenPrefs();
                    break;
                case "settings":ui.OpenPrefs();break;
                case "capture":ui.Capture();break;
                case "video":openVideo();break;
                case "extra":ui.ActivateKey(ui.shortcut);break;
                default:ui.ActivateKey(request);break;
            }
            if(pipe!=null){
                WaitForFrame(2);
                var first=FirstGesture.Read(pipe);
                pipe.Dispose();
                if(first.button<0 || !ui.host.IsVisible){
                    Environment.ExitCode=ui.localSession?SleepLocal:SleepNormal;
                    return;
                }
                first.Apply(ui);
                // Keep the native image behind the newly raised window until DWM presents it.
                if(ui.host.IsVisible && !ui.closingPanel && !ui.closed)WaitForFrame(2);
                Console.WriteLine("shown");pipe=null;
            }
            if(request!="warm")idle.Start();
            app.Run();
        }catch(IOException){
            if(pipe==null)throw;
            Environment.ExitCode=ui.localSession?SleepLocal:SleepNormal;
        }finally{
            if(pipe!=null)pipe.Dispose();
            idle.Stop();registration.Unregister(null);preferences.Unregister(null);settingsWake.Dispose();
            video.Unregister(null);videoWake.Dispose();
            ui.CloseRecording();ui.keys.Dispose();
        }
    }
}
