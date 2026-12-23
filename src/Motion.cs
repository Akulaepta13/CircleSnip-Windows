using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

sealed partial class Motion {
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    const string Home="https://www.google.com/";
    readonly Window host;
    readonly Grid dock,page;
    readonly Border sheet,field,veil;
    readonly TextBox input;
    readonly CheckBox preload,animate;
    readonly TextBlock hint,title;
    readonly Button back;
    readonly Grid token;
    readonly Contour surface;
    bool loaded,primeHome=true,priming,homeReady,firstPage;
    ulong primeNav;
    string expected;
    double compact,expanded,panelWidth;
    WebView2 web;
    Task<CoreWebView2> boot;
    bool closed,pending,showing,wide;
    int serial;
    ulong nav;
    T Get<T>(string name) where T:class { return (T)host.FindName(name); }
    Button Btn(string name){return Get<Button>(name);}
    [STAThread] static void Main(string[] args) {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
#if !PREVIEW && !LOAD
        if(args.Length==1 && args[0]=="--check-updates"){
            if(DefaultCapture.Installed())Updates.CheckInBackground(settingsFile,updateCache);
            return;
        }
        using(var running=new System.Threading.Mutex(false,@"Local\Krusofiya.ScreenPick.Running"))
            RunDesktop(args);
        return;
#else
        var app=new Application();
#if PREVIEW
        try{
#endif
            var ui=new Motion(Array.IndexOf(args,"--enter")==-1);
            ui.primeHome=Array.IndexOf(args,"--engine")==-1;
#if RECORD
            ui.TestBackdrop();
#endif
            app.Run(ui.host);
#if PREVIEW
        }catch(Exception ex){File.WriteAllText(LogPath,ex.ToString());Environment.ExitCode=1;}
#endif
#endif
    }
    [StructLayout(LayoutKind.Sequential)] struct Margins { public int left,right,top,bottom; }
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margins margins);
    bool live;
    void LiveBackdrop(bool value){
        if(live==value)return;
        var window=new System.Windows.Interop.WindowInteropHelper(host).Handle;
        var target=System.Windows.Interop.HwndSource.FromHwnd(window).CompositionTarget;
        int width=value?-1:0;
        var margins=new Margins{left=width,right=width,top=width,bottom=width};
        if(DwmExtendFrameIntoClientArea(window,ref margins)!=0)return;
        live=value;
        target.BackgroundColor=value?Colors.Transparent:Colors.Black;
    }
    internal Motion(bool first) {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Motion.xaml"))
            host=(Window)XamlReader.Load(stream);
        var screen=System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).Bounds;
        host.Left=screen.Left;host.Top=screen.Top;
        var interop=new System.Windows.Interop.WindowInteropHelper(host);
        var composition=System.Windows.Interop.HwndSource.FromHwnd(interop.EnsureHandle());
        composition.CompositionTarget.BackgroundColor=Colors.Black;
#if PREVIEW || LOAD
        LiveBackdrop(true);
