using System;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;

sealed partial class Motion {
    static readonly string LogPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"google4.log");
    string error;
    bool running;
    static void Log(string s){File.AppendAllText(LogPath,s+Environment.NewLine);}
    static double NowMs(){return Stopwatch.GetTimestamp()*1000.0/Stopwatch.Frequency;}
    static void Memory(string label,int[] pids){
        long priv=0,ws=0;
        foreach(var id in pids){
            try{
                using(var p=Process.GetProcessById(id)){priv+=p.PrivateMemorySize64;ws+=p.WorkingSet64;}
            }catch(ArgumentException){}catch(InvalidOperationException){}
        }
        Log(label+" web private "+(priv>>20)+" ws "+(ws>>20)+" host private "+(Process.GetCurrentProcess().PrivateMemorySize64>>20));
    }
    async void Inspect(){
        if(running)return;running=true;
        File.WriteAllText(LogPath,"");
        var terms=new[]{"период обращения луны","высота эльбруса","спутники марса","температура на венере",
            "наклон земной оси","глубина байкала","высота казбека","длина волги"};
        try{
            await Task.Delay(450);
            int index=0;
            foreach(int delay in new[]{1200,60,60,1200}){
                for(int i=0;i<2;i++){
                    if((i==0)!=(boot==null))throw new Exception("preparation state");
                    var term=terms[index++];
                    input.Text=term;
                    var attempt=boot;
                    if(attempt==null)throw new Exception("preload missing");
                    await Task.Delay(delay);
                    double enter=NowMs();
                    double reveal=0,visible=0;
                    Submit();
                    while(NowMs()-enter<7200 && error==null){
                        if(revealed && reveal==0)reveal=NowMs()-enter;
                        if(revealed && web!=null && web.IsVisible && browserClip.HasValue && browserClip.Value.Height>0){
                            if(visible==0)visible=NowMs()-enter;
                            if(exposure>=1 && sheet.IsHitTestVisible && !curtain.IsRunning)break;
                        }
                        await Task.Delay(10);
                    }
                    if(!revealed || !showing || visible==0 || exposure<1 || !sheet.IsHitTestVisible || curtain.IsRunning || error!=null)
                        throw new Exception(error??"incomplete reveal");
                    double full=NowMs()-enter;
                    await Task.Delay(700);
                    var core=web.CoreWebView2;
                    if(new Uri(core.Source).AbsolutePath!="/search" || new Uri(core.Source).Host!="www.google.com" ||
                        !core.DocumentTitle.Contains("Google"))throw new Exception("unexpected document");
                    double t=NowMs(),offset;
                    var value=await core.ExecuteScriptAsync("(()=>{const p=performance.getEntriesByName('first-contentful-paint')[0];return p?p.startTime-performance.now():null})()");
                    if(!double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out offset))throw new Exception("paint missing");
                    Log(string.Format("delay {0} warm {1} paint {2:F0} reveal {3:F0} firstClip {4:F0} fullClip {5:F0}",delay,i,(NowMs()+t)/2+offset-enter,reveal,visible,full));
                    int[] ids=core.Environment.GetProcessInfos().Select(x=>x.ProcessId).ToArray();
                    Memory("shown",ids);
                    var close=NowMs();
                    Escape();input.Clear();
                    while((web.IsVisible || curtain.IsRunning || sheet.Opacity>.01) && NowMs()-close<800)await Task.Delay(10);
                    if(showing || web.IsVisible || curtain.IsRunning || sheet.Opacity>.01 || !dock.IsHitTestVisible)throw new Exception("close");
                    Log("hidden "+(NowMs()-close).ToString("F0"));
                    await Task.Delay(Math.Max(1,(int)(850-(NowMs()-close))));Memory("blank",ids);
                    if(i==1){
                        Reset();await Task.Delay(1100);
                        Memory("reset",ids);
                    }
                }
            }
            Log("PASS");
        }catch(Exception e){Log(e.Message);Environment.ExitCode=1;}
        finally{host.Close();}
    }
}
