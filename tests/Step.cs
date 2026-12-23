using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Imaging;
using Point=System.Windows.Point;
sealed partial class Motion {
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Pos b);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    [StructLayout(LayoutKind.Sequential)] struct Pos {public int l,t,r,b;}
    static string LogPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"steps-log.txt");

    string error;
    void TestBackdrop(){
        host.Background=new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromRgb(112,143,169),System.Windows.Media.Color.FromRgb(25,45,68),90);
    }
    static Point GlyphCenter(FrameworkElement glyph,Grid root){
        return glyph.TranslatePoint(new Point(glyph.ActualWidth/2,glyph.ActualHeight/2),root);
    }
    static void CheckStep(bool condition,int ms,string detail){
        if(!condition)throw new Exception(ms+" ms: "+detail);
    }
    static async Task CaptureStep(IntPtr hwnd,Bitmap bmp,Graphics g,string path){
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        await Task.Delay(55);
        DwmFlush();
        var dc=g.GetHdc();
        try{if(!PrintWindow(hwnd,dc,2))throw new Exception("PrintWindow");}
        finally{g.ReleaseHdc(dc);}
        int width=Math.Min(970,bmp.Width);
        using(var part=bmp.Clone(new Rectangle((bmp.Width-width)/2,0,width,bmp.Height),PixelFormat.Format32bppRgb))
            part.Save(path,ImageFormat.Jpeg);
    }
    async void Inspect(){
        try {
            var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"detail");
            Directory.CreateDirectory(dir);
            File.WriteAllText(LogPath,"started");
            await Task.Delay(600);
            input.Text="Альпы";input.CaretIndex=input.Text.Length;
            await Task.Delay(1500);
            var root=Get<Grid>("root");
            var start=GlyphCenter(Get<FrameworkElement>("loupe"),root);
            Submit();
            for(int i=0;i<160 && !revealed && error==null;i++)await Task.Delay(50);
            if(!revealed || error!=null)throw new Exception(error??"No page");
            await Task.Delay(750);
            if(new Uri(web.CoreWebView2.Source).AbsolutePath!="/search")throw new Exception("No Google results");
            var hwnd=new WindowInteropHelper(host).Handle;Pos size;GetWindowRect(hwnd,out size);
            int w=size.r-size.l,h=size.b-size.t;
            var glyph=(FrameworkElement)token.Children[0];
            var header=Get<DockPanel>("header");
            var device=HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice;
            CheckStep((source-start).Length<.1,0,"source differs from input glyph");
            Point previous=source;
            Rect prior=origin;
            double narrow=double.PositiveInfinity,opacity=0;
            int tightest=0,steps=(Duration+7)/8;
            bool opening=false;
            using(var output=new StreamWriter(Path.Combine(dir,"time.csv")))
            using(var bmp=new Bitmap(w,h,PixelFormat.Format32bppArgb))
            using(var g=Graphics.FromImage(bmp)){
                output.WriteLine("file,t,left,top,w,h,x,y,token,sheet,header");
                for(int i=0;i<=steps;i++){
                    int ms=Math.Min(Duration,i*8);
                    Position(ms);
                    string file="p"+i.ToString("D4")+".jpg";
                    await CaptureStep(hwnd,bmp,g,Path.Combine(dir,file));
                    Rect b=surface.Shape.Rect;
                    Point p=GlyphCenter(glyph,root);
                    output.WriteLine(string.Format(CultureInfo.InvariantCulture,"{0},{1},{2:F2},{3:F2},{4:F2},{5:F2},{6:F2},{7:F2},{8:F3},{9:F3},{10:F3}",file,ms,b.Left,b.Top,b.Width,b.Height,p.X,p.Y,token.Opacity,sheet.Opacity,header.Opacity));
                    output.Flush();
                    CheckStep(token.IsVisible && token.Opacity>.999 && symbol.Opacity<.001,ms,"missing or duplicate loupe");
                    double u=Math.Min(1,ms/334.0);
                    var expectedPoint=source+(targetIcon-source)*(u*u*(3-2*u));
                    CheckStep((p-expectedPoint).Length<.1,ms,"loupe diverged from path");
                    CheckStep((p.X-previous.X)*Math.Sign(targetIcon.X-source.X)>=-.001 &&
                              (p.Y-previous.Y)*Math.Sign(targetIcon.Y-source.Y)>=-.001,ms,"loupe reversed");
                    CheckStep(b.Contains(new Rect(p.X-12,p.Y-12,24,24)),ms,"loupe clipped");
                    if(b.Width<narrow){narrow=b.Width;tightest=ms;}
                    if(b.Width>prior.Width+.01)opening=true;
                    CheckStep(!opening || b.Width>=prior.Width-.01,ms,"second contraction");
                    CheckStep(ms<=152 || b.Height>=prior.Height-.01,ms,"height bounced");
                    CheckStep(sheet.Opacity>=opacity-.001,ms,"sheet faded backwards");
                    previous=p;prior=b;opacity=sheet.Opacity;
                }
                CheckStep(opening && tightest>=128 && tightest<=152 && narrow<origin.Width*.5,tightest,"pinch timing");
                CheckStep((prior.TopLeft-destination.TopLeft).Length<.1 && (prior.BottomRight-destination.BottomRight).Length<.1,Duration,"sheet geometry");
                FinishOpen(transition);
                await CaptureStep(hwnd,bmp,g,Path.Combine(dir,"handoff.jpg"));
                var end=GlyphCenter(symbol,root);
                CheckStep(!token.IsVisible && symbol.IsVisible && symbol.Opacity>.999 && sheet.IsHitTestVisible &&
                    sheet.Opacity>.999 && header.Opacity>.999,Duration,"incomplete handoff");
                CheckStep(device.Transform(end-previous).Length<=.5,Duration,"handoff >0.5 device pixel");
                foreach(double scale in new[]{1.0,1.25,1.5,1.75,2.0})
                    CheckStep((end-previous).Length*scale<=.5,Duration,"handoff >0.5 px at scale "+scale);
                File.WriteAllText(LogPath,string.Format(CultureInfo.InvariantCulture,"PASS {0}, pinch {1} ms, handoff {2:F3} px",
                    steps+1,tightest,device.Transform(end-previous).Length));
            }
        }catch(Exception e){File.WriteAllText(LogPath,e.ToString());Environment.ExitCode=1;}
        finally{host.Close();}
    }
}
