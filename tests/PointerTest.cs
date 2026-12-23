using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CursorPoint=System.Drawing.Point;
using Forms=System.Windows.Forms;

// Interactive PREVIEW test. Only run with a free desktop.
// Use the gesture handlers directly on a rendered fixture. No Capture, Setup,
// user settings, global hotkeys, clipboard, WebView or desktop screenshots.
sealed partial class Motion {
    static readonly string LogPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"pointer.log");
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(CursorPoint point);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags,int x,int y,int data,UIntPtr extra);
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    string error;
    bool testStarted;
    IntPtr testHandle;
    CursorPoint lastPoint;
    const uint RightDown=8,MiddleDown=32,WheelFlag=0x800;
    const byte ShiftKey=0x10,CtrlKey=0x11,AltKey=0x12;

    static void Require(bool ok,string what){
        if(!ok)throw new Exception(what);
    }
    static void Check(bool ok,string what){
        Require(ok,what);
        File.AppendAllText(LogPath,"PASS "+what+Environment.NewLine);
    }
    void Guard(){
        Require(privateMode && boot==null && host.IsVisible && GetForegroundWindow()==testHandle,
            "Test window no longer active or local");
        Require(Forms.Cursor.Position==lastPoint && WindowFromPoint(lastPoint)==testHandle,
            "Pointer moved or another window is on top");
    }
    async Task MoveTo(Point pixel){
        Guard();
        Point screen=host.PointToScreen(View(pixel));
        var target=new CursorPoint((int)Math.Round(screen.X),(int)Math.Round(screen.Y));
        Require(WindowFromPoint(target)==testHandle,"Target outside the test window");
        Forms.Cursor.Position=lastPoint=target;
        await Task.Delay(42);
        Guard();
    }
    static void MouseEvent(uint flags,int delta=0){
        mouse_event(flags,0,0,delta,UIntPtr.Zero);
    }
    static void KeyEvent(byte key,bool up){
        keybd_event(key,0,(up?2u:0u)|(key>=0x25 && key<=0x28?1u:0u),UIntPtr.Zero);
    }
    async Task Drag(uint button,Point end,bool alt=false,bool twice=false){
        Guard();
        Require(Keyboard.Modifiers==ModifierKeys.None && Forms.Control.MouseButtons==Forms.MouseButtons.None,
            "Release modifiers and buttons before the gesture");
        if(twice){
            MouseEvent(button);MouseEvent(button*2);
            await Task.Delay(42);
            Guard();
        }
        if(alt)KeyEvent(AltKey,false);
        try{
            MouseEvent(button);
            try{
                await Task.Delay(36);
                Guard();
                Require(dragging && Mouse.Captured==host,"Gesture did not capture the mouse");
                await MoveTo(end);
            }finally{MouseEvent(button*2);}
        }finally{if(alt)KeyEvent(AltKey,true);}
        await Task.Delay(60);
        Guard();
        Require(!dragging && Mouse.Captured==null,"Gesture did not release the mouse");
    }
    async Task Arrow(Key key,bool ctrl=false){
        Guard();
        Require(input.IsKeyboardFocusWithin && Keyboard.Modifiers==ModifierKeys.None,"No query focus or modifier held");
        var vk=(byte)KeyInterop.VirtualKeyFromKey(key);
        KeyEvent(ShiftKey,false);
        if(ctrl)KeyEvent(CtrlKey,false);
        KeyEvent(vk,false);KeyEvent(vk,true);
        if(ctrl)KeyEvent(CtrlKey,true);
        KeyEvent(ShiftKey,true);
        await Task.Delay(36);
    }
    static BitmapSource Fixture(){
        var visual=new DrawingVisual();
        using(var g=visual.RenderOpen()){
            g.DrawRectangle(new LinearGradientBrush(Color.FromRgb(32,51,81),Color.FromRgb(123,161,177),73),null,new Rect(0,0,1920,1080));
            g.DrawRoundedRectangle(Brushes.WhiteSmoke,null,new Rect(310,330,1190,380),36,36);
            g.DrawText(new FormattedText("Windows Search",CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,new Typeface("Segoe UI"),72,Brushes.Black,1.0),new Point(390,410));
            g.DrawEllipse(Brushes.DodgerBlue,null,new Point(1230,534),93,93);
        }
        var image=new RenderTargetBitmap(1920,1080,96,96,PixelFormats.Pbgra32);
        image.Render(visual);
        var frame=new FormatConvertedBitmap(image,PixelFormats.Bgr32,null,0);
        frame.Freeze();return frame;
    }
    static Point Letter(OcrWord word,double pos){
        var b=word.Bounds;
        return new Point(b.Left+b.Width*pos/word.Text.Length,b.Top+b.Height*.5);
    }
    async Task CheckZoom(){
        await MoveTo(new Point(1188,542));
        var p=Mouse.GetPosition(host);var before=Pixel(p);
        MouseEvent(WheelFlag,120);
        await Task.Delay(60);
        Guard();
        Check(Math.Abs(zoom-1.14)<.001 && (Pixel(p)-before).Length<.01,"wheel zoom anchored at cursor");
        await Drag(MiddleDown,new Point(1252,578));
        Check((Pixel(Mouse.GetPosition(host))-before).Length<1 && !pan,"middle drag carries image with cursor");
        MouseEvent(WheelFlag,-120);
        await Task.Delay(60);
        Guard();
        Check(zoom==1 && panX==0 && panY==0,"wheel returns to native scale");
    }
    async Task CheckText(List<OcrWord> result){
        var first=result.FirstOrDefault(w=>w.Text=="Windows");
        var second=result.FirstOrDefault(w=>w.Text=="Search");
        Check(first!=null && second!=null,"local OCR • "+OcrSelection.Join(result));
        await MoveTo(Letter(first,1.4));
        Check(host.Cursor==Cursors.IBeam && hover.Parent==ink && hover.Width>=View(first.Bounds).Width,"hover word hint");
        await Drag(RightDown,Letter(first,3.6));
        Check(!byWord && !forced && picked=="ind" && region.IsEmpty,"right drag by character • "+picked);
        ClearSelection();
        await MoveTo(Letter(first,5.3));
        await Drag(RightDown,Letter(second,2.5),twice:true);
        Check(byWord && picked=="Windows Search" && region.IsEmpty,"double right drag by word • "+picked);
        ClearSelection();
        await MoveTo(new Point(1170,568));
        Check(hover.Parent==null && host.Cursor==Cursors.Cross,"hint gone away from word");

        SelectMode("type");
        await MoveTo(Letter(second,2));
        await Drag(RightDown,Letter(second,2));
        Check(picked=="Search" && tips.Children.Count==1,"explicit text mode selects whole word");
        SelectMode("frame");
        var delay=new TaskCompletionSource<List<OcrWord>>();
        recognition=delay.Task;words=new List<OcrWord>();ReadWords(version,recognition);
        await MoveTo(Letter(second,1.3));
        await Drag(RightDown,Letter(second,4.7)+new Vector(0,10));
        await Task.Delay(140);
        Check(!region.IsEmpty && picked==null && tips.Children.Count==0 && !showing,"waiting for late OCR after release");
        delay.SetResult(result);
        await Task.Delay(75);
        Check(picked=="earc" && region.IsEmpty,"late OCR resolves original gesture • "+picked);
        ClearSelection();
        await MoveTo(Letter(first,2.5));
        await Drag(RightDown,new Point(984,630),alt:true);
        Check(forced && photo && picked==null && !region.IsEmpty && tips.Children.Count==1 && boot==null,
            "Alt + right drag starts a frame on text and stays local");
        ClearSelection();
    }
    async Task CheckActivation(){
        Guard();
        KeyEvent(ShiftKey,false);
        try{
            await Task.Delay(50);Guard();
            shortcut="Ctrl+Shift+F8";fromShortcut=true;
            StartFrame(Fixture());fromShortcut=false;
            Check(!shiftReady,"Shift from activation cannot open the editor");
        }finally{KeyEvent(ShiftKey,true);}
        await Task.Delay(70);Guard();
        Check(shiftReady,"Shift rearmed on release");
        OpenPrefs();await Task.Delay(180);
        Require(PrefsOpen && preferences.IsActive,"Preferences not focused");
        KeyEvent(0x1b,false);
        try{
            await Task.Delay(100);Guard();
            KeyEvent(0x1b,false);
            await Task.Delay(45);
            Check(!PrefsOpen && host.IsVisible && frozen!=null,"held Escape closes one layer only");
        }finally{KeyEvent(0x1b,true);}
        await Task.Delay(65);Guard();
        KeyEvent(0x1b,false);KeyEvent(0x1b,true);
        await Task.Delay(490);
        Check(!host.IsVisible && frozen==null,"second Escape dismisses capture");
        StartFrame(Fixture());host.Show();host.Activate();input.Focus();Keyboard.Focus(input);
        await Task.Delay(180);Guard();
    }
    async Task CheckKeyboard(CursorPoint origin){
        await MoveTo(new Point(960,540));
        await Arrow(Key.Right);await Arrow(Key.Down);
        Check(!photo && Math.Abs(region.Width-1)<.001 && Math.Abs(region.Height-1)<.001,"Shift + arrows step one image pixel");
        await Arrow(Key.Right,true);await Arrow(Key.Down,true);
        Check(Math.Abs(region.Width-11)<.001 && Math.Abs(region.Height-11)<.001,"Ctrl + Shift + arrows step ten image pixels");
        await Arrow(Key.Left);await Arrow(Key.Up);
        Check(Math.Abs(region.Width-10)<.001 && Math.Abs(region.Height-10)<.001,"reverse direction shrinks selection");
        Guard();
        if(WindowFromPoint(origin)==testHandle)Forms.Cursor.Position=lastPoint=origin;
        Guard();
        Require(input.IsKeyboardFocusWithin && input.Text.Length==0 && !photo && !dragging && Keyboard.Modifiers==ModifierKeys.None,
            "Unexpected state before Enter");
        KeyEvent(0x0d,false);KeyEvent(0x0d,true);
        await Task.Delay(270);
        var editor=Application.Current.Windows.Cast<Window>().SingleOrDefault(w=>w!=host && w.IsVisible);
        Check(editor!=null && !host.IsVisible && frozen==null,"Enter opens the local editor");
        var size=(TextBlock)editor.FindName("size");
        Check(size!=null && size.Text=="10 × 10 px","editor pixel dimensions • "+(size==null?"missing":size.Text));
    }
    async void Inspect(){
        if(testStarted)return;
        testStarted=true;
        File.WriteAllText(LogPath,"");
        CursorPoint origin=lastPoint=Forms.Cursor.Position;
        try{
            desktop=true;privateMode=true;preload.IsChecked=false;
            testHandle=new WindowInteropHelper(host).Handle;
            InitGestures();StartFrame(Fixture());
            input.Focus();Keyboard.Focus(input);
            await Task.Delay(420);
            Guard();
            Require(await Task.WhenAny(recognition,Task.Delay(3500))==recognition,"Local OCR timeout");
            var result=await recognition;
            await CheckZoom();
            await CheckText(result);
            await CheckActivation();
            await CheckKeyboard(origin);
            Check(error==null && privateMode && boot==null && web==null,"no WebView");
            File.AppendAllText(LogPath,"ALL PASS");
        }catch(Exception e){File.AppendAllText(LogPath,e.ToString());Environment.ExitCode=1;}
        finally{
            if(GetForegroundWindow()==testHandle && Forms.Cursor.Position==lastPoint && WindowFromPoint(origin)==testHandle)
                Forms.Cursor.Position=origin;
            foreach(Window w in Application.Current.Windows.Cast<Window>().ToArray())if(w!=host)w.Close();
            if(!closed)host.Close();
        }
    }
}
