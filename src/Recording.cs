using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

internal sealed class RegionVideo {
    volatile Process encoder;
    internal readonly Task<string> Finished;
    internal volatile bool Stopping;

    internal static bool Available(){
        try{return Encoder()!=null;}
        catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
    internal static string Encoder(){
        foreach(var home in new[]{Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"AppData","Local")}){
            if(!Path.IsPathRooted(home))continue;
            var package=Path.Combine(home,@"Microsoft\WinGet\Packages\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe");
            if(!Directory.Exists(package))continue;
            foreach(var build in Directory.GetDirectories(package,"ffmpeg-*")){
                var file=Path.Combine(build,"bin","ffmpeg.exe");
                if(File.Exists(file))return file;
            }
        }
        var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"FFmpeg\bin\ffmpeg.exe");
        if(Path.IsPathRooted(exe) && File.Exists(exe))return exe;
        throw new FileNotFoundException("Для записи нужен FFmpeg. Установка через winget install Gyan.FFmpeg");
    }

    internal static Drawing.Rectangle Area(Drawing.Rectangle screen,Rect selection){
        var area=Drawing.Rectangle.FromLTRB(screen.Left+(int)Math.Floor(selection.Left),screen.Top+(int)Math.Floor(selection.Top),
            screen.Left+(int)Math.Ceiling(selection.Right),screen.Top+(int)Math.Ceiling(selection.Bottom));
        if(area.Width<16 || area.Height<16 || !screen.Contains(area))throw new ArgumentException("Выдели область от 16 × 16 пикселей");
        return area;
    }
    internal static string Input(Drawing.Rectangle area,bool direct=false,int fps=30,bool cursor=true){
        string draw=cursor?"1":"0";
        if(direct)return "-f lavfi -i ddagrab=output_idx=0:offset_x="+area.X+":offset_y="+area.Y+
            ":video_size="+area.Width+"x"+area.Height+":framerate="+fps+":draw_mouse="+draw;
        return "-f gdigrab -framerate "+fps+" -draw_mouse "+draw+" -offset_x "+area.X+" -offset_y "+area.Y+" -video_size "+area.Width+"x"+area.Height+" -i desktop";
    }
    internal static Drawing.Rectangle Bar(Drawing.Rectangle work,Drawing.Rectangle area,int w,int h){
        if(area.Contains(work))return new Drawing.Rectangle(work.Left+12,work.Bottom-h-12,w,h);
        int x=Math.Max(work.Left+8,Math.Min(area.Left+(area.Width-w)/2,work.Right-w-8));
        int y=area.Top-h-10;
        if(y<work.Top){
            y=area.Bottom+10;
            if(y+h>work.Bottom){
                y=work.Top+8;
                if(area.Right+w+10<=work.Right)x=area.Right+10;
                else if(area.Left-w-10>=work.Left)x=area.Left-w-10;
            }
        }
        return new Drawing.Rectangle(x,y,w,h);
    }
    static Process Launch(string exe,Drawing.Rectangle area,bool direct,int fps,bool cursor){
#if RECORDING_TEST
        string source=direct?"-f lavfi -i missing_fixture_filter":"-re -f lavfi -i testsrc=size="+area.Width+"x"+area.Height+":rate="+fps;
#else
        string source=Input(area,direct,fps,cursor);
#endif
        // A pipe stops the encoder if the app exits. Short MP4 fragments keep earlier footage readable.
        var start=new ProcessStartInfo(exe,"-hide_banner -loglevel quiet -nostats -filter_threads 2 "+source+
            " -an -vf "+(direct?"hwdownload,format=bgra,format=yuv420p":"pad=ceil(iw/2)*2:ceil(ih/2)*2")+" -c:v libx264 -pix_fmt yuv420p -threads 4 -preset ultrafast -crf 18"+
            " -g "+fps+" -movflags +frag_keyframe+empty_moov+default_base_moof -flush_packets 1 -f mp4 pipe:1"){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(exe),
            RedirectStandardInput=true,RedirectStandardOutput=true
        };
        return Process.Start(start);
    }
    internal RegionVideo(string exe,string path,Drawing.Rectangle area,bool direct=false,int fps=30,bool cursor=true){
        if(fps!=30 && fps!=60)throw new ArgumentOutOfRangeException("fps");
        var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read);
        try {encoder=Launch(exe,area,direct,fps,cursor);}
        catch {file.Dispose();File.Delete(path);throw;}
        Finished=Task.Run(delegate{
            using(file){
                while(true){
                    using(var current=encoder){
                        try {
                            current.StandardOutput.BaseStream.CopyTo(file);
                            current.WaitForExit();
                            if(Stopping && current.ExitCode==0 && file.Length>=1024)return path;
                            if(!direct || Stopping || file.Length!=0)throw new IOException("Запись прервана. Проверь файл в "+Path.GetDirectoryName(path));
                        }finally{if(!current.HasExited)current.Kill();}
                    }
                    direct=false;
                    encoder=Launch(exe,area,false,fps,cursor);
                    if(Stopping)RequestFinish();
                }
            }
        });
    }
    void RequestFinish(){
        try{
            var current=encoder;
            current.StandardInput.Write("q");
            current.StandardInput.Flush();
        }catch(IOException){}catch(InvalidOperationException){}
    }
    internal void Stop(){
        if(Stopping || Finished.IsCompleted)return;
        Stopping=true;
        RequestFinish();
        Task.Delay(4000).ContinueWith(delegate(Task timeout){
            try {if(!Finished.IsCompleted && !encoder.HasExited)encoder.Kill();}
            catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        },TaskScheduler.Default);
    }
}

