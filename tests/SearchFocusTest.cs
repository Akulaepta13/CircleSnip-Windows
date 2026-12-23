using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

// Run against a single idle copy. No query submission, clipboard access or saved screenshot.
static class SearchFocusTest {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string type,string title);
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int message,int key,int data);
    static string exe;
    const string Draft="Черновик  ";
    static void Key(byte vk,bool up){
        keybd_event(vk,0,(uint)((vk==91?1:0)+(up?2:0)),UIntPtr.Zero);
    }
    static void Pause(int ms){
        var t=Stopwatch.StartNew();
        do{Application.DoEvents();Thread.Sleep(2);}while(t.ElapsedMilliseconds<ms);
    }
    static IntPtr Window(string name){
        var h=FindWindow(null,name);
        if(h==IntPtr.Zero || !IsWindowVisible(h))return IntPtr.Zero;
        int pid;GetWindowThreadProcessId(h,out pid);
        try{using(var p=Process.GetProcessById(pid))
            return String.Equals(p.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase)?h:IntPtr.Zero;
        }catch(ArgumentException){return IntPtr.Zero;}
    }
    static void Check(bool ok,string msg){if(!ok)throw new InvalidOperationException(msg);}
    static bool Trial(Form chat,TextBox draft,int delay){
        draft.Text=Draft;draft.SelectionStart=Draft.Length;chat.Activate();draft.Focus();
        Pause(120);
        FixtureFocus.Activate(chat.Handle,new Point(chat.Left+80,chat.Top+80));
        Pause(100);draft.Focus();
        Check(GetForegroundWindow()==chat.Handle && draft.Focused && Control.ModifierKeys==Keys.None &&
            Control.MouseButtons==MouseButtons.None,"Test input not focused");
        string phases="";
        var t=Stopwatch.StartNew();
        Key(91,false);Key(16,false);Key(83,false);Key(83,true);Key(16,true);Key(91,true);
        int sent=0;
        bool ok=false;
        const string text="TEST1234TEST5678";
        IntPtr main=IntPtr.Zero;
        try{
            while(t.ElapsedMilliseconds<delay+2200){
                var temp=Window("ScreenPick · Кадр");
                main=Window("ScreenPick");
                var active=GetForegroundWindow();
                string at=active==chat.Handle?"D":active==IntPtr.Zero?"-":active==temp?"N":active==main?"W":"?";
                if(!phases.EndsWith(at,StringComparison.Ordinal))phases+=" "+t.ElapsedMilliseconds+at;
                if(sent<text.Length && t.ElapsedMilliseconds>=delay+sent*55 && active!=IntPtr.Zero){
                    Check(at=="D" || at=="N" || at=="W","Unexpected foreground");
                    Check(Control.ModifierKeys==Keys.None,"Modifier held");
                    byte vk=(byte)text[sent++];
                    Key(vk,false);Key(vk,true);
                }
                if(temp==IntPtr.Zero && main!=IntPtr.Zero && sent==text.Length && t.ElapsedMilliseconds>delay+1050)break;
                Pause(5);
            }
            Pause(130);
            Check(main!=IntPtr.Zero,"No ScreenPick window");
            var root=AutomationElement.FromHandle(main);
            var query=root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"query"));
            Check(query!=null,"No search field");
            var actual=((ValuePattern)query.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
            bool focused=GetForegroundWindow()==main && query.Current.HasKeyboardFocus;
            string typed=actual.ToUpperInvariant();
            ok=(typed==text || typed=="ЕУЫЕ1234ЕУЫЕ5678") && draft.Text==Draft && focused;
            Console.WriteLine("{0} delay={1}, draft change={2}, query={3}/{4}, focus={5}, phases:{6}",
                ok?"PASS":"FAIL",delay,draft.Text.Length-Draft.Length,actual.Length,text.Length,focused,phases);
        }finally{
            if(main!=IntPtr.Zero && main==GetForegroundWindow()){Key(27,false);Key(27,true);}
            else if(main!=IntPtr.Zero){PostMessage(main,256,27,0);PostMessage(main,257,27,0);}
            Pause(620);
        }
        bool restored=GetForegroundWindow()==chat.Handle && draft.Focused && draft.Text==Draft;
        Console.WriteLine("Esc restored draft focus: "+restored);
        return ok && restored;
    }
    [STAThread] static int Main(string[] args){
        if(args.Length<2)return 2;
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        exe=System.IO.Path.GetFullPath(args[0]);
        using(var chat=new Form{Text="ScreenPick · Проверка ввода",FormBorderStyle=FormBorderStyle.None,
            StartPosition=FormStartPosition.Manual,Bounds=Screen.PrimaryScreen.Bounds,BackColor=Color.FromArgb(20,32,48)}){
            var draft=new TextBox{Width=520,Font=new Font("Segoe UI",18),Text=Draft};
            draft.Location=new Point((chat.Width-draft.Width)/2,chat.Height/2);
            chat.Controls.Add(draft);
            chat.TopMost=true;chat.Show();Pause(120);chat.TopMost=false;
            try{
                int failed=0;
                for(int i=1;i<args.Length;i++){
                    if(!Trial(chat,draft,Int32.Parse(args[i])))failed++;
                }
                return failed==0?0:1;
            }catch(Exception ex){Console.Error.WriteLine(ex.Message);return 2;}
        }
    }
}