#endif
        var matrix=composition.CompositionTarget.TransformFromDevice;
        host.Left=screen.Left*matrix.M11;host.Top=screen.Top*matrix.M22;
        host.Width=screen.Width*matrix.M11;host.Height=screen.Height*matrix.M22;
        dock=Get<Grid>("dock");page=Get<Grid>("page");sheet=Get<Border>("sheet");
        field=Get<Border>("field");veil=Get<Border>("veil");
        input=Get<TextBox>("query");preload=new CheckBox();animate=new CheckBox();
        hint=Get<TextBlock>("hint");title=Get<TextBlock>("title");
        token=Get<Grid>("token");surface=new Contour((Brush)host.FindResource("Glass"),(LinearGradientBrush)host.FindResource("Spectrum"));
        Get<Grid>("light").Children.Add(surface);
        Get<Grid>("glow").Children.Add(edges);
        Get<Grid>("selectionLayer").Children.Add(selection);
        back=Btn("back");preload.IsChecked=first;
        animate.IsChecked=SystemParameters.ClientAreaAnimation;
        FitLayout();
        page.SizeChanged+=delegate {
            page.Clip=new RectangleGeometry(new Rect(0,0,page.ActualWidth,page.ActualHeight),22,22);
        };
        input.TextChanged+=delegate {
            bool any=input.Text.Length>0;
            hint.Visibility=any?Visibility.Hidden:Visibility.Visible;
            double end=any?expanded:compact;
            if(input.Text.Length>33)end=Math.Min(Math.Max(85,host.Width-432),expanded+Math.Min(168,Math.Ceiling((input.Text.Length-33)/10.0)*56));
            if(end!=target) {
                target=end;
                field.BeginAnimation(FrameworkElement.WidthProperty,Glide(field.ActualWidth>0?field.ActualWidth:compact,end,animate.IsChecked==true?198:1));
                field.Background.BeginAnimation(Brush.OpacityProperty,Glide(field.Background.Opacity,any?1:.04,animate.IsChecked==true?165:1));
            }
            if(any && !settingText && translationAddress!=null)ClearSelection();
            if(any && !showing && dock.Clip!=null)dock.Clip=null;
            if(any && !privateMode && !settingText && preload.IsChecked==true && boot==null) Prepare();
            if(any && !privateMode && !settingText && !live && desktop && host.IsVisible)
                host.Dispatcher.BeginInvoke(DispatcherPriority.Background,(Action)delegate{
                    if(!closed && host.IsVisible && !closingPanel && input.Text.Length!=0)LiveBackdrop(true);
                });
        };
        field.Background=new SolidColorBrush(Color.FromArgb(34,255,255,255)){Opacity=.04};
        target=compact;
        input.PreviewKeyDown+=delegate(object s,KeyEventArgs e) {
            if(e.Key==Key.Enter){e.Handled=true;if(!e.IsRepeat) Submit();}
        };
        host.PreviewKeyDown+=delegate(object s,KeyEventArgs e) {
            if(e.Key==Key.Escape){e.Handled=true;if(!e.IsRepeat) Escape();}
            if(showing && e.Key==Key.F5){if(revealed && web!=null && web.CoreWebView2!=null)web.Reload();e.Handled=true;}
        };
        host.Closed+=delegate {closed=true;serial++;StopFlow();edges.Stop();selection.Clear();if(web!=null)web.Dispose();};
        host.ContentRendered+=delegate {if(!desktop){EnterBar();input.Focus();}};
        Btn("whole").Click+=async delegate{
            if(frozen==null || showing || privateMode){if(privateMode)Notice("Локальный режим");return;}
            SelectMode("lens");
            photo=forced=true;region=new Rect(0,0,frozen.PixelWidth,frozen.PixelHeight);
            DrawFrame();await SendRegion(false);
        };
        string[] tools={"frame","video","lens","type","translate"};
        Btn("frame").Tag="active";
        foreach(string name in tools) {
            Btn(name).Click+=delegate {
                if(name=="video" && Recording){StopRecording();return;}
                SelectMode(name);
                input.Focus();
            };
        }
        Get<FrameworkElement>("loupe").MouseLeftButtonDown+=(s,e)=>{e.Handled=true;Submit();};
        Btn("retry").Click+=async delegate{
            if(!showing || privateMode || pending)return;
            Get<Border>("offline").Visibility=Visibility.Collapsed;
            var address=expected;var wasSide=side;
            restoring=true;Escape();restoring=false;side=wasSide;
            if(address==GoogleLens.Upload)await SendRegion(false);
            else await Search(address,null);
        };
        Btn("exit").Click+=delegate {CloseOverlay();};
        Btn("dismiss").Click+=delegate {Escape();};
        Btn("settings").Click+=delegate {OpenPrefs();};
        Btn("expand").Click+=delegate {wide=!wide;sheet.Width=wide?Math.Min(host.Width-48,1080):panelWidth;};
        back.Click+=delegate {if(revealed && web!=null && web.CoreWebView2!=null && web.CoreWebView2.CanGoBack)web.GoBack();};
