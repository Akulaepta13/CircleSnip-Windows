using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Threading;
using System.IO;

sealed partial class Game : IDisposable {
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid g,out IntPtr factory);
    [DllImport("d3d11.dll")] static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter,int driver,IntPtr sw,int flags,IntPtr levels,int n,int sdk,ref Desc d,out IntPtr swap,out IntPtr dev,out int level,out IntPtr ctx);
    [DllImport("d3dcompiler_47.dll")] static extern int D3DCompile(byte[] src,IntPtr size,string name,IntPtr macro,IntPtr inc,string entry,string profile,uint flags,uint flags2,out IntPtr code,out IntPtr error);
    [StructLayout(LayoutKind.Sequential)] struct Desc {
        public int w,h,hz,den,fmt,scan,scale,samples,quality,usage,buffers;
        public IntPtr hwnd;
        public int windowed,effect,flags;
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumAdapter(IntPtr a,uint i,out IntPtr b);
    delegate int Description(IntPtr a, IntPtr ptr);
    delegate IntPtr Ptr(IntPtr a);
    delegate int CreateShader(IntPtr a,IntPtr bytes,IntPtr size,IntPtr link,out IntPtr result);
    delegate int Buffer(IntPtr a,int id,ref Guid g,out IntPtr r);
    delegate int CreateView(IntPtr a,IntPtr resource,IntPtr desc,out IntPtr result);
    delegate int CreateBuf(IntPtr a,int[] desc,IntPtr data,out IntPtr result);
    delegate int CreateQ(IntPtr a,int[] desc,out IntPtr q);
    delegate void Target(IntPtr a,int n,ref IntPtr rtv,IntPtr none);
    delegate void SetShader(IntPtr a,IntPtr obj,IntPtr classes,int n);
    delegate void SetConst(IntPtr a,int start,int n,ref IntPtr buffer);
    delegate void Topology(IntPtr a,int mode);
    delegate void Viewport(IntPtr a,int n,float[] v);
    delegate void Update(IntPtr a,IntPtr resource,int sub,IntPtr box,float[] v,int pitch,int depth);
    delegate void Draw(IntPtr a,int n,int start);
    delegate void End(IntPtr a,IntPtr query);
    delegate int GetData(IntPtr a,IntPtr query,IntPtr data,int n,int flags);
    delegate int Present(IntPtr a,int sync,int flags);
    static T Fn<T>(IntPtr obj,int slot) where T:class {
        IntPtr p=Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),slot*IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer(p,typeof(T)) as T;
    }
    static void OK(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr);}
    readonly Stack<IntPtr> refs=new Stack<IntPtr>();
    IntPtr ctx,dev,swap,rt,constants;
    IntPtr[] queries=new IntPtr[2];
    Update update; Draw draw; End end; Present present; GetData poll; Target target;
    float[] data=new float[4]; public string adapter;
    int frame;
    IntPtr Shader(string entry,int slot){
        var src=File.ReadAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"drive.hlsl"));
        IntPtr code,err,obj;
        int hr=D3DCompile(src,(IntPtr)src.Length,"drive",IntPtr.Zero,IntPtr.Zero,entry,entry+"_5_0",32768,0,out code,out err);
        if(err!=IntPtr.Zero){
            string msg=Marshal.PtrToStringAnsi(Fn<Ptr>(err,3)(err));Marshal.Release(err);
            if(hr<0)throw new Exception(msg);
        }
        OK(hr);
        hr=Fn<CreateShader>(dev,slot)(dev,Fn<Ptr>(code,3)(code),Fn<Ptr>(code,4)(code),IntPtr.Zero,out obj);
        Marshal.Release(code);OK(hr);refs.Push(obj);return obj;
    }
    public void Start(IntPtr window,int samples){
        Guid g=new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        IntPtr factory,gpu=IntPtr.Zero;
        OK(CreateDXGIFactory1(ref g,out factory));refs.Push(factory);
        var enumerate=Fn<EnumAdapter>(factory,7);
        var mem=Marshal.AllocHGlobal(1024);
        try{
            for(uint i=0;i<12;i++){
                if(enumerate(factory,i,out gpu)<0){gpu=IntPtr.Zero;break;}
                refs.Push(gpu);OK(Fn<Description>(gpu,8)(gpu,mem));
                if(Marshal.ReadInt32(mem,256)==0x10de){adapter=Marshal.PtrToStringUni(mem);break;}
            }
        }finally{Marshal.FreeHGlobal(mem);}
        if(adapter==null)throw new Exception("No NVIDIA adapter");
        var d=new Desc{w=1920,h=1080,hz=0,den=1,fmt=28,samples=1,usage=32,buffers=2,hwnd=window,windowed=1,effect=4};
        int level;
        OK(D3D11CreateDeviceAndSwapChain(gpu,0,IntPtr.Zero,0,IntPtr.Zero,0,7,ref d,out swap,out dev,out level,out ctx));
        refs.Push(dev);refs.Push(swap);refs.Push(ctx);
        g=new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
        IntPtr bb;
        OK(Fn<Buffer>(swap,9)(swap,0,ref g,out bb));refs.Push(bb);
        OK(Fn<CreateView>(dev,9)(dev,bb,IntPtr.Zero,out rt));refs.Push(rt);
        OK(Fn<CreateBuf>(dev,3)(dev,new int[]{16,0,4,0,0,0},IntPtr.Zero,out constants));refs.Push(constants);
        for(int i=0;i<2;i++){
            OK(Fn<CreateQ>(dev,24)(dev,new int[]{0,0},out queries[i]));refs.Push(queries[i]);
        }
        Fn<SetShader>(ctx,11)(ctx,Shader("vs",12),IntPtr.Zero,0);
        Fn<SetShader>(ctx,9)(ctx,Shader("ps",15),IntPtr.Zero,0);
        Fn<SetConst>(ctx,16)(ctx,0,1,ref constants);
        Fn<Topology>(ctx,24)(ctx,4);
        Fn<Viewport>(ctx,44)(ctx,1,new float[]{0,0,1920,1080,0,1});
        data[2]=samples;
        update=Fn<Update>(ctx,48);draw=Fn<Draw>(ctx,13);target=Fn<Target>(ctx,33);
        end=Fn<End>(ctx,28);poll=Fn<GetData>(ctx,29);present=Fn<Present>(swap,8);
    }
    // A GPU event after every draw limits the renderer to two in-flight frames.
    internal double SubmitMs,PresentMs,WaitMs;
    public int Tick(float seconds){
        long begin=Stopwatch.GetTimestamp();
        data[0]=seconds;data[3]=frame;
        target(ctx,1,ref rt,IntPtr.Zero);
        update(ctx,constants,0,IntPtr.Zero,data,0,0);
        draw(ctx,3,0);end(ctx,queries[frame&1]);
        long sent=Stopwatch.GetTimestamp();
        int hr=present(swap,0,0);OK(hr);
        long returned=Stopwatch.GetTimestamp();
        if(frame>0){
            long until=Stopwatch.GetTimestamp()+Stopwatch.Frequency*2;
            int status;
            while((status=poll(ctx,queries[(frame-1)&1],IntPtr.Zero,0,0))==1){
                if(Stopwatch.GetTimestamp()>until)throw new Exception("GPU timeout");
                Thread.Sleep(1);
            }
            OK(status);
        }
        double scale=1000d/Stopwatch.Frequency;
        SubmitMs=(sent-begin)*scale;PresentMs=(returned-sent)*scale;WaitMs=(Stopwatch.GetTimestamp()-returned)*scale;
        frame++;return hr;
    }
    partial void StopGraphics();
    public void Dispose(){StopGraphics();while(refs.Count>0)Marshal.Release(refs.Pop());}
}
