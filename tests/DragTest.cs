using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Build with /define:PREVIEW /main:DragTest and the same resources as Integrated.
// No Show, app.Run, hotkeys, desktop capture, OCR, clipboard or network.
static class DragTest {
    [STAThread] static int Main(){return Motion.RunDragTest();}
}

sealed partial class Motion {
    static readonly string LogPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"drag.csv");
    string error;
    const int FrameWidth=1920,FrameHeight=1080;

    internal static int RunDragTest(){
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        try{
            var ui=new Motion(false);
            ui.Inspect();
            ui.host.Close();
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally{app.Shutdown();}
    }
    static void Require(bool ok,string what){
        if(!ok)throw new Exception(what);
    }
    void Inspect(){
        host.ShowActivated=false;
        host.Width=FrameWidth;host.Height=FrameHeight;
        InitGestures();
        var data=new byte[FrameWidth*FrameHeight*4];
        for(int i=0;i<data.Length;i+=4){
            data[i]=180;data[i+1]=145;data[i+2]=110;
        }
        frozen=BitmapSource.Create(FrameWidth,FrameHeight,96,96,PixelFormats.Bgr32,null,data,FrameWidth*4);
        frozen.Freeze();still.Source=frozen;freeze.Visibility=Visibility.Visible;
        var root=Get<Grid>("root");
        host.Content=null; // Keep the test viewport independent of the hidden HWND and local DPI.
        root.Measure(new Size(FrameWidth,FrameHeight));
        root.Arrange(new Rect(0,0,FrameWidth,FrameHeight));root.UpdateLayout();
        host.Width=FrameWidth;host.Height=FrameHeight;
        Require(!host.IsVisible && host.Width==FrameWidth && host.Height==FrameHeight &&
            ink.ActualWidth==FrameWidth && ink.ActualHeight==FrameHeight,"unexpected viewport");
        File.WriteAllText(LogPath,"mode,pass,n,handler_p50_us,handler_p95_us,layout_p50_us,layout_p95_us,total_p50_us,total_p95_us,total_max_us,bytes_per_move,gc0,gc1,gc2"+Environment.NewLine);
        foreach(bool lens in new[]{false,true}){
            ClearSelection();dragging=true;photo=lens;forced=lens;
            anchor=new Point(70,140);
            for(int i=0;i<96;i++){MoveSample(i);root.UpdateLayout();}
            for(int pass=1;pass<=3;pass++)MeasureDrag(root,pass,null);
            // Separate software rendering cost, never use these numbers as presented FPS.
            var target=new RenderTargetBitmap(FrameWidth,FrameHeight,96,96,PixelFormats.Pbgra32);
            target.Render(root);
            MeasureDrag(root,0,target);
            anchor=new Point(1720,950);pointer=new Point(180,260);
            MarkDrag();root.UpdateLayout();target.Render(root);
            Require(region==new Rect(180,260,1540,690),"reversed drag extent");
            Require(Blue(target,500,500)==180 && Blue(target,80,500)<170,"hole or shade wrong");
            ClearSelection();root.UpdateLayout();target.Render(root);
            Require(Blue(target,500,500)<170,"clear left a hole");
            if(!lens){
                MeasureDrag(root,-1,target);
                still.Visibility=Visibility.Hidden;root.UpdateLayout();target.Render(root);
                MeasureDrag(root,-2,target);
                still.Visibility=Visibility.Visible;root.UpdateLayout();
            }
        }
        Require(boot==null && web==null && !host.IsVisible && error==null,"unexpected side effect");
        Console.Write(File.ReadAllText(LogPath));
    }
    static int Blue(BitmapSource target,int x,int y){
        var pixel=new byte[4];
        target.CopyPixels(new Int32Rect(x,y,1,1),pixel,4,0);
        return pixel[0];
    }
    void MoveSample(int index){
        // Out and back, 16 moves in each direction. 640x350 to 1808x910.
        int k=16-Math.Abs(16-index%32);
        pointer=new Point(anchor.X+640+73*k,anchor.Y+350+35*k);
        MarkDrag();
    }
    void MeasureDrag(Grid root,int pass,RenderTargetBitmap target){
        int count=target==null?2048:32;
        var mark=new long[count];var layout=new long[count];var total=new long[count];
        GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
        int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
        long bytes=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<count;i++){
            long start=Stopwatch.GetTimestamp();
            if(pass>=0)MoveSample(i);
            long handler=Stopwatch.GetTimestamp();
            root.UpdateLayout();
            long arranged=Stopwatch.GetTimestamp();
            if(target!=null)target.Render(root);
            total[i]=Stopwatch.GetTimestamp()-start;
            mark[i]=handler-start;layout[i]=arranged-handler;
            if(pass>=0)Require(region.BottomRight==pointer,"stale pointer");
            Require(ink.IsMeasureValid,"skipped measure");
            Require(ink.IsArrangeValid,"skipped arrange");
        }
        bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
        g0=GC.CollectionCount(0)-g0;g1=GC.CollectionCount(1)-g1;g2=GC.CollectionCount(2)-g2;
        Array.Sort(mark);Array.Sort(layout);Array.Sort(total);
        int mid=count/2,tail=(int)Math.Ceiling(count*.95)-1;
        double us=1000000.0/Stopwatch.Frequency;
        var scenario=pass==-2?"empty":pass==-1?"unselected":photo?"lens":"shot";
        string line=string.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3:F2},{4:F2},{5:F2},{6:F2},{7:F2},{8:F2},{9:F2},{10:F0},{11},{12},{13}",
            scenario+(target==null?"":"-software"),pass,count,mark[mid]*us,mark[tail]*us,
            layout[mid]*us,layout[tail]*us,total[mid]*us,total[tail]*us,total[count-1]*us,bytes/(double)count,g0,g1,g2);
        File.AppendAllText(LogPath,line+Environment.NewLine);
    }
}
