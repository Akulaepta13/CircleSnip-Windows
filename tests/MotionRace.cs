using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

partial class SnipTiming:Form {
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint p);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint p);
    static double Now { get { return Stopwatch.GetTimestamp()*1000.0/Stopwatch.Frequency; } }
    internal static double Elapsed { get { return Now-origin; } }
    static string dir=AppDomain.CurrentDomain.BaseDirectory,label,order,term;
    static StreamWriter log;
    IntPtr window;
    volatile bool stop;
    public static void Log(string msg){lock(log){log.WriteLine(msg);log.Flush();}}
    public static void Check(bool ok,string msg){if(!ok) throw new Exception(msg);}
    public static void Safe(){Check(alarm==null,alarm);Check(GetAsyncKeyState(27)>=0,"Esc");}
    async void Run(){
        window=Handle;
        var watch=new Thread(MonitorLoad){IsBackground=true};
        var draw=new Thread(DrawGame){IsBackground=true};
        timeBeginPeriod(1);origin=Now;
        if(order=="C")Log("# origin "+origin.ToString("F3"));
        try{
            watch.Start();Check(safe.WaitOne(3000),"GPU monitor");Safe();
            if(samples!=0){draw.Start();Check(drawing.WaitOne(4500),"draw timeout");Safe();}
            else AnimateFixture();
            for(int i=0;i<workers;i++)new Thread(Simulate){IsBackground=true}.Start(i);
            await Task.Delay(2050);
            if(order=="C")await Compare();
            else if(order[0]=='S'){
                using(var session=new Motion(false))foreach(char mode in order)await session.ShotTrial(window);
            }else foreach(char mode in order){
                Safe();
                using(var app=new Motion(mode!='E')){
                    app.primeHomeForTest=mode=='G' || mode=='R' || mode=='V';
                    app.Show();
                    await app.Trial(term,mode);
                }
                Activate();
                await Task.Delay(350);
            }
            Safe();Log("# PASS");
        }catch(Exception e){Log("# FAIL "+e);Environment.ExitCode=1;}
        finally{
            stop=true;
            if(draw.IsAlive)draw.Join(2800);
            if(watch.IsAlive)watch.Join(1000);
            timeEndPeriod(1);
            if(alarm!=null)Log("# alarm "+alarm);
            Close();
        }
    }
    [STAThread] static void Main(string[] args) {
        if(args.Length!=3 || !System.Text.RegularExpressions.Regex.IsMatch(args[0],"^[a-z0-9]{1,12}$") ||
           !System.Text.RegularExpressions.Regex.IsMatch(args[1],"^([FGE]{1,3}|S{1,3}|C|R|V)$")) return;
        CultureInfo.DefaultThreadCurrentCulture=CultureInfo.InvariantCulture;
        label=args[0];order=args[1];term=(args[2]=="wind" || (order=="R" || order=="V") && args[2]=="idle")?"почему свистит ветер":args[2]=="lake"?"как измеряют глубину озера":"фазы луны";
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        if(order!="C" && order!="R" && order!="V" || args[2]!="idle"){samples=12;workers=5;}
        using(log=new StreamWriter(Path.Combine(dir,label+".csv"))){
            Log(order=="C"?"# lab":order[0]=='S'?"invoke,ready,first_render,release,focus,render_count,max_gap,grab_start,grab_end,finish":"mode,type,key,init,ready,enter,navigate,dom,paint,open,done,engine_launches,layer,homepage,home_loaded,search_start,first_render,largest_gap,render_count,gap_after_enter");
            var f=new SnipTiming {TopMost=order=="C",FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,
                Bounds=Screen.PrimaryScreen.Bounds,ShowInTaskbar=false,Text="CircleSnip · Тест DirectX"};
            f.Shown+=delegate { f.Activate();f.Run(); };
            Application.Run(f);
        }
    }
}
sealed partial class Motion : IDisposable {
    public void Dispose(){ if(!closed)host.Close(); }
    public void Show(){host.Show();}
    double gapStart,openedAt,layerAt,homeAt,homeDone,searchAt,firstRender,prevRender,largestGap;
    int renderCount;
    internal bool primeHomeForTest {set{primeHome=value;}}
    void Frame(object sender,EventArgs args){
        double now=At;
        if(firstRender==0)firstRender=now;
        if(now-prevRender>largestGap){gapStart=prevRender;largestGap=now-prevRender;}
        prevRender=now;renderCount++;
    }
    int starts;
    double initAt,readyAt,navigateAt,revealAt;
    string failure;
    readonly TaskCompletionSource<bool> gone=new TaskCompletionSource<bool>();
    static double At {get{return SnipTiming.Elapsed;}}
    void TestState(){
        SnipTiming.Safe();
        SnipTiming.Check(!closed,"closed");
        SnipTiming.Check(failure==null,failure);
    }
    double restoredAt,grabStart,grabEnd;
    internal async Task ShotTrial(IntPtr scene){
        if(!desktop){desktop=true;InitGestures();}
        firstRender=largestGap=restoredAt=0;renderCount=0;
        Shots.ClipboardOnly=true;
        await Task.Delay(1100);TestState();
        SnipTiming.Check(GetForegroundWindow()==scene,"DirectX scene unavailable");
        double invoke=At;prevRender=invoke;
        System.Windows.Media.CompositionTarget.Rendering+=Frame;
        try{
            Capture();
            double ready=At;
            SnipTiming.Check(frozen!=null && previous==scene && !privateMode,"unexpected capture");
            await Task.Delay(100);
            dragging=true;photo=false;anchor=new System.Windows.Point(268,206);
            while(At<ready+520){
                double f=Clamp((At-ready-100)/420,1);
                pointer=View(new System.Windows.Point(268+1250*f,206+695*f));MarkDrag();
                await Task.Delay(4);
            }
            TestState();
            dragging=false;pointer=View(new System.Windows.Point(1518,901));MarkDrag();
            SnipTiming.Check(GetForegroundWindow()==new System.Windows.Interop.WindowInteropHelper(host).Handle,"focus changed");
            double release=At;
            FinishShot(false,pointer);
            while(GetForegroundWindow()!=scene && At-release<1000)await Task.Delay(1);
            double finish=At,focus=restoredAt>0?restoredAt:finish;
            SnipTiming.Check(GetForegroundWindow()==scene && boot==null && !host.IsVisible,"return to scene");
            SnipTiming.Log(string.Format("{0:F3},{1:F3},{2:F3},{3:F3},{4:F3},{5},{6:F3},{7:F3},{8:F3},{9:F3}",invoke,ready,firstRender,release,focus,renderCount,largestGap,grabStart,grabEnd,finish));
        }finally{System.Windows.Media.CompositionTarget.Rendering-=Frame;}
        await Task.Delay(540);Shots.Hide();TestState();
    }
    [DllImport("user32.dll")] static extern void mouse_event(uint flags,int x,int y,int delta,UIntPtr extra);
    // Separately sample the actual viewport. A busy page can miss rAF while Chromium still scrolls.
    static void DetectMotion(IntPtr hwnd,System.Drawing.Point center){
        var strip=new System.Drawing.Rectangle(center.X-164,center.Y-225,96,300);
        var a=new int[strip.Width*strip.Height];
        var b=new int[a.Length];
        var gaps=new List<double>();
        int samples=0;
        double last=0,start=At,previous=0,biggest=0;
        using(var frame=new Dib(strip.Width,strip.Height)){
            while(At-start<2350 && FlushDesktop()==0){
                if(GetForegroundWindow()!=hwnd || RootOf(SurfaceAt(center),2)!=hwnd)return;
                frame.Copy(strip);
                double now=At;
                Marshal.Copy(frame.Data,b,0,b.Length);
                if(samples++>0)biggest=Math.Max(biggest,now-previous);
                previous=now;
                int changed=0;
                for(int i=0;i<b.Length;i+=3)if(a[i]!=b[i] && ++changed>=40)break;
                if(changed<40)continue;
                if(last>0)gaps.Add(now-last);
                if(samples>1)last=now;
                var tmp=a;a=b;b=tmp;
            }
        }
        SnipTiming.Check(gaps.Count>20,"viewport did not move");
        gaps.Sort();
        SnipTiming.Log(string.Format("# visible samples {0}, max sample interval {1:F1}, changes {2}, p95 {3:F1}, max {4:F1}",
            samples,biggest,gaps.Count+1,gaps[(int)(.95*gaps.Count)],gaps[gaps.Count-1]));
    }
    async Task ScrollResults(bool visible){
        var core=web.CoreWebView2;
        var hwnd=new System.Windows.Interop.WindowInteropHelper(host).Handle;
        var old=Cursor.Position;
        var p=web.PointToScreen(new System.Windows.Point(web.ActualWidth*.6,web.ActualHeight*.62));
        var center=new System.Drawing.Point((int)p.X,(int)p.Y);
        const string start=@"(()=>{const d=document.scrollingElement;if(!d || d.scrollHeight-innerHeight<900 || !document.querySelector('a[href]'))return false;
            const m=window.__snip={last:0,g:[],s:[],y:scrollY,start:scrollY,top:scrollY,tasks:0,worst:0,script:0,layout:0};
            if(PerformanceObserver.supportedEntryTypes.includes('long-animation-frame')){
              m.obs=new PerformanceObserver(list=>{for(const f of list.getEntries()){
                m.tasks++;if(f.duration<=m.worst)continue;
                m.worst=Math.round(f.duration);
                m.script=Math.round(f.scripts.reduce((n,s)=>n+s.duration,0));
                m.layout=f.styleAndLayoutStart?Math.round(f.startTime+f.duration-f.styleAndLayoutStart):0;
              }});
              m.obs.observe({type:'long-animation-frame'});
            }
            function tick(t){if(window.__snip!==m)return;
              if(m.last && scrollY!==m.y){m.g.push(t-m.last);if(m.prev)m.s.push(t-m.prev);m.prev=t;m.top=Math.max(scrollY,m.top);}
              m.y=scrollY;m.last=t;requestAnimationFrame(tick);
            }requestAnimationFrame(tick);return true;})()";
        const string end=@"(()=>{const m=window.__snip;delete window.__snip;if(m.obs)m.obs.disconnect();
          const stats=a=>{a.sort((x,y)=>x-y);return [a.length,+a[Math.floor(.95*a.length)].toFixed(1),+a[a.length-1].toFixed(1)]};
          return [Math.round(m.start),Math.round(m.top),Math.round(scrollY),...stats(m.g),...stats(m.s),m.tasks,m.worst,m.script,m.layout].join(',')})()";
        try{
            host.Activate();web.Focus();await Task.Delay(200);
            for(int i=0;i<3;i++){
                TestState();
                SnipTiming.Check(await core.ExecuteScriptAsync(start)=="true","results unavailable");
                double begin=At;
                Cursor.Position=center;
                await Task.Delay(90);
                var observation=visible?Task.Run(()=>DetectMotion(hwnd,center)):null;
                for(int j=0;j<28;j++){
                    TestState();
                    SnipTiming.Check(Cursor.Position==center && GetForegroundWindow()==hwnd && RootOf(SurfaceAt(center),2)==hwnd,"test window lost");
                    mouse_event(0x800,0,0,j<14?-120:120,UIntPtr.Zero);
                    await Task.Delay(75);
                }
                await Task.Delay(420);
                if(observation!=null)await observation;
                string row=(await core.ExecuteScriptAsync(end)).Trim('"');
                SnipTiming.Log(string.Format("# wheel {0:F1},{1:F1},",begin,At)+row);
                SnipTiming.Check(int.Parse(row.Split(',')[1])>350 && int.Parse(row.Split(',')[3])>=22,"page not moving");
            }
        }finally{if(Cursor.Position==center)Cursor.Position=old;}
    }
    internal async Task Trial(string term,char mode) {
        await Task.Delay(1200);TestState();
        SnipTiming.Check(boot==null && web==null,"unexpected init");
        double key=At;
        input.SelectedText="А";
        var first=boot;
        await Task.Delay(250); TestState();
        input.Clear();
        await Task.Delay(260); TestState();
        input.SelectedText=term.Length==0?"тест":term;
        await Task.Delay(400); TestState();
        if(term.Length==0) input.Clear();
        await Task.Delay(Math.Max(1,(int)(1200-(At-key)))); TestState();
        SnipTiming.Check(boot==first && starts==((preload.IsChecked==true)?1:0) && navigateAt==0,"wrong prewarm");
        double enter=At;
        prevRender=enter;
        System.Windows.Media.CompositionTarget.Rendering+=Frame;
        try{
            Submit();
            while(openedAt==0 && At-enter<8400) { await Task.Delay(8); TestState(); }
        }finally{System.Windows.Media.CompositionTarget.Rendering-=Frame;}
        SnipTiming.Check(openedAt>0,"no animation completion");double opened=openedAt;
        await Task.Delay(Math.Max(60,(int)(enter+2100-At))); TestState();
        while((revealAt==0 || layerAt==0) && At-enter<6500){await Task.Delay(50);TestState();}
        SnipTiming.Check(revealAt>0 && layerAt>0,"page missing");
        var core=web.CoreWebView2;
        var uri=new Uri(core.Source);
        bool google=uri.Host=="www.google.com" && (term.Length==0?uri.AbsolutePath=="/":uri.AbsolutePath=="/search");
        SnipTiming.Check(google && core.DocumentTitle.IndexOf("Google",StringComparison.InvariantCultureIgnoreCase)>=0,"landing page differs: "+uri.Host);
        double paint=-1;
        for(int i=0;i<4;i++){
            TestState();
            double a=At;
            string value=await core.ExecuteScriptAsync("(()=>{const p=performance.getEntriesByName('first-contentful-paint')[0];return p?p.startTime-performance.now():null})()");
            double delta;
            if(double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out delta)){paint=(a+At)*.5+delta;break;}
            await Task.Delay(120);
        }
        TestState();
        if(mode=='R' || mode=='V')await ScrollResults(mode=='V');
        var pid=core.BrowserProcessId;
        Escape();
        input.Clear();input.SelectedText="ещё";input.Clear();
        await Task.Delay(300);TestState();
        SnipTiming.Check(core==web.CoreWebView2 && web.CoreWebView2.BrowserProcessId==pid && starts==1 && !showing && !pending,"controller restarted");
        double end=At;
        string row=string.Format("{0},{1},{2:F3},{3:F3},{4:F3},{5:F3},{6:F3},{7:F3},{8:F3},{9:F3},{10:F3},{11}",(preload.IsChecked==true)?"first":"enter",term==""?"home":"search",key,initAt,readyAt,enter,navigateAt,revealAt,paint,opened,end,starts);
        host.Close();
        SnipTiming.Check(await Task.WhenAny(gone.Task,Task.Delay(5000))==gone.Task,"engine not closed");
        SnipTiming.Check((primeHome && homeAt>key && homeAt<enter || !primeHome && homeAt==0) && searchAt>=enter,"wrong request timing");
        if(primeHome)row=row.Replace("first,","google,");
        SnipTiming.Log(row+string.Format(",{0:F3},{1:F3},{2:F3},{3:F3},{4:F3},{5:F3},{6},{7:F3}",layerAt,homeAt,homeDone,searchAt,firstRender,largestGap,renderCount,gapStart-enter));
    }
}
