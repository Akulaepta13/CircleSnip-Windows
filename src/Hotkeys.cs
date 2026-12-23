using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

internal sealed class Hotkeys : Forms.NativeWindow, IDisposable {
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool UnregisterHotKey(IntPtr hwnd,int id);

    const int HotkeyMessage=0x0312,FirstId=0x4353;
    const uint NoRepeat=0x4000;
    readonly Window window;
    readonly Dispatcher dispatcher=Dispatcher.CurrentDispatcher;
    readonly IntPtr hwnd;
    readonly Action activate;
    int id;
    bool disposed;

    internal string Active {get;private set;}
    internal int LastError {get;private set;}
    internal Action<string> Assigning {get;set;}

    internal Hotkeys(Window host,Action activate) {
        if(activate==null)throw new ArgumentNullException("activate");
        this.activate=activate;
        window=host;
        CreateHandle(new Forms.CreateParams{Parent=new IntPtr(-3)});
        hwnd=Handle;
        if(window!=null)window.Closed+=Closed;
        Active="";
    }

    protected override void WndProc(ref Forms.Message msg) {
        if(msg.Msg==HotkeyMessage && id!=0 && msg.WParam==(IntPtr)id && !disposed){
            if(Assigning!=null)Assigning(Active);else activate();
        }
        else base.WndProc(ref msg);
    }

    // Examples: Win+Shift+S, PrintScreen, Ctrl+Shift+S, Alt+F9, Ctrl+1.
    static bool Parse(string gesture,out uint mods,out uint vk,out string name) {
        mods=vk=0;
        name="";
        string[] parts=gesture.Split('+');
        for(int i=0;i<parts.Length-1;i++) {
            uint bit;
            switch(parts[i].Trim().ToUpperInvariant()) {
                case "ALT":bit=1;break;
                case "CTRL":case "CONTROL":bit=2;break;
                case "SHIFT":bit=4;break;
                case "WIN":case "WINDOWS":bit=8;break;
                default:return false;
            }
            if((mods&bit)!=0)return false;
            mods|=bit;
        }
        string last=parts[parts.Length-1].Trim().ToUpperInvariant();
        if(last=="PRTSC" || last=="PRTSCN")last="PRINTSCREEN";
        if(last.Length==1 && last[0]>='0' && last[0]<='9')last="D"+last;
        Key key;
        if(last.Length==0 || !char.IsLetter(last[0]) || last.Contains(",") ||
           !Enum.TryParse(last,true,out key) || key==Key.LWin || key==Key.RWin ||
           (key>=Key.LeftShift && key<=Key.RightAlt))return false;
        name=Format(key,mods);
        if(name==null)return false;
        vk=(uint)KeyInterop.VirtualKeyFromKey(key);
        return vk!=0;
    }
    static string Format(Key key,uint mods){
        if((mods&11)==0 && key!=Key.PrintScreen && (key<Key.F1 || key>Key.F24))return null;
        string keyName=key==Key.PrintScreen?"PrintScreen":
            key>=Key.D0 && key<=Key.D9?key.ToString().Substring(1):key.ToString();
        return ((mods&8)!=0?"Win+":"")+((mods&2)!=0?"Ctrl+":"")+
             ((mods&1)!=0?"Alt+":"")+((mods&4)!=0?"Shift+":"")+keyName;
    }

