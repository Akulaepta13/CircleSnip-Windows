using System;
using System.IO;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;

sealed partial class Motion {
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Pos bounds);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);
    [StructLayout(LayoutKind.Sequential)] struct Pos { public int l,t,r,b; }
    static readonly string LogPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"qa.txt");
    static readonly string Film=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fresh");
    Stopwatch timeline;
    long primeStarted=-1,queryStarted=-1,paintDetected=-1;
    string error;
    bool recording;

    void TestBackdrop(){
        host.Background=new System.Windows.Media.LinearGradientBrush(
            System.Windows.Media.Color.FromRgb(112,143,169),
            System.Windows.Media.Color.FromRgb(25,45,68),90);
    }

    sealed class RecordedFrame {
        public long ms;
        public Bitmap image;
    }

    // PrintWindow can synchronously ask the UI to paint. Never wait for this worker on the UI thread.
    static void Capture(IntPtr hwnd,Rectangle bounds,Stopwatch clock,BlockingCollection<RecordedFrame> frames,CancellationToken stop) {
        try {
            int width=Math.Min(970,bounds.Width);
            var crop=new Rectangle((bounds.Width-width)/2,0,width,bounds.Height);
            using(var bitmap=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppArgb))
            using(var graphics=Graphics.FromImage(bitmap)) {
                double next=0;
                while(!stop.IsCancellationRequested) {
                    var dc=graphics.GetHdc();
                    long t;
                    try {
                        if(!PrintWindow(hwnd,dc,2))throw new Exception("PrintWindow failed");
                        t=clock.ElapsedMilliseconds;
                    } finally { graphics.ReleaseHdc(dc); }
                    var image=bitmap.Clone(crop,PixelFormat.Format32bppRgb);
                    try {
                        frames.Add(new RecordedFrame {ms=t,image=image},stop);
                    } catch { image.Dispose();throw; }
                    next=Math.Max(next+1000.0/60,clock.Elapsed.TotalMilliseconds);
                    int delay=(int)(next-clock.Elapsed.TotalMilliseconds);
                    if(delay>0)stop.WaitHandle.WaitOne(delay);
                }
            }
        } catch(OperationCanceledException) { if(!stop.IsCancellationRequested)throw; }
        finally { frames.CompleteAdding(); }
    }

    static void Encode(BlockingCollection<RecordedFrame> frames,CancellationTokenSource stop) {
        try {
            var jpeg=Array.Find(ImageCodecInfo.GetImageEncoders(),codec=>codec.FormatID==ImageFormat.Jpeg.Guid);
            if(jpeg==null)throw new Exception("JPEG encoder unavailable");
            using(var quality=new EncoderParameters(1))
            using(var csv=new StreamWriter(Path.Combine(Film,"time.csv"))) {
                quality.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,92L);
                csv.WriteLine("file,t");
                int index=0;
                foreach(var frame in frames.GetConsumingEnumerable()) {
                    using(frame.image){
                        string file="p"+(index++).ToString("D4")+".jpg";
                        frame.image.Save(Path.Combine(Film,file),jpeg,quality);
                        csv.WriteLine(file+","+frame.ms);
                    }
                }
                if(index==0)throw new Exception("No frames captured");
            }
        } catch { stop.Cancel();throw; }
    }

    async void Inspect(){
        if(recording)return;
        recording=true;
        bool precise=timeBeginPeriod(1)==0;
        try {
            Directory.CreateDirectory(Film);
            File.WriteAllText(LogPath,"recording");
            var hwnd=new WindowInteropHelper(host).Handle;
            Pos p;
            if(!GetWindowRect(hwnd,out p) || p.r<=p.l || p.b<=p.t)throw new Exception("Bad window bounds");
            var bounds=new Rectangle(0,0,p.r-p.l,p.b-p.t);
            using(var frames=new BlockingCollection<RecordedFrame>(10))
            using(var stop=new CancellationTokenSource()) {
                EventHandler onClose=delegate {stop.Cancel();};
                host.Closed+=onClose;
                long first=-1,enter=-1,back=-1;
                var clock=Stopwatch.StartNew();
                timeline=clock;
                var capture=Task.Factory.StartNew(()=>Capture(hwnd,bounds,clock,frames,stop.Token),TaskCreationOptions.LongRunning);
                var encode=Task.Factory.StartNew(()=>Encode(frames,stop),TaskCreationOptions.LongRunning);
                Exception issue=null;
                try {
                    const string request="почему лёд скрипит";
                    await Task.Delay(600,stop.Token);
                    first=clock.ElapsedMilliseconds;
                    for(int n=1;n<=request.Length;n++){
                        if(n>1)await Task.Delay(Math.Max(1,(int)(first+104*(n-1)-clock.ElapsedMilliseconds)),stop.Token);
                        input.Text=request.Substring(0,n);
                        input.CaretIndex=n;
                    }
                    await Task.Delay(Math.Max(1,(int)(first+2110-clock.ElapsedMilliseconds)),stop.Token);
                    enter=clock.ElapsedMilliseconds;
                    Submit();
                    while(clock.ElapsedMilliseconds-enter<9000) {
                        await Task.Delay(40,stop.Token);
                        if(error!=null)throw new Exception(error);
                        if(capture.IsFaulted)break;
                        Uri uri;
                        if(showing && revealed && sheet.IsHitTestVisible && web!=null && web.CoreWebView2!=null &&
                           Uri.TryCreate(web.CoreWebView2.Source,UriKind.Absolute,out uri) &&
                           uri.Host=="www.google.com" && uri.AbsolutePath=="/search" &&
                           web.CoreWebView2.DocumentTitle.Contains("Google"))break;
                    }
                    if(clock.ElapsedMilliseconds-enter>=9000)throw new Exception("No search results");
                    if(primeStarted<first || primeStarted>=enter || queryStarted<enter)throw new Exception("Request order");
                    string timing=await web.CoreWebView2.ExecuteScriptAsync("(()=>{let n=performance.getEntriesByType('navigation')[0];let p=performance.getEntriesByName('first-contentful-paint')[0];return {transferBytes:n.transferSize,responseStart:n.responseStart,firstContentfulPaint:p?p.startTime:null,google:location.hostname==='www.google.com',search:location.pathname==='/search'}})()");
                    File.WriteAllText(Path.Combine(Film,"timing.json"),timing);
                    await Task.Delay(1400,stop.Token);
                    back=clock.ElapsedMilliseconds;
                    Escape();
                    await Task.Delay(900,stop.Token);
                    if(showing || pending || !dock.IsHitTestVisible)throw new Exception("Did not return to input");
                } catch(Exception ex){issue=ex;}
                    host.Closed-=onClose;
                    stop.Cancel();
                    try { await Task.WhenAll(capture,encode); }
                    finally {
                        RecordedFrame pendingFrame;
                        while(frames.TryTake(out pendingFrame))pendingFrame.image.Dispose();
                        File.WriteAllLines(Path.Combine(Film,"events.txt"),new[]{"first="+first,"home="+primeStarted,"enter="+enter,"search="+queryStarted,"paintDetected="+paintDetected,"return="+back});
                    }
                if(issue!=null)throw issue;
            }
            File.AppendAllText(LogPath," PASS");
        } catch(Exception e){File.AppendAllText(LogPath,e.ToString());Environment.ExitCode=1;}
        finally{if(precise)timeEndPeriod(1);if(!closed)host.Close();}
    }
}
