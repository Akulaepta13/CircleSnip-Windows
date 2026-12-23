using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class SnipTiming {
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlShutdown();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(int index,out IntPtr card);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr card,int type,out uint temp);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr card,out Usage usage);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr card,out uint mw);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetClockInfo(IntPtr card,int type,out uint mhz);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr card,out ulong reasons);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle,out ulong system,out ulong user);
    struct Usage { public uint gpu,memory; }
    static int samples,workers;
    static volatile string alarm;
    static readonly ManualResetEvent safe=new ManualResetEvent(false);
    static readonly ManualResetEvent drawing=new ManualResetEvent(false);
    static double origin;
    void MonitorLoad(){
        try{
            Check(nvmlInit_v2()==0,"NVML init");
            IntPtr card;
            Check(nvmlDeviceGetHandleByIndex_v2(0,out card)==0,"NVML device");
            ulong idle,k,u,lastIdle,lastTotal;
            GetSystemTimes(out idle,out k,out u);
            lastIdle=idle;lastTotal=k+u;
            using(var f=new StreamWriter(Path.Combine(dir,label+"-load.csv"))){
                f.WriteLine("ms,cpu_pct,gpu_pct,temp_c,watt,mhz,thermal");
                while(!stop){
                    Usage usage;
                    uint temp,power,clock;ulong reason;
                    Check(nvmlDeviceGetTemperature(card,0,out temp)==0 && temp>0,"GPU sensor");
                    Check(nvmlDeviceGetUtilizationRates(card,out usage)==0,"GPU usage");
                    nvmlDeviceGetPowerUsage(card,out power);
                    nvmlDeviceGetClockInfo(card,0,out clock);
                    nvmlDeviceGetCurrentClocksThrottleReasons(card,out reason);
                    Check(GetSystemTimes(out idle,out k,out u),"CPU usage");
                    double total=(double)(k+u-lastTotal);
                    double cpu=total==0?0:100*(1-(idle-lastIdle)/total);
                    bool thermal=(reason & (32UL|64UL))!=0;
                    f.WriteLine("{0:F3},{1:F1},{2},{3},{4:F1},{5},{6}",Now-origin,cpu,usage.gpu,temp,power/1000.0,clock,thermal?1:0);
                    f.Flush();
                    Check(temp<87 && !thermal,"GPU temperature "+temp);
                    Check(SystemInformation.PowerStatus.PowerLineStatus==PowerLineStatus.Online,"AC disconnected");
                    Check(Now-origin<75000,"duration limit");
                    Check(GetAsyncKeyState(27)>=0,"Esc");
                    lastIdle=idle;lastTotal=k+u;
                    safe.Set();
                    Thread.Sleep(250);
                }
            }
        }catch(Exception ex){alarm=ex.Message;stop=true;}
        finally{nvmlShutdown();safe.Set();}
    }
    // Independent simulation lanes, each updating positions and collisions at fixed time steps.
    void Simulate(object num){
        Random rng=new Random(2048+(int)num);
        float[] pos=new float[65536],vel=new float[pos.Length];
        for(int i=0;i<pos.Length;i++){pos[i]=(float)rng.NextDouble();vel[i]=(float)rng.NextDouble()-.5f;}
        while(!stop){
            double t0=Now;
            do{
                for(int i=0;i<pos.Length;i++){
                    float p=pos[i];
                    float v=vel[i]+.0015f*(.58f-p)+.0006f*(pos[(i+1)&65535]-p);
                    p+=v*.016f;
                    if(p<0||p>1){v=-v;p=p<0?-p:2-p;}
                    pos[i]=p;vel[i]=v;
                }
            }while(Now-t0<7&&!stop);
            Thread.Sleep(2);
        }
    }
    void DrawGame(){
        double[] submit=new double[60000],present=new double[60000],wait=new double[60000];
        double[] times=new double[60000];int[] status=new int[times.Length];int n=0;
        try{
            using(var game=new Game()){
                game.Start(window,samples);
                Log("# GPU "+game.adapter+" samples "+samples+" workers "+workers);
                double t0=Now,deadline=t0;
                while(!stop){
                    Check(n<times.Length,"frame buffer full");
                    // Match a 120 FPS in-game limiter even while DWM temporarily stops pacing a covered window.
                    if(samples>6){
                        while(Now<deadline-1.2)Thread.Sleep(1);
                        while(Now<deadline)Thread.SpinWait(30);
                        deadline=Math.Max(Now,deadline)+1000.0/120;
                    }
                    status[n]=game.Tick((float)((Now-t0)/1000));
                    submit[n]=game.SubmitMs;present[n]=game.PresentMs;wait[n]=game.WaitMs;
                    times[n++]=Now-origin;
                    if(n==3)drawing.Set();
                }
            }
        }catch(Exception ex){alarm=ex.Message;stop=true;}
        finally{
            drawing.Set();
            using(var f=new StreamWriter(Path.Combine(dir,label+"-frames.csv"))){
                f.WriteLine("index,ms,interval_ms,present_status,submit_ms,present_ms,wait_ms");
                for(int i=1;i<n;i++)f.WriteLine("{0},{1:F3},{2:F3},{3},{4:F3},{5:F3},{6:F3}",i,times[i],times[i]-times[i-1],status[i],submit[i],present[i],wait[i]);
            }
        }
    }
}
