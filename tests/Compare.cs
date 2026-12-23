using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX.Direct3D11;
using System.Runtime.InteropServices.WindowsRuntime;

sealed partial class Motion {
    internal static void SingleFrame(Rectangle bounds){ Grab(bounds); }
}

partial class SnipTiming {
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    Timer animation;
    void AnimateFixture(){
        DoubleBuffered=true;
        animation=new Timer{Interval=16};
        animation.Tick+=delegate{Invalidate();};
        Paint+=(s,e)=>{
            e.Graphics.Clear(System.Drawing.Color.MidnightBlue);
            e.Graphics.FillRectangle(System.Drawing.Brushes.SkyBlue,100+(int)(Now/3)%980,110,130,540);
        };
        animation.Start();
        FormClosed+=delegate{animation.Dispose();};
    }
    void Guard(){
        Safe();
        if(label.StartsWith("model"))return;
        Check(GetForegroundWindow()==window && Screen.PrimaryScreen.Bounds==Bounds,"neutral fixture lost");
    }
    async Task Trial(string name,string exe,string args){
        Guard();
        var start=new ProcessStartInfo(exe,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=dir,
            RedirectStandardOutput=true,RedirectStandardError=true};
        double begin=Elapsed,first=0;
        int frames=0;
        using(var p=Process.Start(start)){
            p.OutputDataReceived+=(s,e)=>{
                if(e.Data==null)return;
                if(name=="mobile" || name=="efficient"){Log(e.Data);return;}
                if(e.Data.StartsWith("frame=")){
                    frames=int.Parse(e.Data.Substring(6));
                    if(first==0 && frames>0)first=Elapsed;
                }
            };
            p.ErrorDataReceived+=(s,e)=>{if(!string.IsNullOrEmpty(e.Data))Log("# "+name+" "+e.Data);};
            p.BeginOutputReadLine();p.BeginErrorReadLine();
            try{
                while(!p.HasExited){
                    Guard();Check(Elapsed-begin<(exe=="python.exe"?55000:6500),name+" timeout");
                    await Task.Delay(25);
                }
                p.WaitForExit();
                Log(string.Format("run,{0},{1:F2},{2:F2},{3:F2},{4},{5},{6}",name,begin,Elapsed,first==0?0:first-begin,frames,p.TotalProcessorTime.TotalMilliseconds,p.ExitCode));
                Check(p.ExitCode==0 && (exe=="python.exe" || frames==75),name+" incomplete");
            }finally{if(!p.HasExited)p.Kill();}
        }
        await Task.Delay(240);
    }
    async Task Compare(){
        Activate();await Task.Delay(200);
        Guard();
        var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Web");
        var points=new int[,]{{244,310},{318,244},{664,173},{995,670},{1170,532},{630,392}};
        for(int i=0;i<6;i++){
            bool sun=i==5;
            var bitmap=new BitmapImage();
            bitmap.BeginInit();bitmap.UriSource=new Uri(Path.Combine(folder,sun?@"Screen\img102.jpg":@"Wallpaper\ThemeB\img27.jpg"));
            bitmap.DecodePixelWidth=sun?1260:1440;bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.EndInit();
            var image=new FormatConvertedBitmap(bitmap,System.Windows.Media.PixelFormats.Bgr32,null,0);
            var p=new System.Windows.Point(points[i,0],points[i,1]);
            for(int k=0;k<3;k++){
                double t=Elapsed;
                var box=ObjectBounds.Suggest(image,p);
                Log(string.Format("bounds,{0},{1:F3},{2:F3},{3}",i,t,Elapsed-t,box));
                await Task.Delay(45);
            }
        }
        for(int i=0;!label.StartsWith("model") && i<18;i++){
            Guard();
            double t=Elapsed;
            Motion.SingleFrame(Bounds);
            Log(string.Format("dib,{0:F3},{1:F3}",t,Elapsed-t));
            await Task.Delay(70);
        }
        if(label.StartsWith("shot")){
            Check(Screen.AllScreens.Length==1 && Width==1920 && Height==1080,"single 1080p output required");
            bool wgc=label.StartsWith("shotw");
            for(int trial=0;trial<4;trial++){
                Guard();
                double begin=Elapsed;
                using(var dx=new Game()){
                    dx.Duplicate(Width,Height,wgc);
                    for(int i=0;i<5;i++){
                        Guard();
                        double grab=Elapsed;
                        var frame=wgc?await dx.GraphicsFrame(Width,Height):dx.Capture(Width,Height);
                        double end=Elapsed;
                        var pixel=new byte[4];
                        frame.CopyPixels(new System.Windows.Int32Rect(300,300,1,1),pixel,4,0);
                        if((pixel[0]|pixel[1]|pixel[2])==0){Log("blank,"+trial+","+i);continue;}
                        Log(string.Format((wgc?"wgc":"dx")+",{0},{1},{2:F2},{3:F2}",trial,i,end-begin,end-grab));
                        await Task.Delay(75);
                    }
                }
                await Task.Delay(130);
            }
            return;
        }
        if(label.StartsWith("model")){
            string length=label.EndsWith("short")?" --short":"";
            if(!label.StartsWith("modele"))await Trial("mobile","python.exe",@"..\tests\segment.py mobile"+length);
            if(!label.StartsWith("modelm"))await Trial("efficient","python.exe",@"..\tests\segment.py efficient"+length);
            return;
        }
        var area=new Rectangle(80,50,1280,720);
        var inputs=new[]{RegionVideo.Input(area),RegionVideo.Input(area,true),
            "-f lavfi -i gfxcapture=monitor_idx=0:max_framerate=30:crop_left=80:crop_top=50:crop_right=560:crop_bottom=310"};
        Check(Width==1920 && Height==1080,"fixture resolution");
        string[] names={"gdi","dxgi","wgc"};
        foreach(int i in new[]{0,1,2,2,0,1,1,2,0}){
            string filter=i==0?"format=yuv420p":"hwdownload,format=bgra,format=yuv420p";
            await Trial(names[i],RegionVideo.Encoder(),"-hide_banner -loglevel error -nostats -stats_period 0.02 -progress pipe:1 -filter_threads 2 "+
                inputs[i]+" -an -vf "+filter+" -fps_mode passthrough -frames:v 75 -c:v libx264 -preset ultrafast -crf 18 -threads 4 -g 30 -f null -");
        }
    }
}