#if !RECORDING_TEST
sealed partial class Motion {
    int videoFps=60;
    bool recordCursor=true;
    object cameraIcon;
    void RecordingState(string label){
        var button=Btn("video");
        if(cameraIcon==null)cameraIcon=button.Content;
        button.Content=Recording ? new Border{Width=15,Height=15,CornerRadius=new CornerRadius(4),
            Background=Brushes.OrangeRed} : cameraIcon;
        button.ToolTip=label;
        System.Windows.Automation.AutomationProperties.SetName(button,label);
    }
    RegionVideo video;
    Window recordingBar;
    bool Recording {get{return recordingBar!=null;}}
#if PREVIEW || LOAD
    string videoFolder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"rec3");
#else
    string videoFolder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos,
        Environment.SpecialFolderOption.DoNotVerify),"ScreenPick");
#endif
    [DllImport("user32.dll")]
    static extern bool SetWindowDisplayAffinity(IntPtr window,uint affinity);
    void RecordScreen(){
        if(Recording)return;
        var monitor=Forms.Screen.FromPoint(Forms.Cursor.Position);
        BeginRecording(monitor);
    }
    async void BeginRecording(Forms.Screen whole=null){
        if(Recording || whole==null && (frozen==null || region.IsEmpty))return;
        Window bar=null;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
        try {
            if(whole!=null)ReadTheme();
            var monitor=whole??Forms.Screen.FromHandle(new WindowInteropHelper(host).Handle);
            var screen=monitor.Bounds;
            if(whole==null && (screen.Width!=frozen.PixelWidth || screen.Height!=frozen.PixelHeight))throw new IOException("Размер экрана изменился. Выдели область ещё раз.");
            var area=whole==null?RegionVideo.Area(screen,region):screen;
            var exe=RegionVideo.Encoder();
            if(keys!=null)keys.VideoKey=true;
            string directory=videoFolder;
            int fps=videoFps;
            bool cursor=recordCursor;
            if(!Path.IsPathRooted(directory))throw new IOException("Папка видео недоступна");
            Directory.CreateDirectory(directory);
            var time=new TextBlock{FontSize=15,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Width=78,TextAlignment=TextAlignment.Center};
            var size=new TextBlock{Text=whole==null?area.Width+" × "+area.Height:"Весь экран",FontSize=13,VerticalAlignment=VerticalAlignment.Center,
                Foreground=(Brush)host.FindResource("Soft"),Margin=new Thickness(0,0,9,0)};
            var dot=new Border{Width=10,Height=10,CornerRadius=new CornerRadius(5),Background=Brushes.OrangeRed,Margin=new Thickness(15,0,0,0)};
            var action=new Button{Width=36,Height=36,Content="✕",ToolTip="Отменить запись",Margin=new Thickness(0,0,5,0)};
            System.Windows.Automation.AutomationProperties.SetName(action,"Отменить запись");
            action.Click+=delegate{StopRecording();};
            DockPanel.SetDock(action,Dock.Right);
            size.TextAlignment=TextAlignment.Center;
            var row=new DockPanel{Children={dot,time,action,size}};
            bar=new Window{Title="ScreenPick · Запись экрана",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                AllowsTransparency=true,Background=Brushes.Transparent,ShowInTaskbar=false,ShowActivated=false,Topmost=true,
                Left=host.Left,Top=host.Top,Width=234,Height=48,FontFamily=host.FontFamily,Foreground=host.Foreground,
                Content=new Border{CornerRadius=new CornerRadius(24),BorderThickness=new Thickness(1),
                    BorderBrush=(Brush)host.FindResource("Separator"),Background=(Brush)host.FindResource("Glass"),Child=row}};
            bar.Resources.MergedDictionaries.Add(host.Resources);
            bar.KeyDown+=(s,e)=>{if(e.Key==Key.Escape)StopRecording();};
            bar.Closing+=(s,e)=>{if(bar==recordingBar && video!=null){e.Cancel=true;StopRecording();}};
            bar.Closed+=delegate{
                if(bar!=recordingBar)return;
                recordingBar=null;
                RecordingState("Запись видео");
            };
            recordingBar=bar;
            RecordingState("Отменить отсчёт");
            if(host.IsVisible)Dismiss();
            PlaceRecordingBar(bar,monitor.WorkingArea,area);
            time.Text="Через 3";
            bar.Show();
            // Only the timer is excluded. Older Windows versions would record a black rectangle.
            if(area.Contains(monitor.WorkingArea) && FileVersionInfo.GetVersionInfo(Path.Combine(Environment.SystemDirectory,"user32.dll")).FileBuildPart>=19041)
                SetWindowDisplayAffinity(new WindowInteropHelper(bar).Handle,0x11);
            if(animate.IsChecked==true)bar.BeginAnimation(UIElement.OpacityProperty,Glide(0,1,145));
            for(int count=3;count>0;count--){
                time.Text="Через "+count;
                await Task.Delay(1000);
                if(bar!=recordingBar)return;
            }
            if(Forms.Screen.FromRectangle(area).Bounds!=screen)throw new IOException("Размер экрана изменился. Выдели область ещё раз.");
            var name="ScreenPick "+DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss.fff")+".mp4";
            // Only a single display at the desktop origin maps unambiguously to DXGI output 0.
            bool direct=Forms.Screen.AllScreens.Length==1 && screen.X==0 && screen.Y==0 &&
                (area.Width%2==0 && area.Height%2==0);
            video=new RegionVideo(exe,Path.Combine(directory,name),area,direct,fps,cursor);
            RecordingState("Остановить запись");
            var clock=Stopwatch.StartNew();
            time.Text="00:00";
            action.Content=new Border{Width=13,Height=13,CornerRadius=new CornerRadius(3),Background=host.Foreground};
            action.ToolTip="Остановить и сохранить";
            System.Windows.Automation.AutomationProperties.SetName(action,"Остановить и сохранить");
            timer.Tick+=delegate{time.Text=video.Stopping?"Сохраняю":clock.Elapsed.ToString(clock.Elapsed.TotalHours>=1?@"hh\:mm\:ss":@"mm\:ss");};
            timer.Start();
            string saved=await video.Finished;
            if(host.IsVisible)Notice("Видео сохранено");
            else Shots.Status("Видео сохранено",saved);
        }catch(Exception ex){
            if(host.IsVisible)Notice(ex.Message);
            else Shots.Status("Запись экрана",ex.Message);
        }finally{
            timer.Stop();
            if(bar!=null && bar==recordingBar){
                if(video!=null)video.Stop();
                video=null;recordingBar=null;bar.Close();
                RecordingState("Запись видео");
            }
        }
    }
    static void PlaceRecordingBar(Window bar,Drawing.Rectangle work,Drawing.Rectangle area){
        var handle=new WindowInteropHelper(bar).EnsureHandle();
        var scale=HwndSource.FromHwnd(handle).CompositionTarget.TransformToDevice;
        int w=(int)Math.Ceiling(bar.Width*scale.M11),h=(int)Math.Ceiling(bar.Height*scale.M22);
        var box=RegionVideo.Bar(work,area,w,h);
        SetWindowPos(handle,IntPtr.Zero,box.X,box.Y,w,h,0x14);
    }
    void StopRecording(){
        if(video!=null){video.Stop();RecordingState("Сохраняю видео…");}
        else if(recordingBar!=null)recordingBar.Close();
    }
    void CloseRecording(){
        if(video==null)return;
        video.Stop();
        try{video.Finished.Wait(5500);}catch(AggregateException){}
    }
}
#endif
