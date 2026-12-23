using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Input;
using Drawing=System.Drawing;

sealed partial class Motion {
    static readonly string LogPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test.log");
    string error;
    bool inspecting;
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr handle,IntPtr hdc,int flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,[Out]int[] r);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Drawing.Point p);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint x,uint y,int data,UIntPtr extra);
    async Task ReleaseLens(BitmapSource fixture){
        var window=new WindowInteropHelper(host).Handle;
        var origin=System.Windows.Forms.Cursor.Position;
        var start=host.PointToScreen(View(new Point(1000,411)));
        var end=host.PointToScreen(View(new Point(1310,716)));
        var a=new Drawing.Point((int)Math.Round(start.X),(int)Math.Round(start.Y));
        var b=new Drawing.Point((int)Math.Round(end.X),(int)Math.Round(end.Y));
        Check(frozen==fixture && !showing && WindowFromPoint(a)==window && WindowFromPoint(b)==window &&
            GetForegroundWindow()==window && Keyboard.Modifiers==ModifierKeys.None &&
            System.Windows.Forms.Control.MouseButtons==System.Windows.Forms.MouseButtons.None,"neutral Lens target");
        System.Windows.Forms.Cursor.Position=a;
        await Task.Delay(50);
        Check(GetForegroundWindow()==window && System.Windows.Forms.Cursor.Position==a && WindowFromPoint(a)==window,"Lens pointer");
        mouse_event(8,0,0,0,UIntPtr.Zero);
        try{
            await Task.Delay(50);
            Check(dragging && frozen==fixture && Mouse.Captured==host && GetForegroundWindow()==window,"right capture");
            System.Windows.Forms.Cursor.Position=b;
            await Task.Delay(120);
            Check(!showing && dragging && region.Width>=309 && region.Width<=311,"no upload on drag");
            Snap("lens-drag");
        }finally{mouse_event(16,0,0,0,UIntPtr.Zero);}
        await Task.Delay(95);
        if(System.Windows.Forms.Cursor.Position==b)System.Windows.Forms.Cursor.Position=origin;
    }
    void Snap(string name){
        int[] bounds=new int[4];
        var hwnd=new WindowInteropHelper(host).Handle;GetWindowRect(hwnd,bounds);
        using(var bmp=new Drawing.Bitmap(bounds[2]-bounds[0],bounds[3]-bounds[1])){
            using(var g=Drawing.Graphics.FromImage(bmp)){
                var dc=g.GetHdc();bool ok=PrintWindow(hwnd,dc,2);g.ReleaseHdc(dc);
                if(!ok)throw new Exception("PrintWindow");
            }
            bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png"),Drawing.Imaging.ImageFormat.Png);
        }
    }
    static void Check(bool ok,string name){
        if(!ok)throw new Exception(name);
        File.AppendAllText(LogPath,"PASS "+name+Environment.NewLine);
    }
    async void Inspect(){
        if(inspecting)return;
        inspecting=true;
        File.WriteAllText(LogPath,"");
        try{
            var visual=new DrawingVisual();
            using(var g=visual.RenderOpen()){
                g.DrawRectangle(new LinearGradientBrush(Color.FromRgb(32,51,81),Color.FromRgb(123,161,177),73),null,new Rect(0,0,1920,1080));
                g.DrawRoundedRectangle(Brushes.WhiteSmoke,null,new Rect(316,350,1040,380),36,36);
                g.DrawText(new FormattedText("Привет Windows",System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"),65,Brushes.Black,1.0),new Point(390,411));
                g.DrawEllipse(Brushes.DodgerBlue,null,new Point(1160,557),93,93);
            }
            var image=new RenderTargetBitmap(1920,1080,96,96,PixelFormats.Pbgra32);
            image.Render(visual);image.Freeze();
            desktop=true;
            Setup();
            var source=new FormatConvertedBitmap(image,PixelFormats.Bgr32,null,0);source.Freeze();
            StartFrame(source);
            EnterBar();
            await Task.Delay(330);
            Snap("scene");
            words=await recognition;
            var suggested=ObjectBounds.Suggest(source,new Point(1160,557));
            Check(suggested.Contains(new Point(1160,557)) && suggested.Width>184 && suggested.Width<240,"local object suggestion");
            Check(ObjectBounds.Suggest(source,new Point(50,50)).IsEmpty,"reject unbounded background");
            foreach(var corner in new[]{new Point(),new Point(1919,1079),new Point(160,700)}){
                var local=ObjectBounds.Around(source,corner);
                Check(local.Contains(corner) && local.Width<=384 && local.Right<=1920 && local.Bottom<=1080,"ambiguous click is bounded");
            }
            for(int x=115;x<=435;x+=80){
                var scene=new DrawingVisual();
                using(var d=scene.RenderOpen()){
                    d.DrawRectangle(Brushes.Navy,null,new Rect(0,0,690,340));
                    for(int col=0;col<680;col+=19)d.DrawRectangle(Brushes.DarkSlateBlue,null,new Rect(col,0,5,340));
                    d.DrawEllipse(new LinearGradientBrush(Colors.DeepSkyBlue,Colors.LightGreen,0),null,new Point(x,152),72,56);
                    d.DrawEllipse(Brushes.DeepSkyBlue,null,new Point(x+116,152),30,31);
                    d.DrawEllipse(Brushes.WhiteSmoke,null,new Point(x+23,131),18,9);
                }
                var sample=new RenderTargetBitmap(690,340,96,96,PixelFormats.Pbgra32);
                sample.Render(scene);sample.Freeze();
                var candidate=ObjectBounds.Suggest(sample,new Point(x,152));
                Check(candidate.Width>=144 && candidate.Width<170 && candidate.Height>112 && !candidate.Contains(new Point(x+116,152)),"gradient object in moving scene "+x);
            }
            Check(words.Count>=2 && boot==null && web==null,"local OCR no WebView");
            anchor=new Point(words[0].Bounds.X+7,words[0].Bounds.Y+6);pointer=View(anchor);photo=true;
            Check(IsText(),"right button begins on text");
            altReady=false;
            Check(!ForcePhoto(ModifierKeys.Alt),"ignore Alt left over from activation");
            ReleaseModifier(System.Windows.Input.Key.LeftAlt);
            Check(ForcePhoto(ModifierKeys.Alt),"new Alt accepted");
            heldButton=MouseButton.Right;
            dragging=true;
            EndDrag(host,new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left));
            Check(dragging && boot==null,"release of second button ignored");
            dragging=false;
            forced=true;Check(!IsText(),"Alt forces region");
            forced=false;
            SelectText(OcrSelection.Select(words,anchor,anchor,false));
            Check(!string.IsNullOrWhiteSpace(picked) && boot==null,"text actions stay offline");
            input.Focus();Keyboard.Focus(input);
            var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(host),0,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent};
            input.RaiseEvent(key);
            Check(key.Handled && boot==null && !showing,"Enter cannot submit picked word");
            var actionsPanel=(WrapPanel)((Border)tips.Children[0]).Child;
            ((Button)actionsPanel.Children[0]).Focus();
            var controlKey=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(host),0,Key.Enter);
            GestureKeys(host,controlKey);
            Check(!controlKey.Handled && boot==null,"focus on Copy does not submit search");
            input.Focus();
            await Task.Delay(400);Snap("text");
            region=new Rect(385,411,777,201);
            var part=Crop(source,region);
            Check(part.PixelWidth==777 && part.PixelHeight==201 && part.IsFrozen && Encode(part).Length>500,"PNG crop exact size");
            zoom=1.37;panX=-30;panY=-71;Check((Pixel(View(anchor))-anchor).Length<.001,"scaled coordinates");
            zoom=1;panX=panY=0;
            modifying=true;
            Check(HitGrip(View(new Point(385,500)))==Left && HitGrip(View(new Point(1162,500)))==Right &&
                HitGrip(View(new Point(600,411)))==Up && HitGrip(View(new Point(600,612)))==Down,"all four edges");
            region=new Rect(1000,411,310,305);
            tips.Children.Clear();DrawFrame();await Task.Delay(180);
            Check(boot==null && tips.Children.Count==0 && !showing,"drag before release is offline");
            Snap("frame");ClearSelection();
            OpenPrefs();await Task.Delay(300);Snap("settings");
            Escape();
            SetTheme(true);ClearSelection();SelectText(new System.Collections.Generic.List<OcrWord>{words[0]});
            await Task.Delay(210);Snap("light");SetTheme(false);ClearSelection();
            SetApplication(new WindowInteropHelper(host).Handle);localApps.Add(sourceApp);ApplyPrivacy();
            region=new Rect(1000,411,310,305);
            await SendRegion(false);
            Check(privateMode && boot==null && !showing,"app rule blocks Lens");
            localApps.Clear();SetApplication(new WindowInteropHelper(host).Handle);
            privateMode=true;await Search(Home,null);
            Check(boot==null,"local mode");
            privateMode=false;ClearSelection();
            input.Text="Ладога";var first=boot;Submit();
            for(int i=0;i<160 && (!revealed || !sheet.IsHitTestVisible) && error==null;i++)await Task.Delay(50);
            Check(error==null && revealed && web!=null && new Uri(web.CoreWebView2.Source).AbsolutePath=="/search","early Enter wins prewarm");
            await Task.Delay(560);Snap("search");
            var model=web.CoreWebView2;
            var refine=await model.ExecuteScriptAsync(@"(()=>{
                if(location.origin!=='https://www.google.com')return false;
                const q=document.querySelector('textarea[name=q],input[name=q]');
                if(!q||!q.form)return false;
                q.value='Ладога озеро';q.dispatchEvent(new Event('input',{bubbles:true}));q.form.requestSubmit();return true;
            })()");
            for(int i=0;i<100 && (!Uri.UnescapeDataString(model.Source).Contains("озеро") || !model.CanGoBack);i++)await Task.Delay(50);
            Check(refine=="true" && Uri.UnescapeDataString(model.Source).Contains("озеро") && model.CanGoBack,"refine within Google");
            await Task.Delay(300);
            restoring=true;Escape();restoring=false;
            await Task.Delay(300);
            Check(first==boot && !showing && dock.IsHitTestVisible && !curtain.IsRunning && !web.IsVisible,"Escape preserves engine and hides the native window");
            input.Clear();StartFrame(source);
            picked="Hello";lang="ru";Translate();
            for(int i=0;i<130 && (!revealed || !sheet.IsHitTestVisible) && error==null;i++)await Task.Delay(50);
            Check(error==null && revealed && new Uri(web.CoreWebView2.Source).Host=="translate.google.com" &&
                web.CoreWebView2.Source.Contains("text=Hello") && web.CoreWebView2.Source.Contains("tl=ru"),"translate selected phrase");
            restoring=true;Escape();restoring=false;
            await Task.Delay(300);input.Clear();StartFrame(source);
            var bilingual=new DrawingVisual();
            using(var g=bilingual.RenderOpen()){
                g.DrawImage(source,new Rect(0,0,1920,1080));
                g.DrawRectangle(Brushes.WhiteSmoke,null,new Rect(380,393,617,260));
                g.DrawText(new FormattedText("Доброе утро\nСиний круг",System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,new Typeface("Segoe UI"),61,Brushes.Black,1.0),new Point(390,410));
            }
            var frame=new RenderTargetBitmap(1920,1080,96,96,PixelFormats.Pbgra32);
            frame.Render(bilingual);frame.Freeze();
            StartFrame(frame);
            words=await recognition;
            Check(words.Count==4 && words[0].Line!=words[3].Line,"two local OCR lines for translation");
            lang="ru";var beforeTranslation=serial;
            Btn("translate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(translationAddress==null && !showing && serial==beforeTranslation && ink.Children.Count==0,"Russian screen stays untouched");
            Check(!NeedsTranslation("Книга и Google Переводчик","ru") && !NeedsTranslation("https://example.com","ru") &&
                !NeedsTranslation("12:04:05","ru") && NeedsTranslation("Blue circle","ru"),"skip native, address and digits");
            lang="en";
            Btn("translate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(translationAddress!=null && !showing,"toolbar translates without opening a sheet");
            for(int i=0;i<150 && translatedLines==null && error==null;i++)await Task.Delay(55);
            Check(translatedLines!=null && translatedLines.Length==2 && translatedLines[0].ToLowerInvariant()=="good morning"
              && translatedLines[1].ToLowerInvariant()=="blue circle","translated lines over original frame");
            Check(!showing && !sheet.IsHitTestVisible && translationAddress==null && frozen==frame,"translation never takes over search window");
            await Task.Delay(290);Snap("inline");
            var strip=(WrapPanel)((Border)tips.Children[0]).Child;
            ((Button)strip.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(showOriginal && ink.Children.Count==0 && frozen==frame,"translation restores original");
            var wheel=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,120){RoutedEvent=Mouse.PreviewMouseWheelEvent};
            var temp=System.Windows.Forms.Cursor.Position;
            var center=host.PointToScreen(new Point(host.Width/2,host.Height/2));
            System.Windows.Forms.Cursor.Position=new Drawing.Point((int)center.X,(int)center.Y);
            await Task.Delay(50);
            Wheel(host,wheel);
            System.Windows.Forms.Cursor.Position=temp;
            Check(wheel.Handled && showOriginal && zoom>1 && translatedLines.Length==2 && frozen==frame,"translation zoom keeps source");
            showOriginal=false;PaintTranslation("en");
            Check(ink.Children.Count==2 && Math.Abs(Canvas.GetLeft(ink.Children[0])-(View(translatedBounds[0]).Left-5))<.1,"translation follows scaled positions");
            zoom=1;panX=panY=0;UpdateZoom();
            translatedBounds=new System.Collections.Generic.List<Rect>();
            for(int n=0;n<14;n++)translatedBounds.Add(new Rect(122,221+25*n,522,20));
            translatedLines=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Repeat("Длинная строка перевода, в которой больше знаков, чем в оригинале. Продолжение строки.",14));
            PaintTranslation("ru");
            double bottom=0;
            bool separate=ink.Children.Count==14;
            foreach(Border box in ink.Children){
                separate&=Canvas.GetTop(box)>=bottom-.1 && Canvas.GetLeft(box)+box.Width<=host.Width;
                bottom=Canvas.GetTop(box)+box.Height;
            }
            Check(separate,"14 dense long translation lines stay apart");
            ClearSelection();TranslatePage("en");ClearSelection();
            StartFrame(source);
            await Task.Delay(360);
            Check(translationAddress==null && translatedLines==null && frozen==source,"late translation discarded on capture");
            await ReleaseLens(source);
            for(int i=0;i<180 && (!revealed || !sheet.IsHitTestVisible || !GoogleLens.IsResult(web.CoreWebView2.Source)) && error==null;i++)await Task.Delay(50);
            Check(error==null && revealed && GoogleLens.IsResult(web.CoreWebView2.Source) && side,"Lens embedded, same controller");
            await Task.Delay(520);Snap("lens");
            restoring=true;Escape();restoring=false;EditRegion();await Task.Delay(360);
            Check(modifying && frozen==source && Math.Abs(region.Width-310)<=1 && boot==first,"revise original image");
            Snap("adjusted");
            var delayed=SendRegion(true);region.Offset(13,0);var next=SendRegion(true);region.Offset(0,17);var last=SendRegion(true);ClearSelection();await Task.WhenAll(delayed,next,last);
            Check(!showing && !pending,"discard delayed adjustment");
            ClearSelection();
            Check(frozen==source,"only constructed scene for one-click Lens");
            var oldPosition=System.Windows.Forms.Cursor.Position;
            var onObject=host.PointToScreen(View(new Point(1160,557)));
            var target=new Drawing.Point((int)Math.Round(onObject.X),(int)Math.Round(onObject.Y));
            var handle=new WindowInteropHelper(host).Handle;
            try{
                System.Windows.Forms.Cursor.Position=target;
                await Task.Delay(80);
                Check(WindowFromPoint(target)==handle && GetForegroundWindow()==handle && frozen==source && !privateMode &&
                    Keyboard.Modifiers==ModifierKeys.None && System.Windows.Forms.Control.MouseButtons==System.Windows.Forms.MouseButtons.None,"one-click target");
                mouse_event(8,0,0,0,UIntPtr.Zero);mouse_event(16,0,0,0,UIntPtr.Zero);
                for(int i=0;i<170 && (!showing || !revealed || !sheet.IsHitTestVisible || !GoogleLens.IsResult(web.CoreWebView2.Source));i++)await Task.Delay(55);
                Check(showing && revealed && region.Width>180 && region.Width<240 && GoogleLens.IsResult(web.CoreWebView2.Source),"one right click sends just the object");
                restoring=true;Escape();restoring=false;
            }finally{if(System.Windows.Forms.Cursor.Position==target)System.Windows.Forms.Cursor.Position=oldPosition;}
            Check(frozen==source,"synthetic frame is current");
            Btn("whole").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<170 && (!showing || !revealed || !sheet.IsHitTestVisible || !GoogleLens.IsResult(web.CoreWebView2.Source));i++)await Task.Delay(55);
            Check(showing && revealed && region.Width==1920 && region.Height==1080 && GoogleLens.IsResult(web.CoreWebView2.Source),"separate whole frame action");
            restoring=true;Escape();restoring=false;ClearSelection();
            var core=web.CoreWebView2;
            await core.CallDevToolsProtocolMethodAsync("Network.enable","{}");
            {
                await core.CallDevToolsProtocolMethodAsync("Network.emulateNetworkConditions",
                    @"{""offline"":true,""latency"":0,""downloadThroughput"":0,""uploadThroughput"":0}");
                await Search(Destination("CircleSnip offline test"),null);
                for(int i=0;i<100 && !Get<Border>("offline").IsVisible;i++)await Task.Delay(45);
                Check(Get<Border>("offline").IsVisible,"retry on offline search");
                await core.CallDevToolsProtocolMethodAsync("Network.emulateNetworkConditions",
                    @"{""offline"":false,""latency"":0,""downloadThroughput"":-1,""uploadThroughput"":-1}");
                await core.CallDevToolsProtocolMethodAsync("Network.disable","{}");
            }
            Btn("retry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<150 && (!revealed || !sheet.IsHitTestVisible);i++)await Task.Delay(50);
            Check(revealed && !Get<Border>("offline").IsVisible && core.Source.Contains("CircleSnip"),"retry after reconnect");
            restoring=true;Escape();restoring=false;
            animate.IsChecked=false;
            await Search(Home,null);Check(sheet.IsHitTestVisible && token.Visibility!=Visibility.Visible,"no animation");
            restoring=true;Escape();restoring=false;
            Check(!showing && !pending,"cancel without late reply");
            File.AppendAllText(LogPath,"ALL PASS");
        }catch(Exception ex){File.AppendAllText(LogPath,ex.ToString());Environment.ExitCode=1;}
        finally{if(keys!=null)keys.Dispose();host.Close();}
    }
}
