using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using PixelFormat=System.Drawing.Imaging.PixelFormat;
using System.Text;
using System.Windows.Media;

sealed partial class Motion{
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr hdc,uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Pos p);
    [StructLayout(LayoutKind.Sequential)] struct Pos{public int l,t,r,b;}
    static string LogPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"qa.txt");
    string error;
    void Snap(string name,int w,int top,int h){
        var hwnd=new WindowInteropHelper(host).Handle;
        Pos p;GetWindowRect(hwnd,out p);
        using(var bmp=new Bitmap(p.r-p.l,p.b-p.t,PixelFormat.Format32bppArgb)){
            using(var g=Graphics.FromImage(bmp)){
                var dc=g.GetHdc();bool ok=PrintWindow(hwnd,dc,2);g.ReleaseHdc(dc);
                if(!ok)throw new Exception("PrintWindow failed");
            }
            w=Math.Min(w,bmp.Width);
            using(var part=bmp.Clone(new Rectangle((bmp.Width-w)/2,top,w,Math.Min(h,bmp.Height-top)),PixelFormat.Format32bppArgb))
                part.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png"),ImageFormat.Png);
        }
    }
    async Task OpenHome(bool record=false){
        input.Clear();Submit();
        if(record){
            await Task.Delay(100);
            Snap("gather",860,0,248);
            await Task.Delay(167);
            Snap("wait",390,0,255);
        }
        for(int i=0;i<240 && !(revealed && sheet.IsHitTestVisible) && error==null;i++)await Task.Delay(50);
        if(error!=null || !revealed || !sheet.IsHitTestVisible)throw new Exception(error??"load timed out");
        if(record){
            await Task.Delay(135);
            Snap("opening",840,0,940);
        }
        await Task.Delay(1400);
        var core=web.CoreWebView2;
        if(new Uri(core.Source).Host!="www.google.com" || core.DocumentTitle!="Google")throw new Exception("Google homepage unavailable");
    }
    async void Inspect(){
        try{
            host.Background=new LinearGradientBrush(System.Windows.Media.Color.FromRgb(119,147,175),System.Windows.Media.Color.FromRgb(26,49,84),90);
            File.WriteAllText(LogPath,"started");
            await Task.Delay(650);
            if(boot!=null)throw new Exception("not idle");
            Snap("empty",850,0,184);
            input.Text="Канатная дорога";
            var attempt=boot;
            await Task.Delay(850);
            File.AppendAllText(LogPath," widths "+compact+" "+field.ActualWidth+" "+expanded);
            Snap("typed",960,0,184);
            if(Math.Abs(field.ActualWidth-expanded)>1)throw new Exception("no expansion");
            input.Clear();
            input.Text="Как называется самая длинная канатная дорога в Альпах и сколько времени занимает подъём на вершину?";
            await Task.Delay(550);Snap("long",1120,0,230);
            if(input.LineCount<2 || attempt==null || attempt!=boot)throw new Exception("wrap/restart");
            var core=await Engine();
            for(int i=0;i<100 && !homeReady;i++)await Task.Delay(50);
            if(!homeReady || core.Source!=Home)throw new Exception("unexpected prewarm");
            File.AppendAllText(LogPath," initialized");
            await OpenHome(true);
            Snap("home",840,0,1080);
            Escape();await Task.Delay(440);
            input.Text="ещё";input.Clear();
            if(boot!=attempt || core!=web.CoreWebView2)throw new Exception("restart after Esc");
            await OpenHome();
            if(boot!=attempt || core!=web.CoreWebView2)throw new Exception("restart after second search");
            Escape();await Task.Delay(450);
            File.AppendAllText(LogPath," PASS");
        }catch(Exception e){File.AppendAllText(LogPath,e.ToString());Environment.ExitCode=1;}
        finally{host.Close();}
    }
}
