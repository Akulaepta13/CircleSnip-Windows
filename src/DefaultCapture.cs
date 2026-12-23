using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

static class DefaultCapture {
    const string Program="Krusofiya ScreenPick", Id="Krusofiya.ScreenPick.Clip", Protocol="ms-screenclip";
    const string Capabilities=@"Software\Krusofiya\ScreenPick\Capabilities";
    const string Settings="ms-settings:defaultapps";
    const int IsProtocol=0x1000, ProgId=20;
    [DllImport("shlwapi.dll",CharSet=CharSet.Unicode)]
    static extern int AssocQueryString(int flags,int query,string protocol,string verb,StringBuilder result,ref int length);

    internal static bool Installed(){
        try{
            using(var user=Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications"))
            using(var urls=Registry.CurrentUser.OpenSubKey(Capabilities+@"\URLAssociations"))
            using(var cmd=Registry.CurrentUser.OpenSubKey(@"Software\Classes\"+Id+@"\shell\open\command")){
                string expected="\""+System.Windows.Forms.Application.ExecutablePath+"\" --screenclip \"%1\"";
                return user!=null && urls!=null && cmd!=null &&
                    string.Equals(user.GetValue(Program) as string,Capabilities,StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(urls.GetValue(Protocol) as string,Id,StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(cmd.GetValue("") as string,expected,StringComparison.OrdinalIgnoreCase);
            }
        }catch(System.IO.IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
        catch(System.Security.SecurityException){return false;}
    }
    static bool Selected(){
        var result=new StringBuilder(256);
        int length=result.Capacity;
        return AssocQueryString(IsProtocol,ProgId,Protocol,null,result,ref length)==0 &&
            string.Equals(result.ToString(),Id,StringComparison.OrdinalIgnoreCase);
    }
    internal static void Bind(Window owner,Button button,TextBlock hint){
        Action refresh=delegate{
            bool selected=Selected();
            button.Content=selected?"Изменить выбор в Windows":"Выбрать в Windows";
            hint.Text=selected?"Windows открывает снимки экрана в ScreenPick.":
                "Чтобы открывать ScreenPick из других приложений, выберите его для MS-SCREENCLIP в Windows.";
            AutomationProperties.SetHelpText(button,hint.Text);
        };
        refresh();
        EventHandler check=delegate{refresh();};
        button.Loaded+=delegate{owner.Activated+=check;refresh();};
        button.Unloaded+=delegate{owner.Activated-=check;};
        button.Click+=delegate{
            try{
                Process.Start(new ProcessStartInfo(Settings+"?registeredAppUser="+Uri.EscapeDataString(Program)){UseShellExecute=true});
            }catch(System.ComponentModel.Win32Exception){
                try{Process.Start(new ProcessStartInfo(Settings){UseShellExecute=true});}
                catch(System.ComponentModel.Win32Exception){
                    hint.Text="Откройте «Приложения по умолчанию» в Windows и выберите ScreenPick для MS-SCREENCLIP.";
                }
            }
        };
    }
    // Only an interactive capture can be requested. Never act on query strings or callback URIs.
    internal static string ActionFor(string[] args){
        if(args.Length!=2 || args[0]!="--screenclip")return null;
        string op=args[1].Split('?','#')[0].TrimEnd('/');
        if(op.Equals("ms-screenclip:",StringComparison.OrdinalIgnoreCase) ||
           op.Equals("ms-screenclip://capture/image",StringComparison.OrdinalIgnoreCase))return "capture";
        return op.Equals("ms-screenclip://capture/video",StringComparison.OrdinalIgnoreCase)?"video":null;
    }
}
