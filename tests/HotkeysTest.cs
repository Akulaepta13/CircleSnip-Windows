using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;

internal static class HotkeysTest {
    static void Check(bool ok,string message) { if(!ok)throw new Exception(message); }

    [STAThread] static void Main() {
        var w1=new Window {ShowActivated=false,ShowInTaskbar=false};
        var w2=new Window {ShowActivated=false,ShowInTaskbar=false};
        Check(Hotkeys.Chord(Key.D7,ModifierKeys.Control|ModifierKeys.Alt)=="Ctrl+Alt+7","number key");
        Check(Hotkeys.Chord(Key.S,ModifierKeys.Control|ModifierKeys.Alt)=="Ctrl+Alt+S","layout-independent letter");
        Check(Hotkeys.Chord(Key.LeftShift,ModifierKeys.Shift|ModifierKeys.Control)==null,"modifier-only");
        Check(Hotkeys.Chord(Key.X,ModifierKeys.None)==null && Hotkeys.Chord(Key.F21,ModifierKeys.None)=="F21","typing guard");
        Check(Hotkeys.IsSnipping(Hotkeys.Chord(Key.T,ModifierKeys.Windows|ModifierKeys.Shift)) &&
              !Hotkeys.IsSnipping("Ctrl+Shift+T") && Hotkeys.IsSnipping(Hotkeys.Chord(Key.PrintScreen,ModifierKeys.None)),"conflict with built-ins");
        int events=0;
        Action activate=delegate { events++; };
        var watch=Stopwatch.StartNew();
        Check(Hotkeys.ShortcutFlag(0x52,false)==0 && Hotkeys.ShortcutFlag(0x52,true)!=0,"Pass recording to Windows without FFmpeg");
        foreach(int vk in new[]{0x53,0x54,0x2c})Check(Hotkeys.ShortcutFlag(vk,false)!=0,"Keep screenshot shortcuts");
        using(var a=new Hotkeys(w1,activate))
        using(var b=new Hotkeys(w2,activate)) {
            foreach(string s in new[]{"S","Shift+S","Ctrl+","Ctrl+A+B","Ctrl+Ctrl+S",
                                      "Ctrl+1,2","Ctrl+LeftCtrl","Win+RWin","Win+999","Ctrl+None"})
                Check(!a.Bind(s) && a.LastError==87 && a.Active=="","Bad input accepted: "+s);
            const string rare="Ctrl+Alt+Shift+F21",other="Ctrl+Alt+Shift+F22";
            Check(a.Bind("Shift + Control + alt + f21") && a.Active==rare,"Bind: "+a.LastError);
            Check(a.Bind(rare) && a.LastError==0,"Identical");
            Check(!a.Bind("Ctrl++") && a.Active==rare,"Invalid rebind");
            Check(b.Bind(other),"Second window: "+b.LastError);
            Check(!b.Bind(rare) && b.LastError==1409 && b.Active==other,"Occupied: "+b.LastError);
            Check(b.Bind("") && b.Active=="","Unbind");
            Check(a.Bind(other) && b.Bind(rare),"Release old registration");
            a.Dispose();
            Check(b.Bind(other),"Dispose did not release key");
            w2.Close();
            Check(b.Active=="","Closing the hidden window did not clear registration");
        }
        using(var c=new Hotkeys(w1,activate)) {
            Check(c.Bind("Ctrl+Alt+Shift+F22") && c.Bind(""),"Closed window retained registration");
            foreach(string s in new[]{"Win+Shift+S","PrtSc","Ctrl+Shift+S","Win+Shift+A"}) {
                bool ok=c.Bind(s);
                int error=c.LastError;
                string name=c.Active;
                Check(c.Bind(""),"Could not release "+s);
                Check(ok || error!=0,"Missing OS error");
                if(ok && s=="PrtSc")Check(name=="PrintScreen","Alias");
                Console.WriteLine("{0}: {1}",s,ok?"registered and released":("error "+error));
            }
        }
        w1.Close();
        Check(events==0,"Unexpected activation");
        Console.WriteLine("PASS no key presses, no visible windows, {0} ms",watch.ElapsedMilliseconds);
    }
}
