using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

static class LensCheck {
    static void Check(bool ok,string message) { if(!ok)throw new Exception(message); }
    static byte[] TestImage() {
        using(var bmp=new Bitmap(660,310))
        using(var g=Graphics.FromImage(bmp))
        using(var font=new Font("Arial",23,System.Drawing.FontStyle.Bold))
        using(var ms=new MemoryStream()){
            g.Clear(Color.White);
            g.FillEllipse(Brushes.SteelBlue,235,14,180,180);
            g.DrawString("CIRCLESNIP   LENS   TEST",font,Brushes.Black,98,210);
            bmp.Save(ms,ImageFormat.Png);
            return ms.ToArray();
        }
    }
    static void Unit(byte[] png) {
        using(var body=GoogleLens.Body(png,"Probe")){
            Check(body.Position==0,"body position");
            var data=body.ToArray();
            string all=Encoding.ASCII.GetString(data);
            Check(all.StartsWith("--Probe\r\nContent-Disposition: form-data; name=\"encoded_image\"; filename=\"fragment.png\"\r\nContent-Type: image/png\r\n\r\n"),"multipart header");
            Check(all.EndsWith("\r\n--Probe--\r\n"),"multipart tail");
            int start=all.IndexOf("\r\n\r\n",StringComparison.Ordinal)+4;
            Check(data.Length==start+png.Length+"\r\n--Probe--\r\n".Length,"multipart length");
            for(int i=0;i<png.Length;i++)Check(data[start+i]==png[i],"modified PNG");
        }
        foreach(var invalid in new[]{null,new byte[0],new byte[64]}) {
            try{GoogleLens.Body(invalid,"Probe");throw new Exception("invalid PNG accepted");}
            catch(ArgumentException){}
        }
        foreach(var bad in new[]{null,"","http://lens.google.com/search","https://lens.google.com.evil.invalid",
            "https://lens.google.com:8080/upload","https://evil.invalid@www.google.com","file:///c:/file"})
            Check(!GoogleLens.Allowed(bad),"unexpected host");
        Check(GoogleLens.Allowed(GoogleLens.Upload) && GoogleLens.Allowed(GoogleLens.Manual),"unreachable Google URL");
        Check(!GoogleLens.IsResult(GoogleLens.Upload) && !GoogleLens.IsResult(GoogleLens.Manual) &&
              !GoogleLens.IsResult("https://www.google.com/sorry/?continue=x"),"false positive Lens");
        Check(GoogleLens.IsResult("https://lens.google.com/search?p=example"),"Lens result");
        Check(GoogleLens.IsResult("https://www.google.com/search?vsrid=example&hl=ru") &&
              GoogleLens.IsResult("https://www.google.com/search?hl=ru&lns_mode=example"),"Google results");
        foreach(var query in new[]{"q=test","q=vsrid=test","vsrid=","lns_mode=","q=x%26vsrid=test"})
            Check(!GoogleLens.IsResult("https://www.google.com/search?"+query),"ordinary text search");
        Console.WriteLine("PASS offline multipart and URL checks. Synthetic image size {0} bytes.",png.Length);
    }
    [STAThread] static int Main(string[] args) {
        byte[] png=TestImage();
        Unit(png);
        if(args.Length==0)return 0;
        bool manual=args[0]=="--manual";
        Check(manual || args[0]=="--live","unknown switch");
        var app=new Application();
        var view=new WebView2CompositionControl {Focusable=false,IsHitTestVisible=false};
        var win=new Window {Title="CircleSnip · проверка Google Lens",Width=610,Height=760,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Content=view,ShowActivated=false};
        int status=1;
        win.Closed+=delegate{view.Dispose();};
        win.Loaded+=async delegate {
            try{
                var profile=Path.Combine(Path.GetTempPath(),"CircleSnip-Lens-Check-"+Guid.NewGuid().ToString("N"));
                var env=await CoreWebView2Environment.CreateAsync(null,profile);
                await view.EnsureCoreWebView2Async(env);
                var core=view.CoreWebView2;
                core.IsMuted=true;
                core.Settings.AreHostObjectsAllowed=false;
                core.Settings.IsWebMessageEnabled=false;
                core.NewWindowRequested+=(s,e)=>e.Handled=true;
                core.LaunchingExternalUriScheme+=(s,e)=>e.Cancel=true;
                var completed=new TaskCompletionSource<bool>();
                ulong nav=0;
                string expected=manual?GoogleLens.Manual:GoogleLens.Upload;
                core.NavigationStarting+=(s,e)=>{
                    if(nav==0 && e.Uri==expected)nav=e.NavigationId;
                    e.Cancel=!GoogleLens.Allowed(e.Uri);
                    Console.WriteLine("Navigation {0}, redirect {1}, allowed {2}, initial {3}, path {4}, initiated {5}",
                        e.NavigationId,e.IsRedirected,!e.Cancel,e.NavigationId==nav,
                        e.Cancel?"(blocked)":new Uri(e.Uri).GetLeftPart(UriPartial.Path),e.IsUserInitiated);
                    if(!e.Cancel)foreach(var field in new Uri(e.Uri).Query.TrimStart('?').Split('&')){
                        int sep=field.IndexOf('=');
                        if(sep>0 && sep<24)Console.WriteLine("Key: "+field.Substring(0,sep));
                    }
                    if(e.Cancel)completed.TrySetResult(false);
                };
                core.NavigationCompleted+=(s,e)=>{
                    if(e.NavigationId==0)return;
                    Console.WriteLine("Completed {0} {1} {2}",e.NavigationId,e.HttpStatusCode,e.WebErrorStatus);
                    completed.TrySetResult(e.IsSuccess && e.HttpStatusCode==200);
                };
                if(manual)core.Navigate(expected);
                else GoogleLens.Post(core,png);
                Check(await Task.WhenAny(completed.Task,Task.Delay(22000))==completed.Task,"Navigation timeout");
                await Task.Delay(1800);
                Check(GoogleLens.Allowed(core.Source),"No Google page");
                var current=new Uri(core.Source);
                Console.WriteLine("Final page: {0} | {1}",current.GetLeftPart(UriPartial.Path),core.DocumentTitle);
                var probe=await core.ExecuteScriptAsync(@"({
                    images:document.images.length,
                    blocked:!!document.querySelector('form[action*=""sorry""],#captcha-form,#recaptcha'),
                    lensText:/объектив|визуальн|точные совпадения|visual matches|google lens/i.test(document.body.innerText),
                    sample:/circlesnip/i.test(document.body.innerText),
                    chooser:!!document.querySelector('input[type=file],[aria-label*=""картинке""],[aria-label*=""изображению""],[aria-label*=""Search by image""]')})");
                Console.WriteLine(probe);
                Check(completed.Task.Result && nav!=0,"Google navigation failed");
                Check(!probe.Contains("\"blocked\":true"),"Google verification");
                if(manual)Check(probe.Contains("\"chooser\":true"),"Missing image chooser");
                else {
                    Check(GoogleLens.IsResult(core.Source),"Not a Lens result");
                    Check(probe.Contains("\"lensText\":true") || probe.Contains("\"sample\":true"),"Missing Lens content");
                }
                status=0;
            }catch(Exception e){Console.WriteLine(e.Message);}
            finally{win.Close();}
        };
        app.Run(win);
        return status;
    }
}