#if LOAD
        input.IsReadOnly=true;
        host.PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key!=Key.Escape)e.Handled=true;};
        host.PreviewMouseDown+=delegate(object s,MouseButtonEventArgs e){e.Handled=true;};
#else
        veil.MouseLeftButtonDown+=delegate {if(!desktop)Escape();};
#endif
        field.MouseLeftButtonDown+=delegate {input.Focus();};
#if PREVIEW
        host.ContentRendered+=delegate { Inspect(); };
#endif
    }
    void FitLayout(){
        double room=Math.Max(85,host.Width-432);
        compact=Math.Min(room,Math.Max(127,Math.Min(215,host.Width*.13)));
        expanded=Math.Min(room,Math.Max(200,Math.Min(380,host.Width*.26)));
        field.Width=target=compact;
        panelWidth=Math.Min(host.Width-36,Math.Max(560,Math.Min(680,(host.Height-40)*.66)));
        sheet.Width=panelWidth;sheet.Height=Math.Min(1100,host.Height-36);
        dock.Margin=new Thickness(0,Math.Max(15,Math.Min(46,host.Height*.038)),0,0);
    }
    double target;
    static DoubleAnimationUsingKeyFrames Glide(double from,double to,int ms,int delay=0){
        var a=new DoubleAnimationUsingKeyFrames{BeginTime=TimeSpan.FromMilliseconds(delay)};
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,TimeSpan.Zero));
        a.KeyFrames.Add(new SplineDoubleKeyFrame(to,TimeSpan.FromMilliseconds(ms),new KeySpline(.23,1,.32,1)));
        return a;
    }
    void EnterBar(bool returning=false,int elapsed=0){
        if(closed || showing)return;
        dock.IsHitTestVisible=true;
        var bar=Get<StackPanel>("tools");
        bar.BeginAnimation(UIElement.OpacityProperty,null);bar.Opacity=1;
        dock.Clip=null;
        double start=returning?dock.Opacity:.48;
        if(animate.IsChecked!=true)elapsed=0;
        Fade(dock,start,1,animate.IsChecked!=true?1:returning?194:146,returning?48:0);
        var move=(TranslateTransform)dock.RenderTransform;
        move.Y=0;move.BeginAnimation(TranslateTransform.YProperty,Glide(returning?-7:-14,0,animate.IsChecked==true?345:1));
        if(!returning && elapsed>0 && color)edges.Play(.86*intensity,elapsed);
        else if(!returning)Edges(.86);
        int delay=20;
        foreach(var part in new FrameworkElement[]{field,Get<StackPanel>("modes"),Get<StackPanel>("options")}){
            var offset=new TranslateTransform();
            part.RenderTransform=offset;
            part.BeginAnimation(UIElement.OpacityProperty,null);part.Opacity=1;
            if(animate.IsChecked!=true || returning)continue;
            offset.Y=5;
            offset.BeginAnimation(TranslateTransform.YProperty,Glide(5,0,215,delay));
            part.Opacity=0;part.BeginAnimation(UIElement.OpacityProperty,Ease(0,1,184,delay));
            delay+=40;
        }
        if(returning || animate.IsChecked!=true)return;
        var clip=new RectangleGeometry{RadiusX=32,RadiusY=32};
        dock.Clip=clip;
        double w=compact+410;
        var open=new RectAnimationUsingKeyFrames();
        open.KeyFrames.Add(new DiscreteRectKeyFrame(new Rect(w*.35,0,w*.30,57),TimeSpan.Zero));
        open.KeyFrames.Add(new SplineRectKeyFrame(new Rect(0,0,w,57),TimeSpan.FromMilliseconds(300),new KeySpline(.31,0,.45,1)));
        open.KeyFrames.Add(new SplineRectKeyFrame(new Rect(-32,-32,w+64,121),TimeSpan.FromMilliseconds(376),new KeySpline(.33,0,.67,1)));
        open.Completed+=delegate{if(dock.Clip==clip)dock.Clip=null;};
        clip.BeginAnimation(RectangleGeometry.RectProperty,open);
    }
    void QuietBar(bool quiet){
        if(showing || !dock.IsHitTestVisible)return;
        var y=(TranslateTransform)dock.RenderTransform;
        dock.BeginAnimation(UIElement.OpacityProperty,Glide(dock.Opacity,quiet?.32:1,animate.IsChecked==true?124:1));
        y.BeginAnimation(TranslateTransform.YProperty,Glide(y.Y,quiet?-6:0,animate.IsChecked==true?153:1));
    }
    void Escape(bool fresh=false){
        if(PrefsOpen){ClosePrefs();input.Focus();return;}
        if(!showing && !pending){CloseOverlay();return;}
        ++serial;
        StopCurtain();
        bool open=showing,stop=pending;
        bool move=animate.IsChecked==true && !fresh && !restoring && sheet.IsHitTestVisible;
        bool held=move && HoldPage();
        double dim=veil.Opacity;
        pending=showing=priming=homeReady=false;nav=primeNav=0;
        Get<Grid>("browserLayer").IsHitTestVisible=false;
        Get<Border>("offline").Visibility=Visibility.Collapsed;
        Btn("manual").Visibility=Visibility.Collapsed;
        ((TranslateTransform)Get<Border>("shine").RenderTransform).BeginAnimation(TranslateTransform.XProperty,null);
        input.IsReadOnly=false;
        ResetMotion();
        sheet.IsHitTestVisible=false;
        if(held)RetreatPage(side,serial);
        else if(move)Retract(side);
        else Fade(sheet,sheet.Opacity,0,animate.IsChecked==true && !fresh && !restoring?94:1);
        if(web!=null && web.CoreWebView2!=null){
            web.Focusable=false;
            web.CoreWebView2.IsMuted=true;
            if(stop)web.Stop();
            if(held)web.IsEnabled=false;
            else web.Visibility=Visibility.Hidden;
            if(web.CoreWebView2.Source!="about:blank") ClearPage(serial);
        }
        if(closingPanel)return;
        if(desktop)AfterSearch(fresh);
        if(open || !dock.IsHitTestVisible)EnterBar(true);
        veil.BeginAnimation(UIElement.OpacityProperty,Glide(dim,.19,animate.IsChecked==true?160:1));
        input.Focus();input.SelectAll();
    }
    static bool Http(string s){
        Uri uri;return Uri.TryCreate(s,UriKind.Absolute,out uri) && (uri.Scheme=="http" || uri.Scheme=="https");
    }
    static string Destination(string s){
        s=s.Trim();return s.Length==0?Home:Home+"search?q="+Uri.EscapeDataString(s);
    }
    int generation;
    Task<CoreWebView2> Engine(){return boot??(boot=Initialize(generation));}
    async void Prepare(){
        int id=serial;
        var attempt=Engine();
        try{
            var core=await attempt;
            if(translationAddress!=null || privateMode || !primeHome || closed || serial!=id || pending || showing || boot!=attempt)return;
            priming=true;
            core.IsMuted=true;
            core.Navigate(Home);
        }catch{if(!closed && !pending && !showing && boot==attempt) Reset();}
    }
    [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int x,int y,int right,int bottom,int width,int height);
    [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr handle,IntPtr rgn,bool redraw);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr gdi);
    Int32Rect? browserClip;
    int clipRadius;
    [DllImport("user32.dll",EntryPoint="WindowFromPoint")] static extern IntPtr SurfaceAt(System.Drawing.Point point);
    [DllImport("user32.dll",EntryPoint="GetAncestor")] static extern IntPtr RootOf(IntPtr hwnd,uint flags);
    double exposure;
    readonly System.Diagnostics.Stopwatch curtain=new System.Diagnostics.Stopwatch();
    bool ClipBrowser(Int32Rect box,int radius){
        if(web==null || web.Handle==IntPtr.Zero)return false;
        if(browserClip==box && clipRadius==radius)return true;
        IntPtr clip=CreateRoundRectRgn(box.X,box.Y,box.X+box.Width,box.Y+box.Height,radius,radius);
        if(clip==IntPtr.Zero)return false;
        if(SetWindowRgn(web.Handle,clip,true)==0){DeleteObject(clip);return false;}
        browserClip=box;clipRadius=radius;return true;
    }
    void StageWeb(){
        StopCurtain();
        exposure=0;
        web.IsEnabled=true;
        web.Visibility=ClipBrowser(new Int32Rect(),0)?Visibility.Visible:Visibility.Hidden;
    }
    void RoundWeb(){
        if(web==null || !web.IsVisible || !showing || !revealed)return;
        var scale=PresentationSource.FromVisual(host).CompositionTarget.TransformToDevice;
        var area=new Rect(0,0,web.ActualWidth,web.ActualHeight*exposure);
        // A child HWND does not inherit the WPF sheet clip or its opacity.
        if(sheet.Clip!=null){
            var frame=sheet.Clip.Bounds;
            var offset=page.TranslatePoint(new Point(),sheet);
            frame.Offset(-offset.X,-offset.Y);
            area.Intersect(frame);
        }
        if(area.IsEmpty || area.Width<1 || area.Height<1){ClipBrowser(new Int32Rect(),0);return;}
        var box=new Int32Rect((int)Math.Round(area.X*scale.M11),(int)Math.Round(area.Y*scale.M22),
            (int)Math.Round(area.Width*scale.M11)+1,(int)Math.Round(area.Height*scale.M22)+1);
        ClipBrowser(box,(int)Math.Round(44*scale.M11));
    }
    void ShowWeb(){
        if(!showing || !revealed || web==null || Get<Border>("offline").IsVisible)return;
        if(!sheet.IsHitTestVisible){
#if STEP
            return;
#else
            if(mainShape==null)return;
#endif
        }
        web.Visibility=Visibility.Visible;
        if(!curtain.IsRunning && exposure<1){
            if(animate.IsChecked==true)StartCurtain();
            else{exposure=1;RoundWeb();}
        }
        if(sheet.IsHitTestVisible){web.Focusable=true;web.Focus();}
    }
    void StartCurtain(){
        curtain.Restart();
        CompositionTarget.Rendering+=RevealPage;
    }
    void StopCurtain(){
        if(!curtain.IsRunning)return;
        CompositionTarget.Rendering-=RevealPage;
        curtain.Stop();
    }
    void RevealPage(object sender,EventArgs e){
        if(closed || web==null || !web.IsVisible || !revealed){StopCurtain();return;}
        if(!sheet.IsHitTestVisible && sheet.Opacity<.97){curtain.Restart();return;}
        exposure=Blend(curtain.Elapsed.TotalMilliseconds,0,134);
        RoundWeb();
        if(exposure>=1 && sheet.IsHitTestVisible)StopCurtain();
    }
    void Reset(){
        StopCurtain();browserClip=null;
        generation++;
        if(web!=null){Get<Grid>("browserLayer").Children.Remove(web);web.Dispose();web=null;}
        boot=null;preload.IsEnabled=true;
        priming=homeReady=false;primeNav=0;
    }
    async Task<CoreWebView2> Initialize(int stamp){
#if LOAD
        starts++;initAt=At;
#endif
        preload.IsEnabled=false;
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Krusofiya","CircleSnip",
#if PREVIEW || LOAD
        "LocalCheck"
#else
        "Google"
#endif
        );
        var opts=new CoreWebView2EnvironmentOptions{ ScrollBarStyle=CoreWebView2ScrollbarStyle.FluentOverlay };
        await Dispatcher.Yield(DispatcherPriority.Background);
        if(closed || stamp!=generation || privateMode)throw new OperationCanceledException();
        var env=await CoreWebView2Environment.CreateAsync(null,path,opts);
        if(closed || stamp!=generation || privateMode)throw new OperationCanceledException();
        var view=new WebView2{Visibility=Visibility.Hidden,DefaultBackgroundColor=System.Drawing.Color.FromArgb(34,35,41),Focusable=false};
        view.SizeChanged+=delegate{RoundWeb();};
        web=view;Get<Grid>("browserLayer").Children.Add(view);
        await view.EnsureCoreWebView2Async(env);
        if(closed || web!=view || stamp!=generation || privateMode)throw new OperationCanceledException();
        var core=view.CoreWebView2;
        StageWeb();
        var agent=core.Settings.UserAgent;
        if(agent.Contains(" Safari/") && !agent.Contains(" Mobile "))
            core.Settings.UserAgent=System.Text.RegularExpressions.Regex.Replace(agent,@"\(Windows [^)]+\)","(Linux; Android 10; K)")
                .Replace(" Safari/"," Mobile Safari/").Replace(" Edg/"," EdgA/");
        core.Settings.AreHostObjectsAllowed=false;
        core.Settings.IsWebMessageEnabled=false;
        core.Settings.AreDefaultContextMenusEnabled=false;
        core.Settings.IsPasswordAutosaveEnabled=false;
        core.Settings.IsGeneralAutofillEnabled=false;
        core.Settings.IsStatusBarEnabled=false;
        core.LaunchingExternalUriScheme+=(s,e)=>e.Cancel=true;
        core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
        core.NewWindowRequested+=(s,e)=>{
            e.Handled=true;
            if(!showing || !e.IsUserInitiated || !Http(e.Uri))return;
            string url=e.Uri;int id=serial;
            host.Dispatcher.BeginInvoke((Action)delegate { if(id==serial && showing && web==view)core.Navigate(url); });
        };
        core.NavigationStarting+=(s,e)=>{
            if(closed || web!=view){e.Cancel=true;return;}
            if(e.Uri=="about:blank"){e.Cancel=showing;return;}
            if(privateMode){e.Cancel=true;return;}
            if(!Http(e.Uri)){e.Cancel=true;return;}
            if(!showing){
                if(translationAddress!=null){
                    e.Cancel=!new Uri(e.Uri).Equals(new Uri(translationAddress));
                    return;
                }
                if(priming && e.Uri==Home && primeNav==0)primeNav=e.NavigationId;
                e.Cancel=!(priming && primeNav==e.NavigationId && e.Uri==Home);
#if RECORD && !STEP
                if(!e.Cancel)primeStarted=timeline.ElapsedMilliseconds;
#endif
#if LOAD
                if(e.Uri!=Home)failure="unexpected early navigation";
                if(!e.Cancel)homeAt=At;
#endif
                return;
            }
            if(pending){
                if(nav==0 && new Uri(e.Uri).Equals(new Uri(expected)))nav=e.NavigationId;
                e.Cancel=e.NavigationId!=nav || (expected==GoogleLens.Upload && !GoogleLens.Allowed(e.Uri));
#if RECORD && !STEP
                if(!e.Cancel && queryStarted<0)queryStarted=timeline.ElapsedMilliseconds;
#endif
#if LOAD
                if(!e.Cancel && searchAt==0)searchAt=At;
#endif
            }else if(e.NavigationId!=nav && !(expected==GoogleLens.Upload && !e.IsUserInitiated && GoogleLens.IsResult(e.Uri)))firstPage=false;
        };
        core.SourceChanged+=delegate {
            if(web!=view || !showing || !Http(core.Source))return;
            var u=new Uri(core.Source);
            title.Text=expected==GoogleLens.Upload && GoogleLens.IsResult(core.Source)?"Google Объектив":(u.Scheme=="https" && u.IdnHost=="www.google.com")?"Поиск":u.GetLeftPart(UriPartial.Authority);
        };
        core.HistoryChanged+=delegate{
            if(web!=view || !showing)return;
            bool hasBack=!firstPage && core.CanGoBack;
            back.Visibility=hasBack?Visibility.Visible:Visibility.Collapsed;
            Get<FrameworkElement>("symbol").Visibility=hasBack?Visibility.Collapsed:Visibility.Visible;
        };
        core.ContentLoading+=(s,e)=> {
            if(web==view && nav!=0 && e.NavigationId==nav && pending) PreviewContent(serial,e.NavigationId);
        };
        core.DOMContentLoaded+=(s,e)=>{if(web==view)Open(e.NavigationId);};
        core.NavigationCompleted+=(s,e)=>{
            if(closed || web!=view)return;
            if(e.NavigationId==primeNav && priming){
                homeReady=e.IsSuccess && core.Source==Home;
#if LOAD
                if(homeReady)homeDone=At;
#endif
                return;
            }
            if(e.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled){
                if(e.NavigationId==nav && showing && desktop && expected==GoogleLens.Upload &&
                   (!e.IsSuccess || e.HttpStatusCode==404 || e.HttpStatusCode>=500))
                    OfferManual();
                Open(e.NavigationId);
                if(!e.IsSuccess && e.NavigationId==nav && showing){
                    RevealWeb(serial);
                    web.Visibility=Visibility.Hidden;
                    Get<Border>("offline").Visibility=Visibility.Visible;
                    Btn("retry").Focus();
                }
            }
        };
        core.ProcessFailed+=(s,e)=>{
            if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited && !closed)
                host.Dispatcher.BeginInvoke((Action)delegate{if(!closed && web==view){Reset();if(pending||showing)Escape();}});
        };
