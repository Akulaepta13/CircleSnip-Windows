using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

static class PackageTest {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,uint message,int w,int l);
    delegate bool EnumChild(IntPtr h,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumChild callback,IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint id);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,System.Text.StringBuilder text,int max);
    [DllImport("user32.dll")]static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    static int Engine(int pid){
        using(var lookup=new ManagementObjectSearcher("SELECT ProcessId FROM Win32_Process WHERE Name='msedgewebview2.exe' AND ParentProcessId="+pid))
        using(var result=lookup.Get()){
            foreach(ManagementObject process in result)return Convert.ToInt32(process["ProcessId"]);
        }
        return 0;
    }
    static bool Running(int pid){
        try{using(var p=Process.GetProcessById(pid))return !p.HasExited;}
        catch(ArgumentException){return false;}
    }
    static string file;
    static Process[] Instances(){
        return Process.GetProcessesByName("ScreenPick").Where(p=>{
            try{return p.MainModule.FileName.Equals(file,StringComparison.OrdinalIgnoreCase);}
            catch(InvalidOperationException){return false;}
        }).ToArray();
    }
    static IntPtr Find(){
        IntPtr found=IntPtr.Zero;
        var ids=Instances().Select(p=>p.Id).ToArray();
        EnumWindows((h,d)=>{
            uint pid;GetWindowThreadProcessId(h,out pid);
            if(!ids.Contains((int)pid) || !IsWindowVisible(h))return true;
            var title=new System.Text.StringBuilder(160);
            GetWindowText(h,title,160);
            if(title.ToString()!="ScreenPick")return true;
            found=h;return false;
        },IntPtr.Zero);
        return found;
    }
    static readonly string folder=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string log=Path.Combine(folder,"package.log");
    static void Check(bool ok,string what){
        if(!ok)throw new Exception(what);
        File.AppendAllText(log,"PASS "+what+Environment.NewLine);
    }
    [STAThread] static void Main(string[] args){
        File.WriteAllText(log,"");
        if(args.Length<1 || Process.GetProcessesByName("ScreenPick").Length!=0){
            File.WriteAllText(log,"Need app path and no existing instance");Environment.ExitCode=1;return;
        }
        file=Path.GetFullPath(args[0]);
        var neutral=new Form{TopMost=true,WindowState=FormWindowState.Maximized,FormBorderStyle=FormBorderStyle.None,
            BackColor=Color.FromArgb(36,69,112),Text="ScreenPick • проверка пакета"};
        neutral.Shown+=async delegate {
            Process first=null;IntPtr hwnd=IntPtr.Zero;
            try{
                neutral.Activate();SetForegroundWindow(neutral.Handle);
                await Task.Delay(500);
                FixtureFocus.Activate(neutral.Handle);await Task.Delay(100);
                Check(GetForegroundWindow()==neutral.Handle,"neutral scene");
                neutral.TopMost=false;
                first=Process.Start(file);
                for(int i=0;i<100;++i){
                    await Task.Delay(60);first.Refresh();
                    if(first.HasExited || Find()!=IntPtr.Zero)break;
                }
                Check(!first.HasExited && Find()!=IntPtr.Zero,"portable exe opens overlay");
                hwnd=Find();
                await Task.Delay(350);
                Check(GetForegroundWindow()==hwnd,"foreground");
                var second=Process.Start(file);
                for(int i=0;i<80 && !second.HasExited;i++)await Task.Delay(50);
                Check(second.HasExited && second.ExitCode==0,"second process signals first");
                await Task.Delay(480);first.Refresh();
                Check(!first.HasExited && Find()==hwnd,"one overlay");
                Check(GetForegroundWindow()==hwnd,"active overlay before escape");
                keybd_event(27,0,0,UIntPtr.Zero);keybd_event(27,0,2,UIntPtr.Zero);
                await Task.Delay(1000);
                Check(Find()==IntPtr.Zero && !first.HasExited,"hidden");
                int initial;
                using(var session=Instances().Single(p=>p.Id!=first.Id))initial=session.Id;
                for(int i=1;i<=10;i++){
                    if(i==1 || i%3==0 || i==10){
                        var active=Instances();
                        File.AppendAllText(log,string.Format("{0}s count {1}, private {2} MiB, WS {3} MiB\n",i,active.Length,
                            active.Sum(p=>p.PrivateMemorySize64)>>20,active.Sum(p=>p.WorkingSet64)>>20));
                    }
                    if(i<10)await Task.Delay(1000);
                }
                Check(!first.HasExited && Instances().Length==1 && !Instances().Any(p=>p.Id==initial),"session unloaded");
                neutral.Activate();SetForegroundWindow(neutral.Handle);await Task.Delay(200);
                Check(GetForegroundWindow()==neutral.Handle && Control.ModifierKeys==Keys.None,"neutral before wake");
                var watch=Stopwatch.StartNew();
                foreach(byte k in new byte[]{91,16,84})keybd_event(k,0,0,UIntPtr.Zero);
                foreach(byte k in new byte[]{84,16,91})keybd_event(k,0,2,UIntPtr.Zero);
                await Task.Delay(150);
                neutral.BackColor=Color.FromArgb(158,36,36);neutral.Refresh();
                for(int i=0;i<250 && Find()==IntPtr.Zero;i++)await Task.Delay(6);
                hwnd=Find();
                Check(hwnd!=IntPtr.Zero,"T after idle "+watch.ElapsedMilliseconds+" ms");
                await Task.Delay(530);
                bool activeAgain=GetForegroundWindow()==hwnd;
                using(var pixel=new Bitmap(1,1)){
                    using(var g=Graphics.FromImage(pixel))g.CopyFromScreen(300,450,0,0,pixel.Size);
                    var color=pixel.GetPixel(0,0);
                    Check(color.B>color.R+22,"frozen before neutral scene changed at 150 ms "+color);
                }
                Check(activeAgain,"resumed foreground");
                if(Array.IndexOf(args,"--google")>=0){
                    await Task.Delay(1300);
                    Check(!first.HasExited && Find()==hwnd && GetForegroundWindow()==hwnd,"OCR completed without losing session");
                    uint owner;
                    GetWindowThreadProcessId(hwnd,out owner);
                    int session=(int)owner;
                    Check(session!=0 && session!=first.Id && first.MainModule.FileName.Equals(file,StringComparison.OrdinalIgnoreCase),
                        "search session owns the verified overlay");
                    Check(Engine(session)==0,"no WebView before typing");
                    Check(GetForegroundWindow()==hwnd && Control.ModifierKeys==Keys.None,"first character");
                    keybd_event(65,0,0,UIntPtr.Zero);keybd_event(65,0,2,UIntPtr.Zero);
                    int engine=0;
                    for(int i=0;i<24 && engine==0;i++){
                        await Task.Delay(150);
                        engine=Engine(session);
                    }
                    Check(engine>0,"own WebView started");
                    Check(GetForegroundWindow()==hwnd && Control.ModifierKeys==Keys.None,"erase character");
                    keybd_event(8,0,0,UIntPtr.Zero);keybd_event(8,0,2,UIntPtr.Zero);
                    await Task.Delay(800);
                    Check(Engine(session)==engine,"same WebView after erase");
                    Check(GetForegroundWindow()==hwnd,"focus before close");
                    keybd_event(27,0,0,UIntPtr.Zero);keybd_event(27,0,2,UIntPtr.Zero);
                    for(int i=0;i<120 && (Running(session) || Running(engine));i++)await Task.Delay(100);
                    first.Refresh();
                    Check(!Running(session) && !Running(engine) && Instances().Length==1,
                        "search released, resident MiB "+(first.PrivateMemorySize64>>20));
                    neutral.Activate();await Task.Delay(250);
                    Check(GetForegroundWindow()==neutral.Handle && Control.ModifierKeys==Keys.None,"neutral after search");
                    foreach(byte k in new byte[]{91,16,83})keybd_event(k,0,0,UIntPtr.Zero);
                    foreach(byte k in new byte[]{83,16,91})keybd_event(k,0,2,UIntPtr.Zero);
                    for(int i=0;i<140 && Find()==IntPtr.Zero;i++)await Task.Delay(18);
                    hwnd=Find();
                    await Task.Delay(450);
                    Check(hwnd!=IntPtr.Zero && GetForegroundWindow()==hwnd,"S after released search");
                }
                Check(PostMessage(hwnd,0x10,0,0),"close via WM_CLOSE");
                for(int i=0;i<80 && !first.HasExited;i++)await Task.Delay(50);
                Check(first.HasExited && first.ExitCode==0,"orderly exit");
                File.AppendAllText(log,"ALL PASS");
            }catch(Exception e){File.AppendAllText(log,e.ToString());Environment.ExitCode=1;}
            finally{
                if(first!=null && !first.HasExited && hwnd!=IntPtr.Zero)PostMessage(hwnd,0x10,0,0);
                neutral.Close();
            }
        };
        Application.Run(neutral);
    }
}
