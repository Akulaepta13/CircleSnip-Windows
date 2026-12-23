using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

sealed partial class Motion {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("dwmapi.dll",EntryPoint="DwmFlush")] static extern int FlushDesktop();
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
#if PREFERENCES_TEST
    static readonly string settingsFile=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"prefs-settings.ini");
#else
    static readonly string settingsFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Krusofiya","CircleSnip","settings.ini");
#endif
    Hotkeys keys;
    bool desktop,localSession,settingText,quiet,shiftReady,color=true,side,restoring,fromShortcut;
    bool searchLeft;
    double intensity=1.15;
    string theme="system",activationKey;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    static void DisableWindowTransition(IntPtr window){
        const int transitionsForcedDisabled=3;
        int on=1;
        DwmSetWindowAttribute(window,transitionsForcedDisabled,ref on,sizeof(int));
    }
    bool snipKeys=true,offline;
    readonly Windows.UI.ViewManagement.UISettings systemColors=new Windows.UI.ViewManagement.UISettings();
    bool lightTheme,contrastTheme;
    void ReadTheme(){
        var foreground=systemColors.GetColorValue(Windows.UI.ViewManagement.UIColorType.Foreground);
        SetTheme(SystemParameters.HighContrast || theme=="system"?foreground.G<128:theme=="light");
    }
    void SetTheme(bool light){
        bool high=SystemParameters.HighContrast;
        if(lightTheme==light && contrastTheme==high)return;
        lightTheme=light;contrastTheme=high;
        surface.glass=Palette(host,light,high);
        field.Background=new SolidColorBrush(light?Color.FromArgb(22,38,67,118):Color.FromArgb(34,255,255,255)){Opacity=.04};
    }
    readonly System.Collections.Generic.HashSet<string> localApps=new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
    string sourceApp="";
    bool privateMode {get{return offline || localSession || localApps.Contains(sourceApp);}set{localSession=value;}}
    void ApplyPrivacy(){
        if(privateMode){CancelTranslation();++serial;Reset();}
        preload.IsEnabled=!privateMode && boot==null;
    }
    void SetApplication(IntPtr window){
        sourceApp="";
        try{
            int pid;GetWindowThreadProcessId(window,out pid);
            using(var process=System.Diagnostics.Process.GetProcessById(pid))sourceApp=process.ProcessName;
        }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        Shots.SourceApp=sourceApp;
        ApplyPrivacy();
    }
    string shortcut="",lang=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ru"?"ru":"en";
    int editDelay=300;
    string mode="frame";
    IntPtr previous;
    int version;
    void Setup(){
        host.ShowInTaskbar=false;host.Topmost=true;
        keys=new Hotkeys(host,delegate{ActivateKey(keys.Active);});
        var handle=new WindowInteropHelper(host).Handle;
        DisableWindowTransition(handle);
        keys.Cancel=delegate{
            if(!host.IsVisible || PrefsOpen || showing || pending || frozen==null)return false;
            var active=GetForegroundWindow();
            if(active!=handle && active!=previous)return false;
            int stamp=version;
            host.Dispatcher.BeginInvoke((Action)delegate{
                if(!closed && version==stamp && host.IsVisible && !PrefsOpen && !showing && !pending)CloseOverlay();
            },DispatcherPriority.Input);
            return true;
        };
        if(keys.Bind(shortcut))shortcut=keys.Active;
        host.Closed+=delegate {Application.Current.Shutdown();};
#if !PREVIEW && !LOAD
        SetSnipKeys(snipKeys);
#endif
        InitGestures();
        ShowUpdateBadge();
    }
    void ActivateKey(string chord){
        activationKey=chord;fromShortcut=true;
        try{if(chord=="Win+Shift+R")VideoMode();else Capture();}
        finally{activationKey=null;fromShortcut=false;}
    }
    void VideoMode(){
        if(Recording){StopRecording();return;}
        Capture();
        if(frozen!=null)SelectMode("video");
    }
    string SnipStatus {get;set;}
    void SetSnipKeys(bool enabled){
        keys.VideoKey=Recording || RegionVideo.Available();
        snipKeys=enabled && keys.Snipping(ActivateKey);
        if(!enabled)keys.Snipping(null);
        SnipStatus=snipKeys?"Включены":enabled?"Не удалось включить":"Отключены";
    }
    bool SetShortcut(string gesture){
        if(!keys.Bind(gesture.Trim()))return false;
        shortcut=keys.Active;return true;
    }
    void Quit(){if(!closed)host.Close();}
    void LoadSettings(){
        try{
            if(!File.Exists(settingsFile))return;
            string[] lines=File.ReadAllLines(settingsFile);
            ReadShortcuts(lines,out shortcut,out snipKeys);
            foreach(string row in lines){
                var pair=row.Split(new[]{'='},2);
                if(pair.Length!=2)continue;
                string value=pair[1];bool on=value=="1";
                switch(pair[0]){
                    case "theme":theme=value=="light"||value=="dark"?value:"system";break;
                    case "corner":int c;if(int.TryParse(value,out c) && c>=0 && c<4)Shots.Corner=c;break;
                    case "anim":animate.IsChecked=on;break;
                    case "warm":preload.IsChecked=on;break;
                    case "color":color=on;break;
                    case "searchLeft":searchLeft=on;break;
                    case "offline":offline=on;break;
                    case "updates":automaticUpdates=on;break;
                    case "skipUpdate":skippedVersion=value;break;
                    case "quiet":quiet=on;break;
                    case "localApp":if(value.Length>0)localApps.Add(value);break;
                    case "light":int power;if(int.TryParse(value,out power))intensity=Math.Max(.15,Math.Min(1.15,power/100.0));break;
                    case "lang":lang=value=="en"?"en":"ru";break;
                    case "folder":if(Path.IsPathRooted(value))Shots.Folder=value;break;
                    case "sort":Shots.SortByApp=on;break;
                    case "copy":Shots.SaveCopy=on;break;
                    case "clip":Shots.ClipboardOnly=on;break;
                    case "editorFirst":editorFirst=on;break;
                    case "previewMs":int ms;if(int.TryParse(value,out ms))Shots.PreviewMs=Math.Max(0,Math.Min(10000,ms));break;
                    case "videoFps":videoFps=value=="30"?30:60;break;
                    case "recordCursor":recordCursor=on;break;
                    case "videoFolder":if(Path.IsPathRooted(value))videoFolder=value;break;
                    case "delay":int d;if(int.TryParse(value,out d))editDelay=Math.Max(100,Math.Min(1500,d));break;
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static string Flag(bool value){return value?"1":"0";}
    void Persist(){
        if(!desktop)return;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(settingsFile));
            var lines=new System.Collections.Generic.List<string>{"guide=1","offline="+Flag(offline),"key="+shortcut,"snip="+Flag(snipKeys),"theme="+theme,"corner="+Shots.Corner,"anim="+Flag(animate.IsChecked==true),
                "searchLeft="+Flag(searchLeft),"warm="+Flag(preload.IsChecked==true),"quiet="+Flag(quiet),"color="+Flag(color),"light="+(int)Math.Round(intensity*100),
                "lang="+lang,"folder="+Shots.Folder,"copy="+Flag(Shots.SaveCopy),
                "editorFirst="+Flag(editorFirst),"previewMs="+Shots.PreviewMs,
                "videoFps="+videoFps,"recordCursor="+Flag(recordCursor),"videoFolder="+videoFolder,
                "sort="+Flag(Shots.SortByApp),"clip="+Flag(Shots.ClipboardOnly),"delay="+editDelay};
            if(!automaticUpdates)lines.Add("updates=0");
            if(Updates.ParseVersion(skippedVersion)!=null)lines.Add("skipUpdate="+skippedVersion);
            foreach(string app in localApps)lines.Add("localApp="+app);
            File.WriteAllLines(settingsFile,lines);
        }catch(Exception){Notice("Не удалось записать настройки");}
    }
    static Button ActionButton(string caption,Action run){
        var button=new Button{Width=double.NaN,Height=36,FontSize=14,FontWeight=FontWeights.SemiBold,
            Margin=new Thickness(3,2,3,2),MinWidth=48,Background=Brushes.Transparent};
        button.Content=new TextBlock{Text=caption,Margin=new Thickness(12,0,12,1),VerticalAlignment=VerticalAlignment.Center};
        System.Windows.Automation.AutomationProperties.SetName(button,caption);
        button.SetResourceReference(Control.BackgroundProperty,"Highlight");
        button.Click+=delegate{run();};
        return button;
    }
    static TextBlock Label(string value){
        return new TextBlock{Text=value,FontSize=14,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10,7,10,7)};
    }
    void SelectMode(string name){
        mode=name;
        foreach(string other in new[]{"frame","video","lens","type","translate"})Btn(other).Tag=other==name?"active":null;
        if(!desktop)return;
        ClearSelection();input.Focus();
        if(mode=="type" || mode=="translate")ShowWords();
    }
    [DllImport("user32.dll",EntryPoint="GetDC")] static extern IntPtr ScreenDC(IntPtr window);
    [DllImport("user32.dll",EntryPoint="ReleaseDC")] static extern int ReturnDC(IntPtr window,IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr item);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,int[] info,int usage,out IntPtr bits,IntPtr section,int offset);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dest,int dx,int dy,int w,int h,IntPtr src,int x,int y,int operation);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    sealed class Dib:IDisposable {
        internal readonly IntPtr DC,Data;
        readonly IntPtr map,old;
        internal Dib(int w,int h){
            DC=CreateCompatibleDC(IntPtr.Zero);
            map=CreateDIBSection(DC,new[]{40,w,-h,32<<16|1,0,0,0,0,0,0},0,out Data,IntPtr.Zero,0);
            old=SelectObject(DC,map);
            if(old==IntPtr.Zero || Data==IntPtr.Zero){Dispose();throw new InvalidOperationException("Недостаточно ресурсов для кадра");}
        }
        internal void Copy(Drawing.Rectangle bounds){
            var screen=ScreenDC(IntPtr.Zero);
            try{
                if(screen==IntPtr.Zero || !BitBlt(DC,0,0,bounds.Width,bounds.Height,screen,bounds.X,bounds.Y,0xCC0020) || !GdiFlush())
                    throw new InvalidOperationException("Не удалось получить кадр с дисплея");
            }finally{if(screen!=IntPtr.Zero)ReturnDC(IntPtr.Zero,screen);}
        }
        public void Dispose(){
            if(old!=IntPtr.Zero)SelectObject(DC,old);
            if(map!=IntPtr.Zero)DeleteObject(map);
            if(DC!=IntPtr.Zero)DeleteDC(DC);
        }
    }
    static BitmapSource Grab(Drawing.Rectangle bounds){
        int w=bounds.Width,h=bounds.Height;
        using(var raw=new Dib(w,h)){
            raw.Copy(bounds);
            var frame=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,raw.Data,checked(w*h*4),w*4);
            frame.Freeze();return frame;
        }
    }
    [DllImport("user32.dll",EntryPoint="GetAsyncKeyState")] static extern short ButtonState(int code);
    BitmapSource earlyFrame;
    bool earlyButtonFree;
    void Capture(){
        if(closed)return;
        double began=Immediate.Now;
        if(PrefsOpen){ClosePrefs();FlushDesktop();}
        if(host.IsVisible){Dismiss();FlushDesktop();}
        bool quick=fromShortcut && activationKey!="Win+Shift+R" && activationKey!="Win+Shift+T" &&
            (earlyFrame!=null?earlyButtonFree:ButtonState(1)>=0);
        var initial=earlyFrame;earlyFrame=null;
        if(initial==null)previous=GetForegroundWindow();
        var monitor=Forms.Screen.FromHandle(previous);
        var bounds=monitor.Bounds;
        SetApplication(previous);
        if(Shots.Hide())FlushDesktop();
        try{
            ReadTheme();
#if LOAD
            grabStart=At;
#endif
            if(Recording){recordingBar.Hide();FlushDesktop();}
            var frame=initial??Grab(bounds);
#if LOAD
            grabEnd=At;
#endif
            var hwnd=new WindowInteropHelper(host).Handle;
            SetWindowPos(hwnd,IntPtr.Zero,bounds.X,bounds.Y,bounds.Width,bounds.Height,0x14);
            var matrix=HwndSource.FromHwnd(hwnd).CompositionTarget.TransformFromDevice;
            host.Width=bounds.Width*matrix.M11;host.Height=bounds.Height*matrix.M22;
            FitLayout();wide=false;
            StartFrame(frame);
            if(activationKey=="Win+Shift+T")SelectMode("type");
            if(host.ShowActivated)EnterBar(false,(int)Math.Min(68,Immediate.Now-began+27));
            else if(fastEntry){
                dock.IsHitTestVisible=true;
                dock.Opacity=1;
                if(animate.IsChecked==true && color)
                    edges.Play(.86*intensity,Immediate.Phase(Immediate.Now-firstLight));
            }else needsBar=true;
            host.Show();
            if(!host.ShowActivated)return;
            FocusCapture(hwnd);
            if(quick && !dragging && ButtonState(1)<0 && GetForegroundWindow()==hwnd){
                var pos=Forms.Cursor.Position;
                var point=host.PointFromScreen(new Point(pos.X,pos.Y));
                if(bounds.Contains(pos) && !new Rect(dock.TranslatePoint(new Point(),host),dock.RenderSize).Contains(point))
                    BeginDrag(MouseButton.Left,point,false);
            }
        }catch(Exception ex){Shots.Status("Захват недоступен",ex.Message);}
        finally{if(Recording)recordingBar.Show();}
    }
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from,uint to,bool attach);

    // A shortcut observed by the hook does not grant foreground rights like WM_HOTKEY.
    static void ActivateCapture(IntPtr hwnd,IntPtr source){
        var active=GetForegroundWindow();
        if(active==hwnd || (active!=source && active!=IntPtr.Zero))return;
        if(SetForegroundWindow(hwnd))return;
        if(source==IntPtr.Zero || GetForegroundWindow()!=source || IsHungAppWindow(source))return;
        int pid;
        uint own=GetCurrentThreadId(),other=GetWindowThreadProcessId(source,out pid);
        if(other==0 || own==other || !AttachThreadInput(own,other,true))return;
        try{if(GetForegroundWindow()==source)SetForegroundWindow(hwnd);}
        finally{AttachThreadInput(own,other,false);}
    }
    void FocusCapture(IntPtr hwnd,IntPtr cover=default(IntPtr)){
        SetWindowPos(hwnd,new IntPtr(-1),0,0,0,0,0x13);
        var source=cover!=IntPtr.Zero && GetForegroundWindow()==cover?cover:previous;
        ActivateCapture(hwnd,source);
        if(!fastEntry && needsBar){needsBar=false;EnterBar();}
        input.Focus();Keyboard.Focus(input);
        if(GetForegroundWindow()!=hwnd){
            int stamp=version;
            host.Dispatcher.BeginInvoke(DispatcherPriority.Background,(Action)delegate{
                if(closed || stamp!=version || !host.IsVisible || PrefsOpen || closingPanel || showing || pending)return;
                if(source!=IntPtr.Zero && GetForegroundWindow()==source){
                    ActivateCapture(hwnd,source);Keyboard.Focus(input);
                }
            });
        }
    }
    double firstLight;
    bool closingPanel,fastEntry,needsBar;
    const int ExitMs=380;
    async void CloseOverlay(){
        if(closingPanel)return;
        if(!desktop || animate.IsChecked!=true || dragging || !host.IsVisible){Dismiss();return;}
        int stamp=version;
        closingPanel=true;
        if(!showing && !pending && freeze.Opacity>=1)LiveBackdrop(false);
        int duration=showing?ReturnMs+48:ExitMs;
        if(showing || pending)Escape();
        dock.IsHitTestVisible=false;
        edges.FadeOut(ExitMs);
        var slide=(TranslateTransform)dock.RenderTransform;
        slide.BeginAnimation(TranslateTransform.YProperty,Ease(slide.Y,-13,duration));
        Fade(dock,dock.Opacity,0,duration-20);
        Fade(veil,veil.Opacity,0,duration);
        await Task.Delay(duration);
        if(!closed && version==stamp && closingPanel)Dismiss();
    }
    void Dismiss(bool restoreFocus=true){
        closingPanel=false;fastEntry=false;needsBar=false;
        if(!desktop){host.Close();return;}
        if(showing || pending){
            restoring=true;Escape();restoring=false;
        }
        ++version;
        ClosePrefs();
        StopFlow();edges.Stop();host.Hide();LiveBackdrop(false);
        if(restoreFocus && previous!=IntPtr.Zero)SetForegroundWindow(previous);
#if LOAD
        if(GetForegroundWindow()==previous)restoredAt=At;
#endif
        ClearSelection();
        frozen=null;still.Source=null;words.Clear();recognition=null;
        input.Clear();side=false;
        field.BeginAnimation(FrameworkElement.WidthProperty,null);field.Width=compact;target=compact;
        if(!pending && boot!=null && !boot.IsCompleted)++serial;
        if(priming){priming=false;homeReady=false;if(web!=null && web.CoreWebView2!=null)web.Stop();}
    }
}
