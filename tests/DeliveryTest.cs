// Interactive test. Owns the mouse briefly and puts synthetic images on the Windows clipboard.
// Build separately with /main:DeliveryTest. Optional --word uses a new hidden, unsaved Word document.
// --explorer runs just the drag to a new empty folder in File Explorer.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;
using Pixel=System.Drawing.Point;

internal static class DeliveryTest {
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Pixel pt);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,[Out]int[] box);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,System.Text.StringBuilder title,int max);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,uint msg,int w,int l);
    delegate bool EnumChild(IntPtr h,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumChild callback,IntPtr data);
    [DllImport("user32.dll")] static extern void mouse_event(int flags,int x,int y,int data,int extra);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();

    static Window fixture;
    static int clicks;
    static readonly Stopwatch time=Stopwatch.StartNew();
    static void Check(bool ok,string label){
        if(!ok)throw new Exception(label);
        Console.WriteLine("{0} PASS {1}",time.ElapsedMilliseconds,label);
    }
    static async Task Until(Func<bool> test,string label,int timeout=5500){
        long start=time.ElapsedMilliseconds;
        while(!test()){
            if(time.ElapsedMilliseconds-start>timeout)throw new TimeoutException(label);
            await Task.Delay(24);
        }
        Check(true,label);
    }
    static int Hold(string id){
        using(var ready=EventWaitHandle.OpenExisting(id+".ready"))
        using(var stop=EventWaitHandle.OpenExisting(id+".stop")){
            for(int n=0;n<30;n++){
                if(!OpenClipboard(IntPtr.Zero)){Thread.Sleep(20);continue;}
                try {ready.Set();return stop.WaitOne(7000)?0:2;}
                finally {CloseClipboard();}
            }
            return 3;
        }
    }
    static BitmapSource Frame(int index){
        int width=256+index;
        var pixels=new byte[width*144*4];
        for(int n=0;n<pixels.Length;n+=4){
            pixels[n]=181;pixels[n+1]=(byte)(90+index*9);pixels[n+2]=(byte)(30+index*12);
        }
        var frame=BitmapSource.Create(width,144,96,96,PixelFormats.Bgr32,null,pixels,width*4);
        frame.Freeze();
        return frame;
    }
    static bool Match(BitmapSource image,int index){
        if(image==null || image.PixelWidth!=256+index || image.PixelHeight!=144)return false;
        var pixels=new byte[4];
        new FormatConvertedBitmap(image,PixelFormats.Bgr32,null,0).CopyPixels(new Int32Rect(0,0,1,1),pixels,4,0);
        return pixels[0]==181 && pixels[1]==90+index*9 && pixels[2]==30+index*12;
    }
    static Window Popup<T>() where T:FrameworkElement {
        return Application.Current.Windows.Cast<Window>().FirstOrDefault(w=>w.Title=="ScreenPick" && w.IsVisible && w.Content is T);
    }
    static Window EditorWindow(){
        return Application.Current.Windows.Cast<Window>().FirstOrDefault(w=>w.IsVisible && w.FindName("stage") is Canvas);
    }
    static IntPtr Handle(Window w){return new WindowInteropHelper(w).Handle;}
    static Pixel Center(Window w){
        var p=w.PointToScreen(new Point(w.ActualWidth*.5,w.ActualHeight*.5));
        return new Pixel((int)p.X,(int)p.Y);
    }
    static async Task Click(Window at,Window recipient){
        var p=Center(at);
        Forms.Cursor.Position=p;
        await Task.Delay(65);
        Check(WindowFromPoint(p)==Handle(recipient) && Forms.Cursor.Position==p && Forms.Control.MouseButtons==Forms.MouseButtons.None,
            "hit testing reaches "+recipient.Title);
        mouse_event(2,0,0,0,0);
        try {await Task.Delay(56);}
        finally {mouse_event(4,0,0,0,0);}
        await Task.Delay(110);
    }
    static IntPtr Flying(){
        IntPtr layer=IntPtr.Zero;
        int pid=Process.GetCurrentProcess().Id;
        EnumWindows((h,d)=>{
            int id;GetWindowThreadProcessId(h,out id);
            if(id!=pid || !IsWindowVisible(h) || (GetWindowLong(h,-16)&0x08000000)==0 ||
                (GetWindowLong(h,-20)&0x080800A8)!=0x080800A8)return true;
            layer=h;
            return false;
        },IntPtr.Zero);
        return layer;
    }
    static Rect SelectionBox(){
        var mid=Center(fixture);
        return new Rect(mid.X-256,mid.Y-144,512,288);
    }
    static async Task<Window> Capture(int i,bool quiet){
        uint seq=GetClipboardSequenceNumber();
        var from=SelectionBox();
        Shots.Save(Frame(i),false,quiet,from);
        var layer=Flying();
        if(Shots.Animate){
            var box=new int[4];
            Check(layer!=IntPtr.Zero && GetWindowRect(layer,box) && box[0]==from.X && box[1]==from.Y &&
                box[2]-box[0]==from.Width && box[3]-box[1]==from.Height,"starts at selection "+i);
            Check(GetForegroundWindow()==Handle(fixture) && WindowFromPoint(Center(fixture))==Handle(fixture),"flight never intercepts input");
            var clock=Stopwatch.StartNew();
            int positions=1;
            while(IsWindowVisible(layer) && clock.ElapsedMilliseconds<650){
                await Task.Delay(7);
                int x=box[0],y=box[1];
                if(GetWindowRect(layer,box) && (x!=box[0] || y!=box[1]))positions++;
            }
            Check(!IsWindowVisible(layer) && positions>1,"landed, observed positions "+positions+", ms "+clock.ElapsedMilliseconds);
        }else Check(layer==IntPtr.Zero,"no flight when disabled");
        await Until(()=>GetClipboardSequenceNumber()!=seq,"clipboard update "+i);
        await Task.Delay(80);
        Check(Match(Clipboard.GetImage(),i),"Bgr32 clipboard pixels "+i);
        var w=Popup<Canvas>();
        Check(w!=null && GetForegroundWindow()==Handle(fixture),"preview preserves focus "+i);
        return w;
    }
    static void Hide(Window w){
        IntPtr h=Handle(w);
        var p=Center(w);
        Check(Shots.Hide(),"preview hidden for next capture");
        DwmFlush();
        Check(!IsWindowVisible(h) && WindowFromPoint(p)==Handle(fixture) && Popup<Canvas>()==null,"underlying window exposed");
    }
    static async Task Series(){
        Shots.ClipboardOnly=true;
        Window w=null;
        for(int i=1;i<=4;i++){
            if(w!=null)Hide(w);
            Shots.Corner=i-1;
            w=await Capture(i,false);
            var corner=Center(w);var mid=Center(fixture);
            Check((corner.X<mid.X)==((Shots.Corner&1)!=0) && (corner.Y<mid.Y)==(Shots.Corner>=2),"thumbnail corner "+Shots.Corner);
            var stack=((Canvas)w.Content).Children.Cast<Border>().Reverse().ToList();
            Check(stack.Count==Math.Min(i,3) && stack.Select((b,j)=>
                Match((BitmapSource)((ImageBrush)((Border)b.Child).Background).ImageSource,i-j)).All(v=>v),
                "ordered images "+i+" count "+stack.Count);
        }
        Shots.Corner=0;
        await Until(()=>Popup<Canvas>()==null,"automatic fade and close");
        Shots.Animate=false;
        w=await Capture(5,true);
        Check(((Canvas)w.Content).Children.Cast<Border>().All(b=>!b.HasAnimatedProperties && b.RenderTransform.Value.IsIdentity),
            "disabled preview motion");
        Check(((Canvas)w.Content).Children.Count==1,"new series starts at one");
        int before=clicks;
        await Click(w,fixture);
        Check(clicks==before+1 && GetForegroundWindow()==Handle(fixture) && EditorWindow()==null && w.IsVisible,
            "quiet preview passes click without activation");
        Hide(w);
        Shots.Animate=true;
        w=await Capture(6,false);
        await Click(w,w);
        await Until(()=>EditorWindow()!=null && EditorWindow().IsActive,"interactive preview opens editor");
        var editor=EditorWindow();
        Check(((StackPanel)editor.FindName("gallery")).Children.Count==2,"editor shows both images");
        editor.Close();
        Forms.Cursor.Position=Center(fixture);
        fixture.Activate();
        Shots.Save(Frame(6),false,true,SelectionBox());
        var flight=Flying();
        Check(flight!=IntPtr.Zero && Shots.Hide() && !IsWindowVisible(flight) &&
            GetForegroundWindow()==Handle(fixture),"new capture cancels flight and preserves focus");
        await Until(()=>!Shots.Busy,"cancelled animation did not cancel delivery");
    }
    static async Task Retry(){
        Shots.ClipboardOnly=false;
        string name=@"Local\ScreenPick.Delivery."+Guid.NewGuid().ToString("N");
        uint seq=GetClipboardSequenceNumber();
        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,name+".ready"))
        using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,name+".stop"))
        using(var holder=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--hold "+name){
            CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,UseShellExecute=false})){
            try {
                await Until(()=>ready.WaitOne(0),"other process locked clipboard",1500);
                Shots.Save(Frame(7),false,false);
                await Until(()=>Shots.CanRetry && Popup<Border>()!=null,"copy failed and retry notice appeared");
                Check(seq==GetClipboardSequenceNumber(),"failed copy did not clear clipboard");
                string path=Directory.GetFiles(Shots.Folder,"*.png").Single();
                using(var f=File.OpenRead(path))Check(Match(BitmapFrame.Create(f),7),"disk save succeeds under clipboard lock");
            } finally {stop.Set();holder.WaitForExit(1000);}
            Check(holder.HasExited && holder.ExitCode==0,"clipboard released");
        }
        await Task.Delay(210);
        await Click(Popup<Border>(),Popup<Border>());
        await Until(()=>seq!=GetClipboardSequenceNumber() && !Shots.CanRetry,"retry via real notification click");
        await Task.Delay(160);
        Check(Match(Clipboard.GetImage(),7) && Directory.GetFiles(Shots.Folder,"*.png").Length==1,
            "retry delivered exact image without duplicate file");
        Shots.Hide();
    }
    static void PasteInWord(){
        var type=Type.GetTypeFromProgID("Word.Application");
        if(type==null || Process.GetProcessesByName("WINWORD").Length>0){
            Console.WriteLine("SKIP Word unavailable or already running");return;
        }
        dynamic word=Activator.CreateInstance(type);
        dynamic doc=null;
        if(word.Visible || word.Documents.Count!=0)throw new Exception("existing Word instance");
        try {
            doc=word.Documents.Add(Visible:false);
            Check(Match(Clipboard.GetImage(),7),"neutral clipboard before Word paste");
            doc.Range(0,0).Paste();
            Check(doc.InlineShapes.Count==1 || doc.Shapes.Count==1,"image pasted into a new unsaved Word document");
        } finally {
            if(doc!=null)doc.Close(0);
            if(!word.Visible && word.Documents.Count==0)word.Quit(0);
        }
    }
    static async Task ExplorerDrop(){
        string name="ScreenPick Drop "+Guid.NewGuid().ToString("N");
        string target=Directory.CreateDirectory(Path.Combine(Shots.Folder,name)).FullName;
        var existing=new HashSet<IntPtr>();
        EnumWindows((h,d)=>{existing.Add(h);return true;},IntPtr.Zero);
        IntPtr folder=IntPtr.Zero;
        string copy=null;
        Func<IntPtr,bool> ours=h=>{
            if(h==IntPtr.Zero || existing.Contains(h) || !IsWindowVisible(h))return false;
            var caption=new System.Text.StringBuilder(512);
            GetWindowText(h,caption,caption.Capacity);
            return caption.ToString().Contains(name);
        };
        try {
            using(var process=Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/n,\""+target+"\""))
                await Until(()=>ours(folder=GetForegroundWindow()),"new test folder foreground");
            await Task.Delay(530);
            int pid;uint thread=GetWindowThreadProcessId(folder,out pid);
            var rect=new int[4];
            Check(Process.GetProcessById(pid).ProcessName=="explorer" && GetWindowRect(folder,rect),"File Explorer window");
            var to=new Pixel(rect[0]+(rect[2]-rect[0])*6/10,rect[1]+(rect[3]-rect[1])*6/10);
            Func<bool> valid=()=>{
                int owner;
                return GetForegroundWindow()==folder && ours(folder) && Forms.Control.ModifierKeys==Forms.Keys.None &&
                    GetWindowThreadProcessId(WindowFromPoint(to),out owner)==thread && pid==owner;
            };
            Check(valid() && Directory.GetFileSystemEntries(target).Length==0,"empty drop target");
            Shots.Save(Frame(8),false,false);
            await Until(()=>Directory.GetFiles(Shots.Folder,"*.png").Length==1 && Popup<Canvas>()!=null,"saved source and thumbnail");
            await Task.Delay(290);
            string file=Directory.GetFiles(Shots.Folder,"*.png").Single();
            copy=Path.Combine(target,Path.GetFileName(file));
            var thumb=Popup<Canvas>();
            var from=Center(thumb);
            Forms.Cursor.Position=from;
            await Task.Delay(65);
            Check(valid() && WindowFromPoint(from)==Handle(thumb) && Forms.Cursor.Position==from &&
                Forms.Control.MouseButtons==Forms.MouseButtons.None,"drag reaches thumbnail");
            await Task.Run(delegate{
                mouse_event(2,0,0,0,0);
                try {
                    Thread.Sleep(88);
                    Forms.Cursor.Position=new Pixel(from.X-16,from.Y);
                    Thread.Sleep(100);
                    if(valid()){Forms.Cursor.Position=to;Thread.Sleep(360);}
                } finally {
                    if(!valid() || Forms.Cursor.Position!=to)Forms.Cursor.Position=from;
                    mouse_event(4,0,0,0,0);
                }
            });
            await Until(()=>File.Exists(copy) && new FileInfo(copy).Length==new FileInfo(file).Length,"Explorer copied PNG");
            Check(File.ReadAllBytes(file).SequenceEqual(File.ReadAllBytes(copy)),"original and drop are byte-identical");
            using(var input=File.OpenRead(copy))Check(Match(BitmapFrame.Create(input),8),"dropped image pixels");
        } finally {
            Shots.Hide();
            if(ours(folder)){
                PostMessage(folder,0x10,0,0);
                for(int i=0;i<50 && IsWindowVisible(folder);i++)Thread.Sleep(25);
                Check(!IsWindowVisible(folder),"closed test folder");
            }
            if(copy!=null && File.Exists(copy))File.Delete(copy);
            Directory.Delete(target);
        }
    }
    static async Task Run(bool word,bool explorer){
        var start=Forms.Cursor.Position;
        string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"delivery-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            Shots.Folder=dir;
            fixture=new Window{Title="DeliveryTest",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                WindowState=WindowState.Maximized,ShowInTaskbar=false,Background=Brushes.SteelBlue,
                Content=new TextBlock{Text="ScreenPick   ·   Проверка миниатюр",FontSize=26,Foreground=Brushes.White,
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
            fixture.PreviewMouseLeftButtonDown+=delegate{clicks++;};
            fixture.Show();fixture.Activate();
            await Task.Delay(260);
            Forms.Cursor.Position=Center(fixture);
            Shots.Origin=new Point(Forms.Cursor.Position.X,Forms.Cursor.Position.Y);
            if(explorer){await ExplorerDrop();return;}
            uint seq=GetClipboardSequenceNumber();
            Shots.Open(Frame(0));
            await Task.Delay(400);
            Check(EditorWindow()!=null && EditorWindow().IsActive,"local editor activated");
            EditorWindow().Close();
            await Task.Delay(160);
            Check(seq==GetClipboardSequenceNumber() && Directory.GetFiles(dir).Length==0,"local open and close does not export");
            fixture.Activate();
            await Series();
            Check(Directory.GetFiles(dir).Length==0,"clipboard-only series leaves no files");
            await Retry();
            if(word)PasteInWord();
        } finally {
            Shots.Hide();
            Forms.Cursor.Position=start;
            foreach(var file in Directory.GetFiles(dir,"ScreenPick *.png"))File.Delete(file);
            Directory.Delete(dir);
        }
    }
    [STAThread] static int Main(string[] args){
        if(args.Length==2 && args[0]=="--hold")return Hold(args[1]);
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        int result=1;
        app.Startup+=async delegate{
            try {await Run(args.Contains("--word"),args.Contains("--explorer"));result=0;Console.WriteLine("ALL PASS");}
            catch(Exception error){Console.WriteLine(error);}
            finally{app.Shutdown();}
        };
        app.Run();
        return result;
    }
}