#if LOAD
        readyAt=At;
        env.BrowserProcessExited+=delegate { gone.TrySetResult(true); };
#endif
        return core;
    }
    async void Submit(){
        await Search(Destination(input.Text),null);
    }
    async Task Search(string url,byte[] png){
        if(pending || showing || closed || closingPanel)return;
        if(privateMode){Notice("В локальном режиме сеть отключена");return;}
        CancelTranslation();
        if(desktop)BeforeSearch();
        int id=++serial;
        expected=url;
        bool reuse=expected==Home && homeReady;
        priming=false;nav=0;
        pending=firstPage=true;
        title.Text="Поиск";
        back.Visibility=Visibility.Collapsed;
        Get<FrameworkElement>("symbol").Visibility=Visibility.Visible;
        ClosePrefs();
        Gather(id);
        try{
            var core=await Engine();
            if(closed || serial!=id)return;
            StageWeb();
            core.IsMuted=false;
            nav=0;
#if LOAD
            navigateAt=At;
#endif
            if(reuse && core.Source==Home){
                nav=primeNav;Open(nav);RevealWeb(id);
            } else if(png!=null)GoogleLens.Post(core,png);
            else core.Navigate(expected);
        }catch(Exception e){
            if(closed || serial!=id)return;
            Reset();Escape();
#if PREVIEW
            error=e.ToString();
#elif LOAD
            failure=e.Message;
#else
            MessageBox.Show(host,e.Message,"Не удалось открыть Google");
#endif
        }
    }
    void Open(ulong id){
        if(id!=nav || nav==0 || !pending || closed || loaded)return;
        loaded=true;
        if(showing)pending=false;
#if LOAD
        revealAt=At;
#endif
        if(!checkingPaint && !revealed)PreviewContent(serial,id);
    }
}
