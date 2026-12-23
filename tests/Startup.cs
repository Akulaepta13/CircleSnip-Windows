using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;

partial class SnipTiming:Form {
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,uint message,int w,int l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    [DllImport("user32.dll")] static extern void mouse_event(int f,int x,int y,int d,IntPtr e);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr w);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr w,IntPtr dc);
    [DllImport("gdi32.dll")] static extern int GetPixel(IntPtr dc,int x,int y);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint p);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint p);
    static double Now {get{return Stopwatch.GetTimestamp()*1000.0/Stopwatch.Frequency;}}
    static string dir=AppDomain.CurrentDomain.BaseDirectory,label,file,mode;
    static StreamWriter log;
    static bool MeasureHandoff {get{return mode=="visual" || mode=="handoff";}}
    static int gaps,rounds=3;
    volatile bool stop;
    IntPtr window;
    static void Log(string msg){lock(log){log.WriteLine(msg);log.Flush();}}
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
    static void Key(byte key,bool up=false){keybd_event(key,0,(uint)((key==91?1:0)+(up?2:0)),UIntPtr.Zero);}
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int sx,int sy,int op);
    static void Escape(){Key(27);Key(27,true);}
    static IntPtr Overlay(string title="ScreenPick"){
        var h=FindWindow(null,title);
        if(h==IntPtr.Zero || !IsWindowVisible(h))return IntPtr.Zero;
        int pid;GetWindowThreadProcessId(h,out pid);
        try{using(var p=Process.GetProcessById(pid))
            return p.MainModule.FileName.Equals(file,StringComparison.OrdinalIgnoreCase)?h:IntPtr.Zero;
        }catch(ArgumentException){return IntPtr.Zero;}
    }
    static void Footprint(){
        long priv=0,ws=0;int n=0;
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(file)))using(p){
            if(!p.MainModule.FileName.Equals(file,StringComparison.OrdinalIgnoreCase))continue;
            priv+=p.PrivateMemorySize64;ws+=p.WorkingSet64;n++;
        }
        Log(string.Format("resident,{0},{1:F1},{2:F1}",n,priv/1048576.0,ws/1048576.0));
        Check(n>0,"no running instance");
    }
    async Task FocusScene(){
        for(int attempt=0;attempt<3 && !stop;attempt++){
            TopMost=attempt>0;
            Activate();SetForegroundWindow(window);await Task.Delay(90);
            if(Control.ModifierKeys==Keys.None)FixtureFocus.Activate(window);
            await Task.Delay(120);
            TopMost=false;
            if(GetForegroundWindow()==window && Control.ModifierKeys==Keys.None && Control.MouseButtons==MouseButtons.None)return;
            await Task.Delay(160);
        }
        throw new Exception("scene not focused, active "+(GetForegroundWindow()==window)+", covered "+(WindowFromPoint(new Point(750,360))!=window)+", stop "+stop+", input "+(Control.ModifierKeys!=Keys.None || Control.MouseButtons!=MouseButtons.None));
    }
    readonly Bitmap stripe=new Bitmap(32,1008,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
    async Task Trial(string kind){
        await FocusScene();
        bool fast=kind=="quick" || kind=="cross";
        bool hold=kind=="shift"||fast;
        double begin=Now;
        Key(91);Key(16);Key(83);Key(83,true);Key(91,true);if(!hold)Key(16,true);
        bool mouse=false;
        try{
            if(kind=="panel"){
                // This probe uses the 1920x1080, 125% fixture, before WPF takes over.
                var target=new Point(1248,77);
                for(int n=0;n<35 && Overlay("ScreenPick · Кадр")==IntPtr.Zero;n++)await Task.Delay(4);
                await Task.Delay(58);
                var nativeBar=Overlay("ScreenPick · Кадр");
                Check(nativeBar!=IntPtr.Zero && WindowFromPoint(target)==nativeBar && (GetForegroundWindow()==nativeBar || GetForegroundWindow()==window),
                    "toolbar not active after "+(Now-begin)+" ms, native "+nativeBar+" hit "+WindowFromPoint(target)+" focus "+GetForegroundWindow()+" WPF "+Overlay()+" fixture "+window);
                Cursor.Position=target;
                mouse=true;mouse_event(2,0,0,0,IntPtr.Zero);
                await Task.Delay(27);
                mouse_event(4,0,0,0,IntPtr.Zero);mouse=false;
                Log("settings click "+(Now-begin).ToString("F1"));
                for(int n=0;n<100 && Overlay("Настройки ScreenPick")==IntPtr.Zero;n++)await Task.Delay(22);
                var prefs=Overlay("Настройки ScreenPick");
                Check(prefs!=IntPtr.Zero && Overlay()!=IntPtr.Zero,"settings did not open");
                Log("settings active");
                PostMessage(prefs,16,0,0);await Task.Delay(250);
                Check(GetForegroundWindow()==Overlay(),"focus after closing settings");
                Escape();await Task.Delay(490);
                Check(Overlay()==IntPtr.Zero,"overlay did not close");
                return;
            }
            if(kind=="early"){
                await Task.Delay(75);
                if(GetForegroundWindow()==window || GetForegroundWindow()==Overlay() || GetForegroundWindow()==Overlay("ScreenPick · Кадр"))Escape();
                await Task.Delay(770);
                bool closed=Overlay()==IntPtr.Zero && Overlay("ScreenPick · Кадр")==IntPtr.Zero;
                Log("early escape "+closed);if(closed)return;
            }
            IntPtr dc=GetDC(IntPtr.Zero),h=IntPtr.Zero;
            var reader=Graphics.FromImage(stripe);
            var marker=reader.GetHdc();
            double cover=0,dim=0,ui=0,fg=0,bar=0,edge=0,down=0,feedback=0;
            bool gap=false;
            try{
                while(Now-begin<2000 && !stop){
                    double dt=Now-begin;
                    var at=WindowFromPoint(new Point(960,540));
                    if(cover==0 && at!=window && (at==Overlay("ScreenPick · Кадр") || at==Overlay()))cover=dt;
                    if(cover>0 && (dim==0 || MeasureHandoff && dt<1100 || !fast && mode!="base" && (bar==0 || edge==0))){
                        Check(BitBlt(marker,0,0,32,1008,dc,960,69,0xcc0020),"signal probe");
                        int center=GetPixel(marker,0,471);
                        int upper=GetPixel(marker,30,0);
                        int lower=GetPixel(marker,0,1007);
                        double tick=Now-begin;
                        if(dim==0 && Math.Abs((center&255)-184)<=5 && Math.Abs(((center>>8)&255)-47)<=5)dim=tick;
                        if(bar==0 && (upper&255)<130 && ((upper>>16)&255)>24)bar=tick;
                        if(edge==0 && ((lower>>8)&255)>65)edge=tick;
                        if(MeasureHandoff && bar>0 && (upper&255)>=150)Log("bar lost "+tick.ToString("F1")+" "+upper.ToString("X"));
                        if(MeasureHandoff && dim>0 && Math.Abs((center&255)-184)>8){
                            if(!gap){gap=true;++gaps;}
                            Log("flash "+tick.ToString("F1")+" "+center.ToString("X")+" top="+
                                (at==window?"fixture":at==Overlay()?"WPF":at==Overlay("ScreenPick · Кадр")?"cover":"other"));
                        }
                    }
                    if(fast && dim>0 && down==0){
                        Check(at==Overlay("ScreenPick · Кадр") || at==Overlay(),"missing capture");
                        Cursor.Position=new Point(720,390);
                        Check(WindowFromPoint(Cursor.Position)==at,"unsafe drag");
                        down=Now-begin;mouse=true;mouse_event(2,0,0,0,IntPtr.Zero);
                        await Task.Delay(9);Cursor.Position=new Point(1170,690);
                    }
                    if(fast && down>0 && feedback==0 && Math.Abs((GetPixel(dc,960,540)&255)-223)<5)feedback=Now-begin;
                    if(h==IntPtr.Zero && cover>0)h=Overlay();
                    if(h!=IntPtr.Zero && at==h){
                        if(fg==0 && GetForegroundWindow()==h)fg=dt;
                        if(ui==0)ui=dt;
                    }
                    if(fast && down>0 && (kind=="quick"?dt>down+75:ui>0 && dt>ui+150))break;
                    if(!fast && ui>0 && dim>0 && dt>ui+150 && (!MeasureHandoff || dt>1100) && (mode=="base" || bar>0 && edge>0 || dt>ui+510))break;
                    await Task.Delay(2);
                }
            }finally{reader.ReleaseHdc(marker);reader.Dispose();ReleaseDC(IntPtr.Zero,dc);}
            Log(string.Format("{0},{1:F2},surface {2:F1},dim {3:F1},window {4:F1},focus {5:F1},bar {6:F1},edge {7:F1}",kind,begin-origin,cover,dim,ui,fg,bar,edge));
            if(mode=="handoff")Check(cover>0 && dim>0 && bar>0 && edge>0 && ui>0,"Missing measurement");
            if(fast){
                mouse_event(4,0,0,0,IntPtr.Zero);mouse=false;
                Key(16,true);
                Log(string.Format("mouse down {0:F1}, feedback {1:F1}, release {2:F1}",down,feedback,Now-begin));
                await Task.Delay(1200);
                var editor=Overlay("Редактор ScreenPick");
                Log(kind+" editor "+(editor!=IntPtr.Zero));
                if(editor!=IntPtr.Zero)PostMessage(editor,16,0,0);
                await Task.Delay(230);
                Check(editor!=IntPtr.Zero && feedback>0,"missing editor or feedback");
                return;
            }
            Check(h!=IntPtr.Zero && !stop,"missing overlay");
            if(kind=="shift" || kind=="again" || kind=="during" || kind=="normal"){
                Check(WindowFromPoint(new Point(500,400))==h,"not topmost");
                if(kind=="again")Key(16);
                Cursor.Position=new Point(500,400);await Task.Delay(50);
                mouse=true;mouse_event(2,0,0,0,IntPtr.Zero);
                for(int i=1;i<=10;i++){
                    if(i==4 && kind=="during")Key(16);
                    if(i==8 && kind=="during")Key(16,true);
                    Cursor.Position=new Point(500+65*i,400+33*i);await Task.Delay(17);
                }
                mouse_event(4,0,0,0,IntPtr.Zero);mouse=false;
                Key(16,true);
                await Task.Delay(640);
                var editor=Overlay("Редактор ScreenPick");
                Log(kind+" editor "+(editor!=IntPtr.Zero));
                if(editor!=IntPtr.Zero)PostMessage(editor,16,0,0);
                await Task.Delay(220);
                if(mode=="fast")Check(editor!=IntPtr.Zero,"missing editor");return;
            }
            if(mode=="trace"){
                await Task.Delay(930);
                Log("escape at "+(Now-origin).ToString("F1"));
            }
            if(GetForegroundWindow()==h || GetForegroundWindow()==window)Escape();
            await Task.Delay(510);
            Log("escape "+(Overlay()==IntPtr.Zero));
            if(mode=="handoff")return;
            if(Overlay()!=IntPtr.Zero){
                Cursor.Position=new Point(730,320);
                if(WindowFromPoint(Cursor.Position)==h){
                    mouse_event(2,0,0,0,IntPtr.Zero);mouse_event(4,0,0,0,IntPtr.Zero);await Task.Delay(160);
                    if(GetForegroundWindow()==h)Escape();await Task.Delay(250);
                }
            }
        }finally{if(mouse)mouse_event(4,0,0,0,IntPtr.Zero);if(hold || kind=="again" || kind=="during")Key(16,true);}
    }
    async void Run(){
        window=Handle;
        var watch=new Thread(MonitorLoad){IsBackground=true};
        var draw=new Thread(DrawGame){IsBackground=true};
        Point old=Cursor.Position;
        timeBeginPeriod(1);origin=Now;
        try{
            if(samples!=0){
                watch.Start();Check(safe.WaitOne(3000),"GPU monitor");
                draw.Start();Check(drawing.WaitOne(4500),"draw timeout");
                for(int i=0;i<workers;i++)new Thread(Simulate){IsBackground=true}.Start(i);
            }
            await Task.Delay(700);await FocusScene();
            if(mode!="existing" && mode!="handoff"){
                Check(Process.GetProcessesByName("ScreenPick").Length==0,"another instance running");
                Process.Start(new ProcessStartInfo(file,"--tray "+mode){UseShellExecute=false});
            }
            await Task.Delay(1750);Footprint();
            if(mode=="handoff"){
                for(int i=0;i<rounds;i++){
                    if(i>0){
                        for(int n=0;n<50 && Process.GetProcessesByName(Path.GetFileNameWithoutExtension(file)).Length>1;n++)await Task.Delay(220);
                        await Task.Delay(330);
                        Footprint();
                    }
                    Check(Process.GetProcessesByName(Path.GetFileNameWithoutExtension(file)).Length==1,"UI has not unloaded");
                    await Trial("cold");
                    Check(Overlay()==IntPtr.Zero,"Escape did not dismiss overlay");
                }
                Log("# handoff trials "+rounds+", flashes "+gaps);
                Check(gaps==0,"visible flash during handoff");
                return;
            }
            if(mode=="trace"){
                await Trial("cold");
                for(int i=0;i<4;i++)await Trial("hot");
            }else if(mode=="panel")await Trial("panel");
            else if(mode=="visual"){
                await Trial("cold");await Trial("hot");await Trial("early");
            }else if(mode=="fast"){
                await Trial("quick");await Task.Delay(7700);Footprint();await Trial("cross");
                await Trial("during");await Trial("focus");await Trial("shift");await Trial("again");
            }else if(mode=="existing" || mode=="verify"){
                await Trial("early");await Trial("focus");await Trial("shift");await Trial("again");
            }else{
                for(int i=0;i<3;i++){
                    if(i>0){await Task.Delay(mode=="--warm"?800:7700);Footprint();}
                    await Trial("cold");
                    await Trial("hot");
                }
            }
            await FocusScene();
            Key(91);Key(16);Key(83);Key(83,true);Key(16,true);Key(91,true);
            await Task.Delay(900);
            var last=Overlay();Check(last!=IntPtr.Zero,"cleanup");
            PostMessage(last,16,0,0);await Task.Delay(450);
            Check(!stop && alarm==null,"aborted");
            Log("# finished");
        }catch(Exception e){Log("# FAIL "+e.Message);Environment.ExitCode=1;}
        finally{
            stop=true;
            if(draw.IsAlive)draw.Join(2800);
            if(watch.IsAlive)watch.Join(1000);
            timeEndPeriod(1);
            if(alarm!=null){Log("# alarm "+alarm);Environment.ExitCode=1;}
            Cursor.Position=old;stripe.Dispose();Close();
        }
    }
    [STAThread] static void Main(string[] args){
        if(args.Length!=4 && args.Length!=5)return;
        if(args.Length==5)rounds=Math.Min(30,Math.Max(1,int.Parse(args[4])));
        CultureInfo.DefaultThreadCurrentCulture=CultureInfo.InvariantCulture;
        label=args[0];file=Path.GetFullPath(args[1]);mode=args[2];
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        if(args[3]=="game"){samples=12;workers=5;}
        using(log=new StreamWriter(Path.Combine(dir,label+".csv"))){
            var f=new SnipTiming{FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,Bounds=Screen.PrimaryScreen.Bounds,ShowInTaskbar=false,BackColor=Color.FromArgb(223,53,129),Text="ScreenPick · запуск"};
            f.Shown+=delegate{f.Run();};Application.Run(f);
        }
    }
}