    internal static string Chord(Key key,ModifierKeys modifiers){
        if(key==Key.LWin || key==Key.RWin || (key>=Key.LeftShift && key<=Key.RightAlt) ||
           KeyInterop.VirtualKeyFromKey(key)==0)return null;
        return Format(key,(uint)modifiers);
    }
    internal static bool IsSnipping(string value){
        return value=="PrintScreen" || value=="Win+Shift+S" || value=="Win+Shift+R" || value=="Win+Shift+T";
    }
    internal bool Bind(string gesture) {
        dispatcher.VerifyAccess();
        if(disposed)throw new ObjectDisposedException("Hotkeys");
        LastError=0;
        int next=0;
        string name="";
        if(!string.IsNullOrWhiteSpace(gesture)) {
            uint mods,key;
            if(!Parse(gesture,out mods,out key,out name)){LastError=87;return false;}
            if(name==Active)return true;
            // Use a second ID so a failed change leaves the previous binding intact.
            next=id==FirstId?FirstId+1:FirstId;
            if(!RegisterHotKey(hwnd,next,mods|NoRepeat,key)) {
                LastError=Marshal.GetLastWin32Error();
                return false;
            }
        }
        if(id!=0 && !UnregisterHotKey(hwnd,id)) {
            LastError=Marshal.GetLastWin32Error();
            if(next!=0)UnregisterHotKey(hwnd,next);
            return false;
        }
        id=next;
        Active=name;
        return true;
    }

    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int type,ShortcutFilter filter,IntPtr module,uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr handle);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr handle,int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
    delegate IntPtr ShortcutFilter(int code,IntPtr message,IntPtr data);
    ShortcutFilter filter;
    IntPtr hook;
    Action<string> snip;
    internal Func<bool> Cancel {get;set;}
    internal bool VideoKey {get;set;}
    int held;
    const int Shot=0x53,Video=0x52,Text=0x54,Print=0x2c;
    static bool Down(int vk){return GetAsyncKeyState(vk)<0;}
    static string SnipName(int vk){
        return vk==Print?"PrintScreen":vk==Video?"Win+Shift+R":vk==Text?"Win+Shift+T":"Win+Shift+S";
    }
    internal static int ShortcutFlag(int vk,bool video){
        return vk==Shot?1:vk==Video && video?2:vk==Print?4:vk==Text?8:vk==27?16:0;
    }
    // Only match unmodified PrintScreen and the three Snipping Tool chords.
    IntPtr MatchShortcut(int code,IntPtr message,IntPtr data){
        if(code==0 && snip!=null && !disposed){
            int vk=Marshal.ReadInt32(data);
            int flag=ShortcutFlag(vk,VideoKey);
            bool up=message==(IntPtr)0x101 || message==(IntPtr)0x105;
            if((held&flag)!=0){
                if(up)held&=~flag;
                return (IntPtr)1;
            }
            if(vk==27){
                if(!up && Cancel!=null && Cancel()){held|=flag;return (IntPtr)1;}
            }else if(flag!=0 && !up && !Down(0x11) && !Down(0x12)){
                bool win=Down(0x5b)||Down(0x5c),shift=Down(0x10);
                if(vk==Print?!win&&!shift:win&&shift){
                    held|=flag;
                    QueueShortcut(vk);
                    return (IntPtr)1;
                }
            }
        }
        return CallNextHookEx(hook,code,message,data);
    }
    void QueueShortcut(int vk){
        dispatcher.BeginInvoke((Action)delegate{
            if(disposed || snip==null)return;
            if(Assigning!=null)Assigning(SnipName(vk));else snip(SnipName(vk));
        },DispatcherPriority.Normal);
    }
    internal bool Snipping(Action<string> action){
        dispatcher.VerifyAccess();
        if(action==null){
            snip=null;held=0;
            if(hook!=IntPtr.Zero && UnhookWindowsHookEx(hook))hook=IntPtr.Zero;
            return hook==IntPtr.Zero;
        }
        if(disposed)return false;
        if(hook==IntPtr.Zero){
            filter=MatchShortcut;
            hook=SetWindowsHookEx(13,filter,GetModuleHandle(null),0);
        }
        if(hook==IntPtr.Zero){LastError=Marshal.GetLastWin32Error();return false;}
        snip=action;return true;
    }

    void Closed(object sender,EventArgs args){Dispose();}
    public void Dispose() {
        if(disposed)return;
        dispatcher.VerifyAccess();
        disposed=true;
        Snipping(null);
        if(window!=null)window.Closed-=Closed;
        if(id!=0 && !UnregisterHotKey(hwnd,id))LastError=Marshal.GetLastWin32Error();
        DestroyHandle();
        id=0;
        Active="";
    }
}
