using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Input;
using System.Threading.Tasks;

sealed partial class Motion {
    static readonly string LogPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"native.log");
    string error;
    bool testStarted;
    static System.Drawing.Color Sample(){
        using(var point=new System.Drawing.Bitmap(1,1)){
            using(var g=System.Drawing.Graphics.FromImage(point))
                g.CopyFromScreen(150,330,0,0,point.Size);
            return point.GetPixel(0,0);
        }
    }
    static void Assert(bool ok,string what){
        if(!ok)throw new Exception(what);
        File.AppendAllText(LogPath,"PASS "+what+Environment.NewLine);
    }
    async void Inspect(){
        if(testStarted)return;
        testStarted=true;
        File.WriteAllText(LogPath,"");
        Window fixture=null;
        try{
            desktop=true;Setup();host.Hide();
            fixture=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                Background=new SolidColorBrush(Color.FromRgb(42,95,165)),WindowState=WindowState.Maximized,
                Title="CircleSnip • контрольный кадр",ShowInTaskbar=false};
            fixture.Content=new System.Windows.Controls.TextBlock{Text="CircleSnip",FontSize=56,Foreground=Brushes.White,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            fixture.Topmost=true;fixture.Show();fixture.Activate();
            var hwnd=new WindowInteropHelper(fixture).Handle;
            SetForegroundWindow(hwnd);
            await Task.Delay(220);
            FixtureFocus.Activate(hwnd);
            await Task.Delay(290);
            fixture.Topmost=false;
            Assert(GetForegroundWindow()==hwnd,"neutral foreground");
            Capture();
            await Task.Delay(550);
            Assert(keys.Active=="","no additional hotkey by default");
            Assert(previous==hwnd && host.IsVisible && frozen!=null && boot==null,"frozen desktop, no WebView");
            var data=new byte[4];
            frozen.CopyPixels(new Int32Rect(50,200,1,1),data,4,0);
            Assert(Math.Abs(data[0]-165)<=2 && Math.Abs(data[1]-95)<=2,"correct source pixels");
            Assert(frozen.PixelWidth==System.Windows.Forms.Screen.FromHandle(hwnd).Bounds.Width,"physical width");
            Assert(tips.Children.Count==0,"no tutorial strip");
            Assert(GetForegroundWindow()==new WindowInteropHelper(host).Handle,"overlay foreground");
            var stillPixel=Sample();
            fixture.Background=new SolidColorBrush(Color.FromRgb(201,111,43));
            await Task.Delay(180);
            Assert(Sample().ToArgb()==stillPixel.ToArgb(),"capture stays frozen");
            BeforeSearch();
            await Task.Delay(305);
            Assert(live && freeze.Opacity<.01,"search exposes the background");
            var red=Sample();
            fixture.Background=new SolidColorBrush(Color.FromRgb(42,95,165));
            await Task.Delay(180);
            var blue=Sample();
            Assert(red.R>blue.R+80 && blue.B>red.B+60 && red.R<201 && blue.B<165,"live dimmed background "+red+" "+blue);
            AfterSearch(false);
            await Task.Delay(300);
            Assert(!live && freeze.Opacity>.99,"opaque again after search");
            var first=frozen;
            Escape();await Task.Delay(160);
            Assert(host.IsVisible && dock.Opacity>0 && dock.Opacity<1,"panel fades on Escape");
            await Task.Delay(330);
            Assert(frozen==null && !host.IsVisible,"escape releases capture");
            fixture.Background=new SolidColorBrush(Color.FromRgb(33,74,102));fixture.Activate();
            await Task.Delay(430);Assert(GetForegroundWindow()==hwnd,"focus returned");
            Capture();
            await Task.Delay(360);
            frozen.CopyPixels(new Int32Rect(50,200,1,1),data,4,0);
            Assert(!object.ReferenceEquals(frozen,first) && Math.Abs(data[0]-102)<=2,"second capture is new");
            var timer=System.Diagnostics.Stopwatch.StartNew();
            int cycles=Array.IndexOf(Environment.GetCommandLineArgs(),"--endurance")>=0?360:12;
            for(int i=0;i<cycles;i++){
                Escape();await Task.Delay(490);
                Assert(GetForegroundWindow()==hwnd && !host.IsVisible && frozen==null && recognition==null,"released "+i);
                if((i+1)%30==0)using(var process=System.Diagnostics.Process.GetCurrentProcess()){
                    File.AppendAllText(LogPath,string.Format("cycle {0} private MiB {1} handles {2} managed MiB {3}",
                        i+1,process.PrivateMemorySize64>>20,process.HandleCount,GC.GetTotalMemory(false)>>20)+Environment.NewLine);
                }
                Capture();
                await Task.Delay(55);
                Assert(frozen!=null && host.IsVisible && !showing && boot==null,"fresh capture "+i);
            }
            File.AppendAllText(LogPath,cycles+" open-close cycles "+timer.ElapsedMilliseconds+" ms including delays"+Environment.NewLine);
            Escape();await Task.Delay(490);
            if(cycles>12){
                await Task.Delay(3000);
                using(var process=System.Diagnostics.Process.GetCurrentProcess())
                    File.AppendAllText(LogPath,"idle private MiB "+(process.PrivateMemorySize64>>20)+" working MiB "+(process.WorkingSet64>>20)+Environment.NewLine);
            }
            var pages=new System.Windows.Controls.StackPanel();
            foreach(string text in new[]{"Доброе утро","Синий круг"})
                pages.Children.Add(new System.Windows.Controls.Border{Height=fixture.ActualHeight,Background=Brushes.White,
                    Child=new System.Windows.Controls.TextBlock{Text=text,FontSize=68,Foreground=Brushes.Black,
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}});
            var scroll=new System.Windows.Controls.ScrollViewer{Content=pages};
            fixture.Content=scroll;fixture.Activate();await Task.Delay(310);
            Capture();words=await recognition;lang="ru";
            Assert(words.Any(w=>w.Text.Contains("утро")),"first page OCR");
            SelectMode("translate");
            scroll.ScrollToEnd();await Task.Delay(185);
            Assert(boot==null && translationAddress==null && words.Any(w=>w.Text.Contains("утро")),"no change behind frozen translation");
            Escape();await Task.Delay(490);Capture();words=await recognition;
            Assert(words.Any(w=>w.Text.Contains("круг")) && !words.Any(w=>w.Text.Contains("утро")),"fresh OCR after source scroll");
            var count=Application.Current.Windows.Count;
            region=new Rect(21,60,230,116);
            FinishShot(true);
            await Task.Delay(450);
            Assert(Application.Current.Windows.Count>count && !host.IsVisible,"Shift path opens editor");
            Assert(error==null && boot==null,"offline only");
            File.AppendAllText(LogPath,"ALL PASS");
        }catch(Exception e){File.AppendAllText(LogPath,e.ToString());Environment.ExitCode=1;}
        finally{

            if(keys!=null)keys.Dispose();
            foreach(Window w in Application.Current.Windows.Cast<Window>().ToArray())if(w!=host)w.Close();
            host.Close();
        }
    }
}
