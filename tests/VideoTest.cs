using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using Forms=System.Windows.Forms;

sealed partial class Motion {
    static readonly string LogPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"video.log");
    string error;
    bool started;
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(System.Drawing.Point p);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr hwnd,out uint affinity);
    static void Check(bool pass,string text){
        if(!pass)throw new Exception(text);
        File.AppendAllText(LogPath,"PASS "+text+Environment.NewLine);
    }
    static void SendShortcut(byte key){
        if(Keyboard.Modifiers!=ModifierKeys.None || Forms.Control.MouseButtons!=Forms.MouseButtons.None)
            throw new Exception("Keys held");
        if(key!=44){keybd_event(91,0,1,UIntPtr.Zero);keybd_event(16,0,0,UIntPtr.Zero);}
        keybd_event(key,0,0,UIntPtr.Zero);keybd_event(key,0,2,UIntPtr.Zero);
        if(key!=44){keybd_event(16,0,2,UIntPtr.Zero);keybd_event(91,0,3,UIntPtr.Zero);}
    }
    async void Inspect(){
        if(started)return;started=true;
        File.WriteAllText(LogPath,"");
        var player=new MediaElement{LoadedBehavior=MediaState.Manual,Stretch=Stretch.Fill,IsMuted=true};
        var scene=new Window{Topmost=true,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Left=host.Left,Top=host.Top,
            Background=Brushes.Navy,Content=player,Width=host.Width,Height=host.Height,ShowInTaskbar=false};
        try{
            desktop=true;Setup();
            host.Hide();scene.Show();scene.Activate();
            var window=new WindowInteropHelper(scene).Handle;
            var overlay=new WindowInteropHelper(host).Handle;
            player.Source=new Uri(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture.mp4"));
            player.Play();
            await Task.Delay(1400);
            Check(player.Position.TotalSeconds>.05 && player.NaturalVideoWidth>0,"real local H264 playback");
            FixtureFocus.Activate(window);await Task.Delay(160);
            scene.Topmost=Array.IndexOf(Environment.GetCommandLineArgs(),"--pinned")>=0;
            SetSnipKeys(true);Check(snipKeys,"enable shortcuts");
            foreach(byte code in new byte[]{83,44,84,82}){
                Check(window==GetForegroundWindow(),"neutral playback in foreground");
                SendShortcut(code);
                for(int i=0;i<30 && !host.IsVisible;i++)await Task.Delay(70);
                await Task.Delay(260);
                Check(frozen!=null && GetForegroundWindow()==overlay && mode==(code==82?"video":code==84?"type":"frame"),code==83?"Win Shift S":code==82?"Win Shift R":code==84?"Win Shift T":"PrintScreen");
                if(code==82)break;
                var position=player.Position;
                if(code==83){
                    await Search(Home,null);
                    await Task.Delay(750);
                    Check(showing && freeze.Opacity<.01 && player.Position>position,"video continues behind search");
                    Escape();await Task.Delay(335);
                    Check(!showing && host.IsVisible && freeze.Opacity>.99,"back to frame");
                }
                Escape();await Task.Delay(490);
                Check(GetForegroundWindow()==window && !host.IsVisible && player.Position>position,"escape to playing video");
            }
            region=new Rect(280,280,800,460);
            FinishShot(false);
            Check(Recording && !host.IsVisible && video==null,"countdown");
            StopRecording();
            Check(!Recording,"cancel before recording");
            await Task.Delay(300);
            scene.Activate();
            Check(window==GetForegroundWindow(),"neutral window before recording");
            SendShortcut(82);await Task.Delay(450);
            Check(mode=="video" && GetForegroundWindow()==overlay,"repeat shortcut");
            videoFolder=Path.Combine(videoFolder,Guid.NewGuid().ToString("N"));
            bool whole=Array.IndexOf(Environment.GetCommandLineArgs(),"--screen")>=0;
            if(whole){
                Escape();await Task.Delay(490);
                var b=Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
                Check(GetForegroundWindow()==window && b==Forms.Screen.FromHandle(window).Bounds &&
                    WindowFromPoint(new System.Drawing.Point(b.Left+2,b.Top+2))==window &&
                    WindowFromPoint(new System.Drawing.Point(b.Right-3,b.Bottom-3))==window,"full monitor covered by neutral scene");
                RecordScreen();
                await Task.Delay(110);
            }else{
                region=new Rect(280,0,1280,720);
                FinishShot(false);
            }
            Check(Recording && !host.IsVisible && video==null,"countdown prevents double start");
            for(int i=0;i<65 && video==null;i++){
                await Task.Delay(65);
                if(GetForegroundWindow()!=window)throw new Exception("Fixture lost during countdown");
            }
            Check(Recording && video!=null,"started");
            var running=video;
            if(whole){
                uint affinity;
                GetWindowDisplayAffinity(new WindowInteropHelper(recordingBar).Handle,out affinity);
                File.AppendAllText(LogPath,"Timer display affinity "+affinity+Environment.NewLine);
            }
            await Task.Delay(750);
            foreach(byte key in new byte[]{83,84,44}){
                Check(GetForegroundWindow()==window,"recording neutral scene");
                SendShortcut(key);
                await Task.Delay(530);
                Check(host.IsVisible && GetForegroundWindow()==overlay && mode==(key==84?"type":"frame"),"overlay during recording "+key);
                Check(WindowFromPoint(new System.Drawing.Point(750,330))==overlay,"overlay above fixture");
                Check(Btn("video").Content is Border,"stop icon replaces camera");
                Check(Recording && recordingBar.IsVisible && video==running && !running.Stopping && !running.Finished.IsCompleted,"same recorder and visible timer");
                if(whole && key==83){
                    await Search(Home,null);
                    await Task.Delay(1150);
                    Check(showing && freeze.Opacity<.01 && video==running && !video.Stopping,"Google during full-screen recording");
                    Escape();await Task.Delay(490);
                }
                if(whole && key==44){
                    region=new Rect(280,140,840,520);
                    FinishShot(true);
                    await Task.Delay(680);
                    var editor=Application.Current.Windows.Cast<Window>().Single(w=>w.IsVisible && w.FindName("stage")!=null);
                    Check(video==running && !video.Stopping,"editor during full-screen recording");
                    editor.Close();scene.Activate();
                }else Escape();
                await Task.Delay(490);
            }
            for(int i=0;i<12;i++){
                await Task.Delay(70);
                if(!Recording || GetForegroundWindow()!=window)throw new Exception("Fixture lost during recording");
            }
            SendShortcut(83);await Task.Delay(380);
            Check(host.IsVisible && GetForegroundWindow()==overlay && !video.Stopping,"active screenshot when stopping");
            SendShortcut(82);
            for(int i=0;i<80 && Recording;i++)await Task.Delay(70);
            var file=Directory.GetFiles(videoFolder,"*.mp4").Single();
            Check(error==null && !Recording && new FileInfo(file).Length>5000,"stop with Win Shift R");
            Check(!Recording && host.IsVisible && mode=="frame" && Btn("video").Content==cameraIcon,"stop leaves screenshot active and restores camera");
            SetSnipKeys(false);Check(!snipKeys,"disabled shortcuts");
            File.AppendAllText(LogPath,file);
        }catch(Exception ex){File.AppendAllText(LogPath,ex.ToString());Environment.ExitCode=1;}
        finally{
            StopRecording();CloseRecording();player.Close();scene.Close();

            if(keys!=null)keys.Dispose();
            host.Close();
        }
    }
}