sealed partial class Game {
    [DllImport("d3d11.dll")]static extern int D3D11CreateDevice(IntPtr adapter,int type,IntPtr software,int flags,IntPtr levels,int count,int sdk,out IntPtr device,out int feature,out IntPtr context);
    delegate int DuplicateOutput(IntPtr output,IntPtr device,out IntPtr session);
    delegate int Acquire(IntPtr session,int timeout,IntPtr info,out IntPtr resource);
    delegate int ReleaseFrame(IntPtr session);
    delegate void CopyResource(IntPtr context,IntPtr destination,IntPtr source);
    [StructLayout(LayoutKind.Sequential)] struct Mapping {public IntPtr pixels;public int stride,depth;}
    delegate int MapRead(IntPtr context,IntPtr texture,int index,int type,int flags,out Mapping map);
    delegate void UnmapRead(IntPtr context,IntPtr texture,int index);
    IntPtr duplication,staging;
    internal void Duplicate(int w,int h,bool wgc){
        Guid factoryId=new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        Guid outputId=new Guid("00cddea8-939b-4b83-a340-a685226666cc");
        IntPtr factory,adapter,output,out1;
        OK(CreateDXGIFactory1(ref factoryId,out factory));refs.Push(factory);
        for(uint i=0;Fn<EnumAdapter>(factory,7)(factory,i,out adapter)>=0;i++){
            refs.Push(adapter);
            if(Fn<EnumAdapter>(adapter,7)(adapter,0,out output)<0)continue;
            refs.Push(output);
            OK(Marshal.QueryInterface(output,ref outputId,out out1));refs.Push(out1);
            int level;
            OK(D3D11CreateDevice(adapter,0,IntPtr.Zero,32,IntPtr.Zero,0,7,out dev,out level,out ctx));
            refs.Push(dev);refs.Push(ctx);
            if(wgc)StartGraphics();
            else{OK(Fn<DuplicateOutput>(out1,22)(out1,dev,out duplication));refs.Push(duplication);}
            OK(Fn<CreateBuf>(dev,5)(dev,new[]{w,h,1,1,87,1,0,3,0,0x20000,0},IntPtr.Zero,out staging));
            refs.Push(staging);
            return;
        }
        throw new InvalidOperationException("No attached output");
    }
    internal BitmapSource Capture(int w,int h){
        IntPtr resource,texture;
        var info=Marshal.AllocHGlobal(128);
        try{OK(Fn<Acquire>(duplication,8)(duplication,200,info,out resource));}
        finally{Marshal.FreeHGlobal(info);}
        try{
            var id=new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
            OK(Marshal.QueryInterface(resource,ref id,out texture));
            return ReadTexture(w,h,texture);
        }finally{Marshal.Release(resource);OK(Fn<ReleaseFrame>(duplication,14)(duplication));}
    }
    BitmapSource ReadTexture(int w,int h,IntPtr texture){
        try{Fn<CopyResource>(ctx,47)(ctx,staging,texture);}
        finally{Marshal.Release(texture);}
        Mapping m;
        OK(Fn<MapRead>(ctx,14)(ctx,staging,0,1,0,out m));
        try{
            var image=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,m.pixels,h*m.stride,m.stride);
            image.Freeze();return image;
        }finally{Fn<UnmapRead>(ctx,15)(ctx,staging,0);}
    }

    [ComImport,Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface CaptureFactory{
        void CreateForWindow(IntPtr hwnd,ref Guid id,out IntPtr item);
        void CreateForMonitor(IntPtr monitor,ref Guid id,out IntPtr item);
    }
    [ComImport,Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface SurfaceAccess{void GetInterface(ref Guid id,out IntPtr result);}
    [DllImport("d3d11.dll")] static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr source,out IntPtr device);
    [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr window,int fallback);
    Direct3D11CaptureFramePool pool;
    GraphicsCaptureSession capture;
    IDirect3DDevice graphics;
    void StartGraphics(){
        var factory=(CaptureFactory)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
        var iid=new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
        IntPtr ptr;
        factory.CreateForMonitor(MonitorFromWindow(IntPtr.Zero,1),ref iid,out ptr);
        GraphicsCaptureItem item;
        try{item=(GraphicsCaptureItem)Marshal.GetObjectForIUnknown(ptr);}
        finally{Marshal.Release(ptr);}
        var did=new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
        IntPtr gpu;
        OK(Marshal.QueryInterface(dev,ref did,out gpu));refs.Push(gpu);
        OK(CreateDirect3D11DeviceFromDXGIDevice(gpu,out ptr));
        try{graphics=(IDirect3DDevice)Marshal.GetObjectForIUnknown(ptr);}
        finally{Marshal.Release(ptr);}
        pool=Direct3D11CaptureFramePool.CreateFreeThreaded(graphics,Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized,1,item.Size);
        capture=pool.CreateCaptureSession(item);
        capture.StartCapture();
    }
    internal async Task<BitmapSource> GraphicsFrame(int w,int h){
        for(int i=0;i<200;i++){
            using(var frame=pool.TryGetNextFrame()){
                if(frame!=null){
                    var id=new Guid("6F15AAF2-D208-4E89-9AB4-489535D34F9C");
                    IntPtr texture;
                    ((SurfaceAccess)frame.Surface).GetInterface(ref id,out texture);
                    return ReadTexture(w,h,texture);
                }
            }
            await Task.Delay(1);
        }
        throw new TimeoutException("No WGC frame");
    }
    partial void StopGraphics(){
        if(capture!=null)capture.Dispose();
        if(pool!=null)pool.Dispose();
        if(graphics!=null)graphics.Dispose();
    }
}
