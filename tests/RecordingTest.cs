#if !RECORDING_TEST
#error This test must use the synthetic source, never a desktop.
#endif
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using Drawing=System.Drawing;

static class RecordingTest {
    static void Check(bool value,string name){if(!value)throw new Exception(name);}
    static void Main(){
        var screen=new Drawing.Rectangle(-1920,0,1920,1080);
        var area=RegionVideo.Area(screen,new Rect(440.5,10.25,318,180));
        Check(area==new Drawing.Rectangle(-1480,10,319,181),"physical pixel selection");
        Check(RegionVideo.Input(area).Contains("-offset_x -1480 -offset_y 10 -video_size 319x181 -i desktop"),"secondary screen");
        Check(RegionVideo.Input(new Drawing.Rectangle(23,40,800,460),true).Contains("offset_x=23:offset_y=40:video_size=800x460:"),"direct crop");
        Check(RegionVideo.Input(area,false,60,false).Contains("-framerate 60 -draw_mouse 0"),"GDI 60 fps without cursor");
        Check(RegionVideo.Input(area,true,60,false).EndsWith(":framerate=60:draw_mouse=0"),"DXGI 60 fps without cursor");
        Check(RegionVideo.Input(area,true).EndsWith(":framerate=30:draw_mouse=1"),"DXGI default cursor");
        foreach(var target in new[]{area,new Drawing.Rectangle(-1920,0,980,1080),new Drawing.Rectangle(-720,0,720,1080),
            new Drawing.Rectangle(-1920,360,1920,720)}){
            var bar=RegionVideo.Bar(screen,target,293,60);
            Check(screen.Contains(bar) && !target.IntersectsWith(bar),"control outside video");
        }
        var full=RegionVideo.Bar(screen,screen,293,60);
        Check(screen.Contains(full) && full.Top>screen.Top+screen.Height/2,"visible full-screen stop clear of panel");
        foreach(var bad in new[]{new Rect(0,0,12,70),new Rect(1,1000,134,200)}){
            try{RegionVideo.Area(screen,bad);throw new Exception("invalid selection");}
            catch(ArgumentException){}
        }
        string exe;
        try {exe=RegionVideo.Encoder();}
        catch(FileNotFoundException){Console.WriteLine("Recording geometry passed, FFmpeg missing, encoding skipped");return;}
        var root=Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"rec3")).FullName;
        foreach(var fps in new[]{30,60})Encode(exe,root,area,fps);
    }
    static void Encode(string exe,string root,Drawing.Rectangle area,int fps){
        var path=Path.Combine(root,"Синтетический тест "+Guid.NewGuid().ToString("N")+".mp4");
        try{new RegionVideo(exe,path,area,false,0);throw new Exception("invalid fps");}
        catch(ArgumentOutOfRangeException){}
        Check(!File.Exists(path),"invalid settings left a file");
        var video=new RegionVideo(exe,path,area,true,fps,false);
        try {
            Thread.Sleep(1800);
            Check(!video.Finished.IsCompleted,"encoder terminated unexpectedly");
        }finally{video.Stop();video.Stop();}
        Check(video.Finished.Wait(6000) && video.Finished.Result==path,"graceful stop");
        var length=new FileInfo(path).Length;
        try{new RegionVideo(exe,path,area);throw new Exception("file overwritten");}
        catch(IOException){}
        Check(length>1024 && new FileInfo(path).Length==length,"output file changed");
        var probe=Path.Combine(Path.GetDirectoryName(exe),"ffprobe.exe");
        var info=new ProcessStartInfo(probe,"-v error -show_entries stream=codec_name,width,height,pix_fmt,avg_frame_rate -of csv=p=0 \""+path+"\""){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
        };
        using(var process=Process.Start(info)){
            var result=process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            Check(process.ExitCode==0 && result=="h264,320,182,yuv420p,"+fps+"/1","invalid MP4: "+result);
            Console.WriteLine("Recording OK "+result+" "+length+" bytes, "+path);
        }
    }
}
