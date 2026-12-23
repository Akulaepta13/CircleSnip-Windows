using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Compile /define:PREVIEW /main:DragCadence. Visible, click-through, no global hotkeys.
// The observer counts unique synthetic markers. Missing samples make this a lower bound.
// --unobserved keeps the same animation and reports only WPF Rendering callbacks.
static class DragCadence {
    [STAThread] static int Main(){return Motion.RunCadence();}
}

sealed partial class Motion {
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int value);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc,int x,int y);
    [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc,int index);
    static readonly bool Unobserved=Array.IndexOf(Environment.GetCommandLineArgs(),"--unobserved")>=0;
    static readonly string LogPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Unobserved?"unobserved.csv":"cadence.csv");
    string error;
    readonly SolidColorBrush marker=new SolidColorBrush();
    readonly Stopwatch watch=new Stopwatch();
    readonly List<double> ticks=new List<double>(2048),seen=new List<double>(2048),samples=new List<double>(2048);
    long lastTick=-1;
    int refresh;
    volatile bool stopped;
    void Inspect(){}
    internal static int RunCadence(){
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var app=new Application();
        try{
            var test=new Motion(false);
            test.BeginTest();
            app.Run();
            test.Report();
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
    Thread reader;
    void BeginTest(){
        desktop=true;
        host.ShowActivated=false;host.Focusable=false;host.IsHitTestVisible=false;
        host.ShowInTaskbar=false;host.Topmost=true;
        var hwnd=new WindowInteropHelper(host).EnsureHandle();
        int flags=0x08000000|0x20|0x80;
        SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|flags);
        if((GetWindowLong(hwnd,-20)&flags)!=flags)throw new Exception("No-activate window flags unavailable");
        ink=Get<Canvas>("ink");tips=Get<Canvas>("tips");freeze=Get<Grid>("freeze");still=Get<Image>("still");
        var data=new byte[1920*1080*4];
        for(int i=0;i<data.Length;i+=4){
            data[i]=(byte)(95+(i/7680)/16);
            data[i+1]=(byte)(52+(i/4%1920)/40);data[i+2]=38;
        }
        frozen=BitmapSource.Create(1920,1080,96,96,PixelFormats.Bgr32,null,data,1920*4);
        frozen.Freeze();still.Source=frozen;freeze.Visibility=Visibility.Visible;UpdateZoom();
        var root=Get<Grid>("root");
        root.Children.Add(new Border{Width=30,Height=30,Margin=new Thickness(8),HorizontalAlignment=HorizontalAlignment.Left,
            VerticalAlignment=VerticalAlignment.Top,Background=marker});
        root.Children.Add(new TextBlock{Text="CircleSnip    ·    Проверка движения рамки",FontSize=18,Margin=new Thickness(52,10,0,0)});
        dragging=true;forced=true;anchor=new Point(70,140);
        host.Show();
        if(host.IsActive || (GetWindowLong(hwnd,-20)&flags)!=flags)throw new Exception("Window activation guard");
        var timeout=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(5700)};
        timeout.Tick+=delegate{
            timeout.Stop();CompositionTarget.Rendering-=StepFrame;stopped=true;
            host.Close();
        };
        watch.Start();
        if(!Unobserved){
            var spot=root.PointToScreen(new Point(20,20));
            reader=new Thread(()=>WatchMarker((int)spot.X,(int)spot.Y)){IsBackground=true};
            reader.Start();
        }
        CompositionTarget.Rendering+=StepFrame;timeout.Start();
    }
    void StepFrame(object sender,EventArgs e){
        long stamp=((RenderingEventArgs)e).RenderingTime.Ticks;
        if(stamp==lastTick)return;
        lastTick=stamp;
        double t=watch.Elapsed.TotalMilliseconds;
        if(!photo && t>=2800){
            photo=true;
            rim=((LinearGradientBrush)host.FindResource("Spectrum")).Clone();
            var shift=new TranslateTransform();rim.RelativeTransform=shift;
            shift.BeginAnimation(TranslateTransform.XProperty,Ease(.23,-.12,820));
        }
        double f=.5-.5*Math.Cos(2*Math.PI*t/480);
        pointer=View(new Point(710+1168*f,490+560*f));
        MarkDrag();
        ticks.Add(t);
        int code=ticks.Count%128;
        marker.Color=Color.FromRgb((byte)(64+code),(byte)(191-code),91);
    }
    void WatchMarker(int x,int y){
        var dc=GetDC(IntPtr.Zero);
        try{
            refresh=GetDeviceCaps(dc,116);
            int previous=-1;
            while(!stopped){
                if(FlushDesktop()!=0)break;
                if(stopped)break;
                // One known marker pixel only. Never store or log the sampled colour.
                uint pixel=GetPixel(dc,x,y);
                double t=watch.Elapsed.TotalMilliseconds;
                int r=(int)(pixel&255),g=(int)(pixel>>8&255),b=(int)(pixel>>16&255);
                samples.Add(t);
                if(r<64 || r>191 || r+g!=255 || b!=91 || r==previous)continue;
                previous=r;seen.Add(t);
            }
        }finally{ReleaseDC(IntPtr.Zero,dc);}
    }
    void Report(){
        if((reader!=null && !reader.Join(1500)) || error!=null)throw new Exception("Incomplete observation");
        using(var log=new StreamWriter(LogPath)){
            log.WriteLine("case,event,ms");
            if(!Unobserved)Console.WriteLine("Nominal Hz {0}, WPF tier {1}",refresh,RenderCapability.Tier>>16);
            foreach(int start in new[]{500,3300}){
                string name=start==500?"shot":"lens";
                foreach(var data in Unobserved?new[]{ticks}:new[]{ticks,samples,seen}){
                    string kind=data==ticks?"rendering":data==samples?"samples":"observed";
                    var events=data.Where(t=>t>=start && t<start+2200).ToArray();
                    foreach(double t in events)log.WriteLine(name+","+kind+","+t.ToString("F3",CultureInfo.InvariantCulture));
                    var gaps=events.Zip(events.Skip(1),(a,b)=>b-a).OrderBy(d=>d).ToArray();
                    if(gaps.Length==0){Console.WriteLine("{0} {1} unavailable",name,kind);continue;}
                    Console.WriteLine("{0} {1} {2:F1}/s p50 {3:F2} ms p95 {4:F2} ms max {5:F2} ms",
                        name,kind,events.Length/2.2,gaps[gaps.Length/2],gaps[(int)(gaps.Length*.95)],gaps.Last());
                }
            }
        }
    }
}
