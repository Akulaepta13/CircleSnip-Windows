using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;
using ScreenPoint=System.Drawing.Point;

sealed partial class Motion {
    static readonly string LogPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"quick.log");
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(ScreenPoint point);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags,int dx,int dy,int delta,UIntPtr info);
    string error;
    bool running;
    async void Inspect(){
        if(running)return;
        running=true;
        var old=Forms.Cursor.Position;
        var scene=new Window{Topmost=true,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            Width=host.Width,Height=host.Height,Left=host.Left,Top=host.Top,
            Background=new LinearGradientBrush(Colors.SteelBlue,Colors.DarkSlateBlue,75)};
        try{
            bool early=Array.IndexOf(Environment.GetCommandLineArgs(),"--early")>=0;
            File.WriteAllText(LogPath,"capture-ms,press-ms,first-change-ms-from-down,changes-in-180ms,max-gap-ms\n");
            desktop=true;privateMode=true;Setup();
            host.Hide();scene.Show();scene.Activate();
            var hwnd=new WindowInteropHelper(host).Handle;
            var screen=new WindowInteropHelper(scene).Handle;
            var a=scene.PointToScreen(new Point(90,160));
            var b=scene.PointToScreen(new Point(host.Width-100,host.Height-85));
            for(int pass=0;pass<10;pass++){
                await Task.Delay(350);
                var start=new ScreenPoint((int)a.X,(int)a.Y);
                Forms.Cursor.Position=start;
                await Task.Delay(45);
                if(GetForegroundWindow()!=screen || WindowFromPoint(start)!=screen || Keyboard.Modifiers!=ModifierKeys.None ||
                    Forms.Control.MouseButtons!=Forms.MouseButtons.None)throw new Exception("Scene inactive");
                var clock=new Stopwatch();
                var captureTime=new Stopwatch();
                double downTime=0;
                var movement=new Action(delegate{
                    if(early)System.Threading.Thread.Sleep(6);
                    var top=GetForegroundWindow();
                    if(top!=screen && top!=hwnd)return;
                    downTime=captureTime.Elapsed.TotalMilliseconds;
                    clock.Start();
                    mouse_event(2,0,0,0,UIntPtr.Zero);
                    while(clock.Elapsed.TotalMilliseconds<180){
                        top=GetForegroundWindow();
                        if(top!=screen && top!=hwnd)break;
                        double t=clock.Elapsed.TotalMilliseconds/180;
                        Forms.Cursor.Position=new ScreenPoint((int)(a.X+(b.X-a.X)*t),(int)(a.Y+(b.Y-a.Y)*t));
                        System.Threading.Thread.Sleep(2);
                    }
                });
                var changes=new System.Collections.Generic.List<double>();
                double width=0;
                EventHandler tick=(s,e)=>{
                    double t=clock.Elapsed.TotalMilliseconds;
                    if(t>180 || !dragging || region.IsEmpty || region.Width==width)return;
                    width=region.Width;changes.Add(t);
                };
                CompositionTarget.Rendering+=tick;
                try{
                    captureTime.Start();
                    var motion=early?Task.Run(movement):null;
                    fromShortcut=true;Capture();fromShortcut=false;
                    double captured=captureTime.Elapsed.TotalMilliseconds;
                    if(!early && (GetForegroundWindow()!=hwnd || WindowFromPoint(start)!=hwnd || !privateMode))
                        throw new Exception("Capture inactive");
                    await (motion??Task.Run(movement));
                    await Task.Delay(25);
                    if(!dragging || GetForegroundWindow()!=hwnd || error!=null)throw new Exception("Drag lost "+error);
                    changes.Add(180);
                    double largest=changes.Zip(new[]{0d}.Concat(changes),(x,y)=>x-y).Max();
                    File.AppendAllText(LogPath,string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "{0:F1},{1:F1},{2:F1},{3},{4:F1}\n",captured,downTime,changes[0],changes.Count-1,largest));
                }finally{
                    CompositionTarget.Rendering-=tick; ClearSelection();mouse_event(4,0,0,0,UIntPtr.Zero);
                }
                Dismiss();scene.Activate();
            }
        }catch(Exception ex){File.AppendAllText(LogPath,ex.ToString());Environment.ExitCode=1;}
        finally{Forms.Cursor.Position=old;scene.Close();host.Close();}
    }
}
