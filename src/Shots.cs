using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;
using Paths=System.Drawing.Drawing2D;
using Imaging=System.Drawing.Imaging;

internal static class Shots {
    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr wnd,int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr wnd,int index,int value);
    public static int Corner {get;set;}
    internal static int PreviewMs=3600;
    static string folder;
    public static string Folder {
        get {
            if(!string.IsNullOrWhiteSpace(folder))return folder;
            var id=new Guid("B7BEDE81-DF94-4682-A7D8-57A52620B86F");
            IntPtr path;
            if(SHGetKnownFolderPath(ref id,0x4000,IntPtr.Zero,out path)==0) {
                try {return folder=Marshal.PtrToStringUni(path);}
                finally {Marshal.FreeCoTaskMem(path);}
            }
            return folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures,
                Environment.SpecialFolderOption.DoNotVerify),"Screenshots");
        }
        set {folder=value;}
    }
    public static bool SaveCopy {get;set;}
    public static bool ClipboardOnly {get;set;}
    public static bool Animate=true;
    public static Point? Origin {get;set;}
    public static string SourceApp {get;set;}
    public static bool SortByApp {get;set;}

    internal static string Destination(string app){
        if(!SortByApp || string.IsNullOrWhiteSpace(app))return Folder;
        app=app.Substring(app.LastIndexOfAny(new[]{'\\','/'})+1).Trim();
        if(app.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))app=app.Substring(0,app.Length-4);
        foreach(char c in Path.GetInvalidFileNameChars())app=app.Replace(c,'_');
        if(app.Length>72)app=app.Substring(0,char.IsHighSurrogate(app[71])?71:72);
        app=app.Trim(' ','.');
        if(app.Length==0)return Folder;
        if(System.Text.RegularExpressions.Regex.IsMatch(app,@"^(?:CON|CONIN\$|CONOUT\$|PRN|AUX|NUL|(?:COM|LPT)[0-9¹²³]) *(?:\.|$)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant))app="_"+app;
        return Path.Combine(Folder,app);
    }

    internal sealed class Shot {
        public readonly BitmapSource Image;
        public readonly string App=SourceApp;
        public readonly Point? Release=Origin;
        public FileInfo File;
        public Task<FileInfo> Writing;
        public Task Pending=Task.FromResult(true);
        public Shot(BitmapSource image){ Image=image; }
    }
    internal static string Name(){
        return "CircleSnip "+DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss.fff")+".png";
    }
    internal static bool Current(FileInfo saved){
        if(saved==null)return false;
        var now=new FileInfo(saved.FullName);
        return now.Exists && (now.Attributes&FileAttributes.ReparsePoint)==0 &&
            now.Length==saved.Length && now.CreationTimeUtc==saved.CreationTimeUtc &&
            now.LastWriteTimeUtc==saved.LastWriteTimeUtc;
    }
    // A burst should not start a full-resolution PNG compressor on every CPU core.
    static readonly SemaphoreSlim encoderSlot=new SemaphoreSlim(1,1);
    internal static async Task<FileInfo> WriteAsync(BitmapSource image,string directory,FileInfo previous,string name){
        await encoderSlot.WaitAsync().ConfigureAwait(false);
        try {return await Task.Run(()=>Write(image,directory,previous,name)).ConfigureAwait(false);}
        finally {encoderSlot.Release();}
    }

    // Write next to the destination. Neither a failed encoder nor a full disk damages the original.
    internal static FileInfo Write(BitmapSource image,string directory,FileInfo previous,string explicitName){
        bool named=explicitName!=null;
        bool replace=!named && previous!=null && Current(previous);
        string target=named?explicitName:replace?previous.FullName:Path.Combine(directory,Name());
        if(!Path.IsPathRooted(target))throw new IOException("Выберите папку с полным путём.");
        directory=Path.GetDirectoryName(target);
        Directory.CreateDirectory(directory);
        var temp=Path.Combine(directory,"."+Guid.NewGuid().ToString("N")+".tmp");
        bool created=false;
        try {
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                encoder.Save(stream);
            }
            if(replace && Current(previous))File.Replace(temp,target,null);
            else {
                if(replace)target=Path.Combine(directory,Name());
                try {File.Move(temp,target);}
                catch(IOException){
                    if(named || !File.Exists(target))throw;
                    target=Path.Combine(directory,Path.GetFileNameWithoutExtension(Name())+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".png");
                    File.Move(temp,target);
                }
            }
            created=false;
            var info=new FileInfo(target);
            info.Refresh();
            return info;
        } finally {
            if(created)try {File.Delete(temp);} catch(IOException){} catch(UnauthorizedAccessException){}
        }
    }

    // Keep Win+V in capture order. A busy clipboard must not block input on the dispatcher.
    static readonly Queue<Action> copies=new Queue<Action>();
    static void CopyLoop(){
        for(;;){
            Action next;
            lock(copies){
                if(copies.Count==0)return;
                next=copies.Peek();
            }
            next();
            lock(copies){
                copies.Dequeue();
                if(copies.Count==0)return;
            }
        }
    }
    internal static Task Copy(BitmapSource image){
        var result=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock(copies){
            copies.Enqueue(delegate{
                try {
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    for(int n=0;n<4;n++){
                        try {Clipboard.SetImage(image);break;}
                        catch(ExternalException){
                            // WPF can already spend a full second retrying the same operation.
                            if(n==3 || clock.ElapsedMilliseconds>=350)throw;
                            Thread.Sleep(45*(n+1));
                        }
                    }
                    result.SetResult(true);
                } catch(Exception ex){result.SetException(ex);}
            });
            if(copies.Count==1){
                try {
                    var worker=new Thread(CopyLoop){IsBackground=true};
                    worker.SetApartmentState(ApartmentState.STA);
                    worker.Start();
                } catch {copies.Dequeue();throw;}
            }
        }
        return result.Task;
    }

    sealed class Failure {
        public Shot Shot;
        public BitmapSource Edited;
        public bool Disk,Clipboard,Quiet;
        public string Reason;
        public string Label {
            get {return Disk?(Clipboard?"Не сохранено и не скопировано":"Не удалось сохранить PNG"):"Не удалось скопировать";}
        }
    }
    static readonly List<Failure> failures=new List<Failure>();
    static Failure visibleIssue;
    public static bool CanRetry {get{return failures.Count>0;}}
    public static void Retry(){
        if(CanRetry)Retry(failures[0]);
    }
    static void Retry(Failure job){
        if(!failures.Remove(job))return;
        if(job==visibleIssue && notice!=null)notice.Close();
        job.Shot.Pending=Deliver(job);
    }
    internal static void Resolved(Shot shot,BitmapSource edited,bool disk){
        // Once the user redacts a shot a retry must never export its unedited pixels.
        for(int i=failures.Count-1;i>=0;i--){
            var item=failures[i];
            if(shot!=item.Shot)continue;
            if(disk || !item.Disk){
                failures.RemoveAt(i);
                if(item==visibleIssue && notice!=null)notice.Close();
            } else {
                item.Edited=edited;
                item.Clipboard=false;
                if(item==visibleIssue)Notice(item);
            }
        }
    }
    static int delivering;
    internal static bool Busy {get{return delivering!=0 || CanRetry;}}
    static async Task Deliver(Failure job){
        delivering++;
        try{await DeliverImage(job);}
        finally{delivering--;}
    }
    static async Task DeliverImage(Failure job){
        var shot=job.Shot;
        var image=job.Edited??shot.Image;
        if(job.Disk) {
            try {shot.Writing=WriteAsync(image,Destination(shot.App),null,null);}
            catch(Exception ex){job.Reason=ex.Message;}
        }
        if(job.Clipboard){
            try {await Copy(image);job.Clipboard=false;}
            catch(Exception ex){job.Reason=ex.Message;}
        }
        if(shot.Writing!=null){
            try {shot.File=await shot.Writing;job.Disk=false;}
            catch(Exception ex){job.Reason=ex.Message;}
            finally {shot.Writing=null;}
        }
        if(!job.Disk && !job.Clipboard)return;
        failures.Add(job);
        Notice(job);
    }
    public static void Save(BitmapSource frozen,bool edit,bool quiet,Rect? selection=null){
        var shot=new Shot(frozen);
        shot.Pending=Deliver(new Failure{ Shot=shot,Disk=!ClipboardOnly,Clipboard=true,Quiet=quiet });
        if(edit)new Editor(new[]{shot}).Show();
        else if(PreviewMs>0)ShowThumb(shot,quiet,selection);
        else Clear();
    }
    public static void Open(BitmapSource frozen){new Editor(new[]{new Shot(frozen)}).Show();}

    static readonly List<Shot> series=new List<Shot>();
    static Window preview,notice;
    static DispatcherTimer life;
    public static bool Hide(){
        bool visible=preview!=null || notice!=null;
        if(preview!=null){preview.Close();preview=null;}
        if(life!=null && !life.IsEnabled)life.Start();
        if(notice!=null){notice.Close();notice=null;}
        // Keep the series until its timer expires even when hidden for the next capture.
        return visible;
    }
    static void Clear(){
        if(life!=null){life.Stop();life=null;}
        if(preview!=null){preview.Close();preview=null;}
        series.Clear();
    }
    internal static DoubleAnimation Arrive(double start,double end,int ms){
        return new DoubleAnimation(start,end,TimeSpan.FromMilliseconds(ms)){
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},
            FillBehavior=FillBehavior.Stop};
    }
    // Fly the actual crop in a click-through layer. Its backing store covers just the
    // crop, never the empty stretch of desktop between the selection and its corner.
    sealed class Flight : Forms.NativeWindow,IDisposable {
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,int[] info,int usage,out IntPtr bits,IntPtr section,int offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc,int mode);
        [DllImport("gdi32.dll")] static extern int StretchDIBits(IntPtr dc,int x,int y,int w,int h,int sx,int sy,int sw,int sh,IntPtr data,int[] info,int color,int op);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr wnd,int mode);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr wnd,IntPtr target,ref Drawing.Point at,
            ref Drawing.Size size,IntPtr dc,ref Drawing.Point source,int key,ref int blend,int flags);

        readonly Window owner;
        readonly Rect from,to;
        readonly double scale;
        readonly System.Diagnostics.Stopwatch clock=new System.Diagnostics.Stopwatch();
        IntPtr dc,dib,old,pixels;
        Drawing.Bitmap surface;
        Drawing.Graphics draw;
        int[] info;

        internal Flight(Window owner,Rect from,Rect to,double scale){
            this.owner=owner;this.from=from;this.to=to;this.scale=scale;
        }
        internal bool Start(BitmapSource image){
            try{
                int w=(int)Math.Ceiling(Math.Max(from.Width,to.Width)),h=(int)Math.Ceiling(Math.Max(from.Height,to.Height));
                dc=CreateCompatibleDC(IntPtr.Zero);
                IntPtr data;
                dib=CreateDIBSection(dc,new[]{40,w,-h,32<<16|1,0,0,0,0,0,0},0,out data,IntPtr.Zero,0);
                if(dc==IntPtr.Zero || dib==IntPtr.Zero || data==IntPtr.Zero)return false;
                old=SelectObject(dc,dib);
                if(old==IntPtr.Zero)return false;
                surface=new Drawing.Bitmap(w,h,w*4,Imaging.PixelFormat.Format32bppPArgb,data);
                draw=Drawing.Graphics.FromImage(surface);
                draw.SmoothingMode=Paths.SmoothingMode.AntiAlias;
                draw.PixelOffsetMode=Paths.PixelOffsetMode.Half;
                info=new[]{40,image.PixelWidth,-image.PixelHeight,32<<16|1,0,0,0,0,0,0};
                int length=checked(image.PixelWidth*image.PixelHeight*4);
                pixels=Marshal.AllocHGlobal(length);
                var source=image.Format==PixelFormats.Pbgra32?image:new FormatConvertedBitmap(image,PixelFormats.Pbgra32,null,0);
                source.CopyPixels(Int32Rect.Empty,pixels,length,image.PixelWidth*4);
                SetStretchBltMode(dc,3); // COLORONCOLOR preserves the premultiplied alpha channel.
                const int noActivate=0x08000000,layered=0x80000,toolWindow=0x80,transparent=0x20,topmost=8;
                CreateHandle(new Forms.CreateParams{Style=unchecked((int)0x88000000),
                    ExStyle=noActivate|layered|toolWindow|transparent|topmost});
                if(!Paint(0))return false;
                ShowWindow(Handle,4);
                owner.Closed+=Closed;
                CompositionTarget.Rendering+=Tick;
                clock.Start();
                return true;
            }catch(ExternalException){return false;}
            catch(InvalidOperationException){return false;}
            catch(ArgumentException){return false;}
            catch(OutOfMemoryException){return false;}
            finally{if(!clock.IsRunning)Dispose();}
        }
        internal const int Duration=225;
        void Tick(object sender,EventArgs e){
            if(!clock.IsRunning)return;
            double t=clock.Elapsed.TotalMilliseconds/Duration;
            try{if(t>=1 || !Paint(t))Dispose();}
            catch(ExternalException){Dispose();}
            catch(ArgumentException){Dispose();}
            catch(OutOfMemoryException){Dispose();}
        }
        bool Paint(double t){
            var r=FlightRect(from,to,t);
            int w=Math.Max(1,(int)Math.Round(r.Width)),h=Math.Max(1,(int)Math.Round(r.Height));
            var at=new Drawing.Point((int)Math.Round(r.X),(int)Math.Round(r.Y));
            var size=new Drawing.Size(w,h);
            var source=Drawing.Point.Empty;
            float d=(float)Math.Min(Math.Min(w,h),scale*25*Math.Min(1,t*2.3));
            if(StretchDIBits(dc,0,0,w,h,0,0,info[1],-info[2],pixels,info,0,0xcc0020)<=0 || !GdiFlush())return false;
            if(d>=1)using(var path=new Paths.GraphicsPath()){
                path.AddArc(0,0,d,d,180,90);
                path.AddArc(w-d,0,d,d,270,90);
                path.AddArc(w-d,h-d,d,d,0,90);
                path.AddArc(0,h-d,d,d,90,90);
                path.CloseFigure();
                draw.CompositingMode=Paths.CompositingMode.SourceCopy;
                using(var mask=(Paths.GraphicsPath)path.Clone()){
                    mask.AddRectangle(new Drawing.Rectangle(0,0,w,h));
                    draw.FillPath(Drawing.Brushes.Transparent,mask);
                }
                draw.CompositingMode=Paths.CompositingMode.SourceOver;
                using(var rim=new Drawing.Pen(Drawing.Color.FromArgb(170,215,233,255),(float)(2*scale)))
                    draw.DrawPath(rim,path);
            }
            draw.Flush();
            int opacity=(int)Math.Round(255*Math.Min(1,(1-t)*8));
            int blend=(1<<24)|(opacity<<16);
            return UpdateLayeredWindow(Handle,IntPtr.Zero,ref at,ref size,dc,ref source,0,ref blend,2);
        }
        void Closed(object sender,EventArgs e){Dispose();}
        public void Dispose(){
            clock.Stop();
            CompositionTarget.Rendering-=Tick;
            owner.Closed-=Closed;
            if(Handle!=IntPtr.Zero)DestroyHandle();
            if(pixels!=IntPtr.Zero)Marshal.FreeHGlobal(pixels);
            if(draw!=null)draw.Dispose();
            if(surface!=null)surface.Dispose();
            if(old!=IntPtr.Zero)SelectObject(dc,old);
            if(dib!=IntPtr.Zero)DeleteObject(dib);
            if(dc!=IntPtr.Zero)DeleteDC(dc);
            old=dib=dc=pixels=IntPtr.Zero;
        }
    }
    static Rect FlightRect(Rect from,Rect to,double t){
        var start=new Point(from.X+from.Width*.5,from.Y+from.Height*.5);
        var end=new Point(to.X+to.Width*.5,to.Y+to.Height*.5);
        double rest=1-t,tail=rest*rest*rest*rest;
        double travel=1-tail*(1+3.5*t);
        double bend=Math.Min(.15,64/Math.Max(1,Math.Abs(end.Y-start.Y)));
        double vertical=travel*(1-4*bend*(1-travel));
        Point center=new Point(start.X+(end.X-start.X)*travel,start.Y+(end.Y-start.Y)*vertical);
        // Shrink before travelling. Tiny selections wait to grow until clear of the screen edge.
        double shrink=tail*(1+t),grow=1-vertical;
        double w=to.Width+(from.Width-to.Width)*(from.Width>to.Width?shrink:grow);
        double h=to.Height+(from.Height-to.Height)*(from.Height>to.Height?shrink:grow);
        return new Rect(center.X-w*.5,center.Y-h*.5,w,h);
    }
    static void EnterCards(Canvas cards,bool flying){
        for(int i=0;i<cards.Children.Count;i++){
            int depth=cards.Children.Count-1-i;
            var card=(Border)cards.Children[i];
            var scale=new ScaleTransform();
            var move=new TranslateTransform();
            card.RenderTransform=new TransformGroup{Children={scale,move}};
            if(depth>0){
                // The former front image moves down exactly one visible step.
                card.RenderTransformOrigin=new Point(.5,0);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,Arrive(1+10/card.Width,1,155));
                move.BeginAnimation(TranslateTransform.YProperty,Arrive(-7,0,155));
                card.BeginAnimation(UIElement.OpacityProperty,Arrive(card.Opacity+.18,card.Opacity,155));
                continue;
            }
            card.RenderTransformOrigin=new Point(.5,.5);
            var settle=Arrive(flying?.98:.91,1,flying?68:155);
            var fade=Arrive(0,1,flying?42:125);
            if(flying){
                settle.BeginTime=fade.BeginTime=TimeSpan.FromMilliseconds(Flight.Duration-42);
                fade.FillBehavior=FillBehavior.HoldEnd;
            }else card.Opacity=1;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,settle);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,settle);
            card.BeginAnimation(UIElement.OpacityProperty,fade);
        }
    }
    static Window Popup(FrameworkElement body,double w,double h,double offset,bool quiet,Point? release=null){
        var cursor=Forms.Cursor.Position;
        var origin=release??new Point(cursor.X,cursor.Y);
        var area=Forms.Screen.FromPoint(new System.Drawing.Point((int)origin.X,(int)origin.Y)).WorkingArea;
        double inset=Animate?17:0;
        body.Margin=new Thickness(inset);
        var window=new Window {Title="CircleSnip",ShowActivated=false,ShowInTaskbar=false,Topmost=true,
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,
            Background=Brushes.Transparent,Content=body,Width=w+2*inset,Height=h+2*inset,Left=area.Left,Top=area.Top,
            IsHitTestVisible=!quiet,Focusable=false};
        var hwnd=new WindowInteropHelper(window).EnsureHandle();
        var scale=HwndSource.FromHwnd(hwnd).CompositionTarget.TransformFromDevice;
        window.Left=(Corner&1)==0?area.Right*scale.M11-w-22-inset:area.Left*scale.M11+22-inset;
        window.Top=Corner<2?area.Bottom*scale.M22-h-20-offset-inset:area.Top*scale.M22+20+offset-inset;
        if(Animate && !(body is Canvas)){
            var rise=new TranslateTransform();
            body.RenderTransform=rise;
            rise.BeginAnimation(TranslateTransform.YProperty,Arrive(9,0,160));
            body.BeginAnimation(UIElement.OpacityProperty,Arrive(0,1,130));
        }
        window.Show();
        SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x08000080|(quiet?0x20:0));
        return window;
    }
    internal static void Status(string title,string detail){
        if(notice!=null)return;
        var body=new Border{CornerRadius=new CornerRadius(16),Background=new SolidColorBrush(Color.FromRgb(22,32,51)),
            Child=new TextBlock{Foreground=Brushes.White,FontSize=14,Margin=new Thickness(16,12,16,12),
                TextTrimming=TextTrimming.CharacterEllipsis,Text=title+"\n"+detail},ToolTip=detail};
        var window=notice=Popup(body,368,68,0,false);
        window.Title=title;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(4)};
        window.Closed+=delegate{timer.Stop();if(window==notice)notice=null;};
        timer.Tick+=delegate{window.Close();};
        body.MouseLeftButtonUp+=delegate{window.Close();};
        timer.Start();
    }
    static void Notice(Failure issue){
        if(notice!=null)notice.Close();
        var body=new Border{CornerRadius=new CornerRadius(16),Background=new SolidColorBrush(Color.FromRgb(41,37,48)),
            Cursor=Cursors.Hand,ToolTip=issue.Reason,Child=new TextBlock{Foreground=Brushes.White,FontSize=14,
            Margin=new Thickness(16,12,16,12),Text=issue.Label+"\n"+(issue.Quiet?"Повтор доступен в настройках":"Нажмите, чтобы повторить")}};
        var window=notice=Popup(body,288,68,178,issue.Quiet);
        visibleIssue=issue;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(9)};
        window.Closed+=delegate{timer.Stop();if(window==notice){notice=null;visibleIssue=null;}};
        timer.Tick+=delegate{window.Close();};
        body.MouseLeftButtonUp+=delegate{window.Close();Retry(issue);};
        timer.Start();
    }
    static void ShowThumb(Shot shot,bool quiet,Rect? selection){
        if(preview!=null)preview.Close();
        if(life!=null)life.Stop();
        series.Insert(0,shot);
        if(series.Count>3)series.RemoveAt(3);
        var factor=Math.Min(232.0/shot.Image.PixelWidth,144.0/shot.Image.PixelHeight);
        var w=Math.Max(68,Math.Round(shot.Image.PixelWidth*factor));
        var h=Math.Max(54,Math.Round(shot.Image.PixelHeight*factor));
        var body=new Canvas{Cursor=Cursors.Hand};
        if(!quiet)body.ToolTip="Открыть в редакторе или перетащить";
        for(int i=series.Count-1;i>=0;i--){
            var fill=new ImageBrush(series[i].Image){Stretch=i==0?Stretch.Uniform:Stretch.UniformToFill};
            var border=new Border{Width=w-i*10,Height=h,CornerRadius=new CornerRadius(14),
                BorderThickness=new Thickness(1.5),BorderBrush=new SolidColorBrush(Color.FromArgb(172,216,226,247)),
                Background=new SolidColorBrush(Color.FromRgb(24,33,52)),Opacity=i==0 && Animate?0:1-.18*i,
                Child=new Border{Background=fill,CornerRadius=new CornerRadius(12.5)}};
            RenderOptions.SetBitmapScalingMode(border,BitmapScalingMode.LowQuality);
            Canvas.SetLeft(border,i*5);Canvas.SetTop(border,i*7);
            body.Children.Add(border);
        }
        var window=preview=Popup(body,w,h+14,0,quiet,shot.Release);
        if(Animate){
            bool flying=false;
            if(selection.HasValue && selection.Value.Width>=1 && selection.Value.Height>=1 && shot.Image.Format.BitsPerPixel==32){
                var center=body.PointToScreen(new Point(w*.5,h*.5));
                var screen=Forms.Screen.FromPoint(new Drawing.Point((int)center.X,(int)center.Y)).Bounds;
                var from=Rect.Intersect(selection.Value,new Rect(screen.Left,screen.Top,screen.Width,screen.Height));
                if(!from.IsEmpty && from.Width>=1 && from.Height>=1){
                    double dpi=PresentationSource.FromVisual(body).CompositionTarget.TransformToDevice.M11;
                    double ratio=Math.Min((w-3)/shot.Image.PixelWidth,(h-3)/shot.Image.PixelHeight)*dpi;
                    double tw=shot.Image.PixelWidth*ratio,th=shot.Image.PixelHeight*ratio;
                    var to=new Rect(center.X-tw*.5,center.Y-th*.5,tw,th);
                    flying=new Flight(window,from,to,dpi).Start(shot.Image);
                }
            }
            EnterCards(body,flying);
        }
        var timer=life=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(PreviewMs)};
        bool leaving=false;
        timer.Tick+=delegate{
            timer.Stop();
            if(window!=preview){if(timer==life)Clear();return;}
            if(!Animate){Clear();return;}
            leaving=true;
            var drift=new TranslateTransform();
            body.RenderTransform=drift;
            drift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,7,TimeSpan.FromMilliseconds(120)));
            var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(120));
            fade.Completed+=delegate{if(leaving && window==preview)Clear();};
            body.BeginAnimation(UIElement.OpacityProperty,fade);
        };
        timer.Start();
        if(quiet)return;
        Point anchor=new Point();
        body.MouseEnter+=delegate{
            timer.Stop();
            if(!leaving)return;
            leaving=false;
            var drift=(TranslateTransform)body.RenderTransform;
            drift.BeginAnimation(TranslateTransform.YProperty,Arrive(drift.Y,0,90));
            body.BeginAnimation(UIElement.OpacityProperty,Arrive(body.Opacity,1,90));
        };
        body.MouseLeave+=delegate{if(window==preview)timer.Start();};
        body.MouseRightButtonUp+=delegate{Clear();};
        body.MouseLeftButtonDown+=delegate(object sender, MouseButtonEventArgs e){
            anchor=e.GetPosition(body);body.CaptureMouse();
        };
        body.MouseLeftButtonUp+=delegate{
            if(!body.IsMouseCaptured)return;
            body.ReleaseMouseCapture();
            var group=series.ToArray();
            var from=body.PointToScreen(new Point(w*.5,h*.5));
            var editor=new Editor(group,from);
            Clear();
            editor.Show();
        };
        body.MouseMove+=async delegate(object sender,MouseEventArgs e){
            if(!body.IsMouseCaptured || (e.GetPosition(body)-anchor).Length<6)return;
            body.ReleaseMouseCapture();timer.Stop();
            try {
                var file=shot.File;
                if(shot.Writing!=null){
                    try {file=await shot.Writing;}
                    catch(Exception){file=null;} // Deliver handles the error. Image drag is still available.
                }
                if(window!=preview || Mouse.LeftButton!=MouseButtonState.Pressed)return;
                var data=new DataObject();
                if(Current(file))data.SetData(DataFormats.FileDrop,new[]{file.FullName});
                data.SetImage(shot.Image);
                DragDrop.DoDragDrop(body,data,DragDropEffects.Copy);
            } catch(Exception){body.ToolTip="Не удалось перетащить. Откройте снимок в редакторе.";}
            finally {if(window==preview)timer.Start();}
        };
    }
}
