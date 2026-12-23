using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows.Interop;

sealed partial class Motion {
    static readonly string LogPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"scroll.log");
    string error;
    bool running;
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc,int x,int y);
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    static string Observe(Point at){
        IntPtr dc=GetDC(IntPtr.Zero);
        var watch=Stopwatch.StartNew();
        var seen=new List<double>();
        int samples=0,prev=-1;
        try{
            while(watch.ElapsedMilliseconds<2400 && FlushDesktop()==0){
                uint pixel=GetPixel(dc,(int)at.X,(int)at.Y);
                samples++;
                int r=(int)(pixel&255),g=(int)(pixel>>8&255),b=(int)(pixel>>16&255);
                if(Math.Abs(r+g-255)>2 || Math.Abs(b-91)>1 || Math.Abs(r-prev)<2)continue;
                prev=r;seen.Add(watch.Elapsed.TotalMilliseconds);
            }
        }finally{ReleaseDC(IntPtr.Zero,dc);}
        if(seen.Count<3)throw new Exception("Marker missing");
        var gaps=seen.Zip(seen.Skip(1),(a,b)=>b-a).OrderBy(t=>t).ToArray();
        return string.Format("samples {0}, changes {1}, observed/s {2:F1}, gap p95 {3:F1} ms, max {4:F1} ms",
            samples,seen.Count,gaps.Length*1000/(seen.Last()-seen.First()),gaps[(int)(gaps.Length*.95)],gaps.Last());
    }
    async void Inspect(){
        if(running)return;running=true;
        File.WriteAllText(LogPath,"");
        try{
            host.Topmost=true;host.Activate();
            var core=await Engine();
            var ready=new TaskCompletionSource<bool>();
            core.NavigationCompleted+=(s,e)=>ready.TrySetResult(e.IsSuccess);
            const string url="https://circlesnip.invalid/scroll";
            byte[] html=System.Text.Encoding.UTF8.GetBytes(@"<!doctype html><meta name='viewport' content='width=device-width'><style>
                body{margin:0;background:#192233;color:#e0ebff;font:17px Segoe UI}section{margin:12px;padding:20px;background:#25354b;border-radius:18px}
                div{position:fixed;top:0;left:0;width:90px;height:90px}</style>
                <div></div><main></main><script>
                document.querySelector('main').innerHTML='<section><b>CircleSnip</b><p>Motion · WebView2 · 123456789</p></section>'.repeat(300);
                window.count=0;window.gaps=[];let last;
                function go(t){if(last!==undefined)gaps.push(t-last);last=t;let v=50+(++count*13)%155;
                document.querySelector('div').style.background='rgb('+v+','+(255-v)+',91)';
                scrollTo(0,4500+4250*Math.sin(t/910)); requestAnimationFrame(go)}requestAnimationFrame(go)</script>");
            core.AddWebResourceRequestedFilter(url,Microsoft.Web.WebView2.Core.CoreWebView2WebResourceContext.Document);
            core.WebResourceRequested+=(s,e)=>{
                if(e.Request.Uri==url)e.Response=core.Environment.CreateWebResourceResponse(new MemoryStream(html),200,"OK","Content-Type: text/html; charset=utf-8");
            };
            await Search(url,null);
            if(await Task.WhenAny(ready.Task,Task.Delay(4000))!=ready.Task || !ready.Task.Result)throw new Exception("Local navigation");
            if(!ready.Task.Result)throw new Exception("Navigation failed");
            await Task.Delay(900);
            if(!sheet.IsHitTestVisible || exposure<1 || !web.IsVisible || curtain.IsRunning || !browserClip.HasValue ||
                browserClip.Value.Height<page.RenderSize.Height-1)throw new Exception("incomplete page reveal");
            File.AppendAllText(LogPath,web.GetType().Name+Environment.NewLine);
            for(int i=0;i<3;i++){
                var point=page.PointToScreen(new Point(35,35));
                var start=await core.ExecuteScriptAsync("window.gaps.length=0;window.count");
                string report=await Task.Run(()=>Observe(point));
                var finish=await core.ExecuteScriptAsync("window.count");
                var gaps=await core.ExecuteScriptAsync("(()=>{const a=window.gaps.slice().sort((a,b)=>a-b);return [a[Math.floor(.95*a.length)],a[a.length-1]].map(v=>v.toFixed(1)).join('/');})()");
                File.AppendAllText(LogPath,report+" browser ticks "+(int.Parse(finish)-int.Parse(start))+" rAF p95/max ms "+gaps.Trim('"')+Environment.NewLine);
            }
            if(error!=null || GetForegroundWindow()!=new WindowInteropHelper(host).Handle)throw new Exception("Focus");
            keybd_event(27,0,0,UIntPtr.Zero);keybd_event(27,0,2,UIntPtr.Zero);
            await Task.Delay(300);
            if(showing || !dock.IsHitTestVisible || web.IsVisible || curtain.IsRunning || sheet.Opacity>.01)
                throw new Exception("Escape did not restore overlay");
            File.AppendAllText(LogPath,"PASS Escape");
        }catch(Exception ex){File.AppendAllText(LogPath,ex.ToString());Environment.ExitCode=1;}
        finally{host.Close();}
    }
}
