using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;

sealed partial class Motion {
    Canvas ink,tips;
    bool mutedBar;
    readonly System.Windows.Shapes.Path marks=new System.Windows.Shapes.Path{Style=null,IsHitTestVisible=false};
    void MarkWords(IEnumerable<OcrWord> selected,byte alpha){
        var geometry=new StreamGeometry{FillRule=FillRule.Nonzero};
        using(var context=geometry.Open()){
            Rect row=Rect.Empty;int line=-1;
            foreach(var word in selected){
                var r=View(word.Bounds);
                if(!row.IsEmpty && (word.Line!=line || r.Left-row.Right>18)){
                    MarkRow(context,row);row=Rect.Empty;
                }
                row.Union(r);line=word.Line;
            }
            if(!row.IsEmpty)MarkRow(context,row);
        }
        geometry.Freeze();marks.Data=geometry;
        var fill=marks.Fill as SolidColorBrush;
        if(fill==null || fill.Color.A!=alpha)marks.Fill=new SolidColorBrush(Color.FromArgb(alpha,141,196,255));
        if(marks.Parent==null)ink.Children.Add(marks);
    }
    static void MarkRow(StreamGeometryContext c,Rect b){
        b.Inflate(2,2);double r=Math.Min(4,Math.Min(b.Width,b.Height)*.5);
        Vector dx=new Vector(r,0),dy=new Vector(0,r);
        c.BeginFigure(b.TopLeft+dx,true,true);
        c.LineTo(b.TopRight-dx,true,false);c.QuadraticBezierTo(b.TopRight,b.TopRight+dy,true,true);
        c.LineTo(b.BottomRight-dy,true,false);c.QuadraticBezierTo(b.BottomRight,b.BottomRight-dx,true,true);
        c.LineTo(b.BottomLeft+dx,true,false);c.QuadraticBezierTo(b.BottomLeft,b.BottomLeft-dy,true,true);
        c.LineTo(b.TopLeft+dy,true,false);c.QuadraticBezierTo(b.TopLeft,b.TopLeft+dx,true,true);
    }
    readonly Selection selection=new Selection();
    readonly Border hover=new Border{Background=new SolidColorBrush(Color.FromArgb(62,154,210,255)),CornerRadius=new CornerRadius(4)};
    LinearGradientBrush rim;
    Grid freeze;
    Image still;
    BitmapSource frozen;
    Task<List<OcrWord>> recognition;
    List<OcrWord> words=new List<OcrWord>();
    string picked,qr;
    Point anchor,pointer;
    Rect region,original;
    MouseButton heldButton;
    bool ctrlReady,altReady,confirmBox,dragging,pan,photo,forced,byWord,editFirst,modifying,awaiting;
    int grips,requestId;
    double zoom=1,panX,panY;
    const int Left=1,Right=2,Up=4,Down=8,Move=16;
    static double Clamp(double x,double limit){return Math.Max(0,Math.Min(x,limit));}
    double ScaleX {get{return host.Width*zoom/frozen.PixelWidth;}}
    double ScaleY {get{return host.Height*zoom/frozen.PixelHeight;}}
    Point Pixel(Point p){return new Point(Clamp((p.X-panX)/ScaleX,frozen.PixelWidth),Clamp((p.Y-panY)/ScaleY,frozen.PixelHeight));}
    Point View(Point p){return new Point(p.X*ScaleX+panX,p.Y*ScaleY+panY);}
    Rect View(Rect r){return new Rect(View(r.TopLeft),View(r.BottomRight));}
    static BitmapSource Crop(BitmapSource image,Rect box){
        var r=Int32Rect.Empty;
        r.X=(int)Math.Floor(box.Left);r.Y=(int)Math.Floor(box.Top);
        r.Width=Math.Min(image.PixelWidth,(int)Math.Ceiling(box.Right))-r.X;
        r.Height=Math.Min(image.PixelHeight,(int)Math.Ceiling(box.Bottom))-r.Y;
        if(r.Width<1 || r.Height<1)throw new ArgumentException("Пустое выделение");
        int stride=(r.Width*image.Format.BitsPerPixel+7)/8;
        byte[] bytes=new byte[checked(r.Height*stride)];
        image.CopyPixels(r,bytes,stride,0);
        var part=BitmapSource.Create(r.Width,r.Height,96,96,image.Format,image.Palette,bytes,stride);
        part.Freeze();return part;
    }
    static byte[] Encode(BitmapSource image){
        using(var stream=new MemoryStream()){
            var enc=new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(image));
            enc.Save(stream);return stream.ToArray();
        }
    }
    void InitGestures(){
        ink=Get<Canvas>("ink");tips=Get<Canvas>("tips");
        freeze=Get<Grid>("freeze");still=Get<Image>("still");
        host.PreviewMouseDown+=StartDrag;host.PreviewMouseMove+=MoveDrag;host.PreviewMouseUp+=EndDrag;
        host.PreviewMouseWheel+=Wheel;
        host.LostMouseCapture+=delegate{if(dragging && Mouse.Captured!=host)ClearSelection();};
        host.PreviewKeyUp+=(s,e)=>ReleaseModifier(e.Key==Key.System?e.SystemKey:e.Key);
        host.PreviewKeyDown+=GestureKeys;
        Btn("manual").Click+=delegate{
            if(!showing || privateMode || web==null)return;
            Get<Border>("offline").Visibility=Visibility.Collapsed;
            loaded=revealed=checkingPaint=false;
            StageWeb();
            var hint=Get<StackPanel>("loadHint");
            Fade(hint,hint.Opacity,1,100);
            nav=0;pending=true;expected=GoogleLens.Manual;
            web.CoreWebView2.Navigate(expected);
        };
    }
    void ReleaseModifier(Key key){
        if(key==Key.LeftShift || key==Key.RightShift)shiftReady=true;
        if(key==Key.LeftCtrl || key==Key.RightCtrl)ctrlReady=true;
        if(key==Key.LeftAlt || key==Key.RightAlt)altReady=true;
    }
    bool ForcePhoto(ModifierKeys keys){
        return modifying || mode=="lens" || (altReady && (keys&ModifierKeys.Alt)!=0);
    }
    void StartFrame(BitmapSource frame){
        LiveBackdrop(false);
        ++version;frozen=frame;
        still.Source=frozen;freeze.Visibility=Visibility.Visible;
        freeze.BeginAnimation(UIElement.OpacityProperty,null);freeze.Opacity=1;
        veil.BeginAnimation(UIElement.OpacityProperty,null);veil.Opacity=.19;
        sheet.BeginAnimation(UIElement.OpacityProperty,null);sheet.Opacity=0;
        surface.Visibility=Visibility.Hidden;
        sheet.HorizontalAlignment=HorizontalAlignment.Center;sheet.VerticalAlignment=VerticalAlignment.Center;
        sheet.Margin=new Thickness(0);
        ctrlReady=!fromShortcut || !(activationKey??shortcut).Contains("Ctrl+") || (Keyboard.Modifiers&ModifierKeys.Control)==0;
        shiftReady=activationKey=="Win+Shift+S" || !fromShortcut || !(activationKey??shortcut).Contains("Shift+") || (Keyboard.Modifiers&ModifierKeys.Shift)==0;
        altReady=!fromShortcut || !(activationKey??shortcut).Contains("Alt+") || (Keyboard.Modifiers&ModifierKeys.Alt)==0;
        zoom=1;panX=panY=0;UpdateZoom();
        words=new List<OcrWord>();qr=null;
        SelectMode("frame");
        recognition=ReadFrame(frame,version);
        ReadWords(version,recognition);
    }
    async Task<List<OcrWord>> ReadFrame(BitmapSource frame,int stamp){
        await Task.Delay(95);
        while(stamp==version && dragging && !photo && mode=="frame")await Task.Delay(40);
        if(stamp!=version || showing)return new List<OcrWord>();
        return await LocalOcr.Read(frame);
    }
    async void ReadWords(int stamp,Task<List<OcrWord>> work){
        try{
            var result=await work;
            if(stamp!=version)return;
            words=result;
            if(!showing && !dragging && (mode=="type" || mode=="translate"))ShowWords();
            if(dragging && photo && !pan && !forced && grips==0)MarkDrag();
        }catch(Exception){if(stamp==version && (mode=="type"||mode=="translate"))Notice("Распознавание недоступно. Проверь языки Windows.");}
    }
    void ClearSelection(){
        CancelTranslation();
        requestId++;awaiting=false;dragging=false;pan=false;
        if(mutedBar){QuietBar(false);mutedBar=false;}
        marks.Data=null;ForgetTranslation();
        if(Mouse.Captured==host)Mouse.Capture(null);
        confirmBox=modifying=false;grips=0;region=Rect.Empty;picked=null;
        selection.Clear();selection.BeginAnimation(UIElement.OpacityProperty,null);selection.Opacity=1;
        ink.Children.Clear();tips.Children.Clear();host.Cursor=null;rim=null;
        if(!showing){veil.BeginAnimation(UIElement.OpacityProperty,null);veil.Opacity=.19;}
    }
    void ShowWords(){
        ink.Children.Clear();
        if(mode!="translate")MarkWords(words,42);
        if(words.Count==0){Strip(new Point(host.Width*.5,146),Label(recognition!=null&&!recognition.IsCompleted?"Распознаю текст…":"Текст не найден. Проверь языки Windows."),ActionButton("QR-код",ReadCode));return;}
        if(mode=="translate"){TranslatePage(lang);return;}
        Strip(new Point(host.Width*.5,146),ActionButton("Выделить всё",delegate{SelectText(words);}),
            ActionButton("QR-код",ReadCode),ActionButton("Языки OCR",delegate{Notice("На устройстве   "+LocalOcr.Languages);}));
    }
    async void ReadCode(){
        int stamp=version;
        try{
            var result=await LocalQr.Read(frozen);
            if(stamp!=version || showing)return;
            if(result==null){Notice("QR-код не найден");return;}
            qr=result;picked=qr;TextActions(new Point(host.Width*.5,148));
        }catch{if(stamp==version)Notice("Не удалось прочитать QR-код");}
    }
    void Strip(Point center,params FrameworkElement[] children){
        tips.Children.Clear();
        var panel=new WrapPanel{MaxWidth=host.Width-46,VerticalAlignment=VerticalAlignment.Center};
        foreach(var item in children){
            var button=item as Button;
            if(button!=null){button.Background=Brushes.Transparent;button.Margin=new Thickness(0);button.Height=35;}
            panel.Children.Add(item);
        }
        var pill=new Border{Background=(Brush)host.FindResource("Panel"),Padding=new Thickness(4),
            BorderThickness=new Thickness(1),BorderBrush=new SolidColorBrush(Color.FromRgb(78,93,120)),CornerRadius=new CornerRadius(22),Child=panel};
        pill.Measure(new Size(host.Width-18,host.Height));
        var size=pill.DesiredSize;
        Canvas.SetLeft(pill,Math.Max(8,Clamp(center.X-size.Width*.5,host.Width-size.Width-8)));
        double top=Math.Max(6,Clamp(center.Y-size.Height,host.Height-size.Height-8));
        if(top<dock.Margin.Top+dock.ActualHeight+6 && Math.Abs(center.X-host.Width*.5)<(dock.ActualWidth+size.Width)*.5)
            top=dock.Margin.Top+dock.ActualHeight+8;
        Canvas.SetTop(pill,top);
        tips.Children.Add(pill);
        if(animate.IsChecked!=true)return;
        var move=new TranslateTransform();pill.RenderTransform=move;
        move.BeginAnimation(TranslateTransform.YProperty,Glide(frozen!=null && center.Y<anchor.Y*ScaleY+panY?5:-5,0,152));
        pill.BeginAnimation(UIElement.OpacityProperty,Glide(0,1,132));
    }
    async void Notice(string message){
        if(!desktop || tips==null)return;
        Strip(new Point(host.Width*.5,host.Height-48),Label(message));
        var child=tips.Children[0];
        await Task.Delay(2350);
        tips.Children.Remove(child);
    }
    void UpdateZoom(){
        RenderOptions.SetBitmapScalingMode(still,zoom<1?BitmapScalingMode.LowQuality:BitmapScalingMode.NearestNeighbor);
        still.RenderTransform=new MatrixTransform(zoom,0,0,zoom,panX,panY);
    }
    void Wheel(object sender,MouseWheelEventArgs e){
        if(showing || frozen==null || dragging || PrefsOpen || dock.IsMouseOver || tips.IsMouseOver)return;
        e.Handled=true;
        Point p=e.GetPosition(host),a=Pixel(p);
        zoom=Math.Max(.55,Math.Min(5,zoom*Math.Pow(1.14,e.Delta/120.0)));
        panX=p.X-a.X*ScaleX;panY=p.Y-a.Y*ScaleY;
        if(Math.Abs(1-zoom)<.001){zoom=1;panX=panY=0;}
        UpdateZoom();
        if(translatedLines!=null)PaintTranslation(translatedLanguage);
        else if(!region.IsEmpty && picked==null)DrawFrame();else if(mode=="type")ShowWords();else ClearSelection();
    }
    int HitGrip(Point point){
        if(region.IsEmpty || !modifying)return 0;
        var b=View(region);var hit=b;hit.Inflate(10,10);
        if(!hit.Contains(point))return 0;
        int v=Math.Abs(point.X-b.Left)<10?Left:Math.Abs(point.X-b.Right)<10?Right:0;
        v|=Math.Abs(point.Y-b.Top)<10?Up:Math.Abs(point.Y-b.Bottom)<10?Down:0;
        return v==0?Move:v;
    }
    Rect DragBounds(Point p){
        if(grips==0)return new Rect(anchor,p);
        if(grips==Move)return new Rect(Clamp(original.X+p.X-anchor.X,frozen.PixelWidth-original.Width),Clamp(original.Y+p.Y-anchor.Y,frozen.PixelHeight-original.Height),original.Width,original.Height);
        return new Rect(new Point((grips&Left)!=0?p.X:original.Left,(grips&Up)!=0?p.Y:original.Top),
            new Point((grips&Right)!=0?p.X:original.Right,(grips&Down)!=0?p.Y:original.Bottom));
    }
    void StartDrag(object sender,MouseButtonEventArgs e){
        if(dragging || closingPanel){e.Handled=true;return;}
        if(frozen==null || awaiting || tips.IsMouseOver)return;
        if(showing){
            if(sheet.IsMouseOver || !sheet.IsHitTestVisible)return;
            e.Handled=true;
            if(e.ChangedButton!=MouseButton.Right){if(e.ChangedButton==MouseButton.Left)CloseOverlay();return;}
            Escape(true);
            if(frozen==null || showing || Mouse.RightButton!=MouseButtonState.Pressed)return;
        }
        if(dock.IsMouseOver)return;
        e.Handled=true;
        if(PrefsOpen){ClosePrefs();input.Focus();return;}
        BeginDrag(e.ChangedButton,e.GetPosition(host),e.ClickCount>=2);
    }
    bool EditHeld(){
        bool shift=ButtonState(0x10)<0;
        if(!shift)shiftReady=true;
        return shift && shiftReady && ButtonState(0x5b)>=0 && ButtonState(0x5c)>=0;
    }
    void BeginDrag(MouseButton button,Point point,bool twice){
        input.Focus();
        pan=button==MouseButton.Middle;
        if(!pan && button!=MouseButton.Left && button!=MouseButton.Right)return;
        if(!pan){CancelTranslation();ForgetTranslation();}
        ++requestId;awaiting=false;dragging=true;heldButton=button;
        pointer=point;anchor=Pixel(point);
        byWord=twice;
        tips.Children.Clear();ink.Children.Clear();
        grips=HitGrip(point);original=region;
        modifying=grips!=0;
        photo=mode!="video" && (modifying || mode!="frame" || button==MouseButton.Right);
        forced=ForcePhoto(Keyboard.Modifiers);
        if(photo && !pan && !modifying)confirmBox=ctrlReady && (Keyboard.Modifiers&ModifierKeys.Control)!=0 && button==MouseButton.Right;
        editFirst=EditHeld();
        picked=null;
        if(photo && !pan){
            Edges(.25);
            Fade(veil,veil.Opacity,.31,animate.IsChecked==true?125:1);
            if(color && animate.IsChecked==true){
                rim=((LinearGradientBrush)host.FindResource("Spectrum")).Clone();
                var shift=new TranslateTransform();
                rim.RelativeTransform=shift;
                shift.BeginAnimation(TranslateTransform.XProperty,Ease(.23,-.12,820));
            }
        }
        if(!photo && !pan)Edges(.25);
        Mouse.Capture(host);
        if(!pan)MarkDrag();
    }
    void MoveDrag(object sender,MouseEventArgs e){
        if(showing || frozen==null)return;
        Point p=e.GetPosition(host);
        if(!dragging){
            int grip=HitGrip(p);
            if(grip!=0)host.Cursor=grip==Move?Cursors.SizeAll:grip==Left||grip==Right?Cursors.SizeWE:grip==Up||grip==Down?Cursors.SizeNS:grip==5||grip==10?Cursors.SizeNWSE:Cursors.SizeNESW;
            else if(dock.IsMouseOver || tips.IsMouseOver || PrefsOpen)host.Cursor=null;
            else {
                int index=mode=="lens" || ForcePhoto(Keyboard.Modifiers)?-1:OcrSelection.Hit(words,Pixel(p));
                host.Cursor=index>=0?Cursors.IBeam:Cursors.Cross;
                if(index>=0 && picked==null && mode=="frame" && region.IsEmpty){
                    var r=View(words[index].Bounds);r.Inflate(2,2);
                    hover.Width=r.Width;hover.Height=r.Height;Canvas.SetLeft(hover,r.Left);Canvas.SetTop(hover,r.Top);
                    if(hover.Parent==null)ink.Children.Add(hover);
                    return;
                }
            }
            if(hover.Parent!=null)ink.Children.Remove(hover);
            return;
        }
        if(pan){
            panX=Math.Max(-host.Width*zoom+44,Math.Min(host.Width-44,panX+p.X-pointer.X));
            panY=Math.Max(-host.Height*zoom+44,Math.Min(host.Height-44,panY+p.Y-pointer.Y));
            UpdateZoom();pointer=p;
            if(translatedLines!=null){ink.RenderTransform=new TranslateTransform(panX-translationX,panY-translationY);}else if(!region.IsEmpty)DrawFrame();else ink.Children.Clear();
            return;
        }
        if(!mutedBar && (p-View(anchor)).LengthSquared>=9){QuietBar(true);mutedBar=true;}
        if(!photo && EditHeld())editFirst=true;
        pointer=p;MarkDrag();
    }
    bool IsText(){return photo && !forced && OcrSelection.Hit(words,anchor)>=0;}
    void MarkDrag(){
        if(IsText()){
            if(!region.IsEmpty){region=Rect.Empty;selection.Clear();}
            MarkWords(OcrSelection.Select(words,anchor,Pixel(pointer),byWord),104);
            return;
        }
        region=DragBounds(Pixel(pointer));DrawFrame();
    }
    void DrawFrame(){
        if(ink.Children.Count!=0)ink.Children.Clear();
        if(region.IsEmpty){selection.Clear();return;}
        selection.Show(frozen,new Rect(panX,panY,host.Width*zoom,host.Height*zoom),View(region),
            photo,photo && color?rim??(Brush)host.FindResource("Spectrum"):null,
            photo && !dragging && animate.IsChecked==true,dragging,View(anchor));
    }
    void EndDrag(object sender,MouseButtonEventArgs e){
        if(!dragging || frozen==null || e.ChangedButton!=heldButton)return;
        e.Handled=true;
        ReleaseDrag(e.GetPosition(host));
    }
    async void ReleaseDrag(Point end){
        dragging=false;Mouse.Capture(null);
        if(mutedBar){QuietBar(false);mutedBar=false;}
        if(pan){pan=false;if(translatedLines!=null)PaintTranslation(translatedLanguage);else if(modifying)EditRegion();return;}
        pointer=end;int id=requestId;
        if(photo && !forced && recognition!=null){
            try{var result=await recognition;if(id!=requestId || frozen==null || showing)return;words=result;}
            catch(Exception){if(id!=requestId)return;Notice("OCR недоступен. Для поиска по фото нажми Alt и протяни ПКМ.");return;}
        }
        if(IsText()){SelectText(OcrSelection.Select(words,anchor,Pixel(pointer),byWord));return;}
        if(photo && !forced && (mode=="type"||mode=="translate")){
            var b=new Rect(anchor,Pixel(pointer));
            var set=words.Where(w=>b.IntersectsWith(w.Bounds)).ToList();
            if(set.Count>0)SelectText(set);else Notice("В этом месте не найден текст");
            return;
        }
        region=DragBounds(Pixel(pointer));
        if(region.Width<3 || region.Height<3){
            ink.Children.Clear();selection.Clear();region=Rect.Empty;
            if(photo && (Pixel(pointer)-anchor).Length<6){
                var image=frozen;var seed=anchor;
                Rect guess;
                try{guess=await Task.Run(()=>ObjectBounds.Suggest(image,seed));}
                catch(Exception){guess=Rect.Empty;}
                if(requestId!=id || image!=frozen || showing)return;
                region=guess.IsEmpty?ObjectBounds.Around(image,seed):guess;
                forced=true;DrawFrame();if(confirmBox)EditRegion(true);else await SendRegion(false);
            }
            return;
        }
        if(photo){DrawFrame();if(confirmBox)EditRegion(true);else await SendRegion(modifying);return;}
        FinishShot(editFirst || EditHeld(),pointer);
    }
    void FinishShot(bool edit,Point? release=null){
        if(mode=="video"){BeginRecording();return;}
        var picture=frozen;var box=region;
        bool open=edit || localSession || localApps.Contains(sourceApp) || editorFirst;
        Shots.Animate=animate.IsChecked==true;
        Shots.Origin=host.IsVisible?(Point?)host.PointToScreen(release??View(region.BottomRight)):null;
        Rect? start=host.IsVisible && Shots.Animate && !open
            ? (Rect?)new Rect(host.PointToScreen(View(box.TopLeft)),host.PointToScreen(View(box.BottomRight))) : null;
        Dismiss(!open);
        try{
            var saved=Crop(picture,box);
            if(open)Shots.Open(saved);
            else Shots.Save(saved,false,quiet,start);
        }catch(Exception ex){MessageBox.Show(ex.Message,"Не удалось создать снимок");}
    }
    void SelectText(List<OcrWord> selected){
        if(selected.Count==0)return;
        ink.Children.Clear();selection.Clear();region=Rect.Empty;
        MarkWords(selected,111);
        if(animate.IsChecked==true)marks.BeginAnimation(UIElement.OpacityProperty,Glide(.82,1,88));
        picked=OcrSelection.Join(selected);
        var r=View(selected[0].Bounds);
        if(mode=="translate"){Translate();return;}
        TextActions(new Point(r.X+r.Width*.5,r.Top<140?r.Bottom+72:r.Top-8));
    }
    void CopyText(){
        try{Clipboard.SetText(picked);Dismiss();}
        catch(Exception){Notice("Буфер недоступен, попробуй ещё раз");}
    }
    void TextActions(Point point){
        var items=new List<FrameworkElement>{ActionButton("Копировать",CopyText),ActionButton("Найти",()=>Lookup(false)),
            ActionButton("Перевести",Translate)};
        items[2].ToolTip="Google получит выделенный текст";
        var val=picked.Trim();
        if(Http(val))items.Add(ActionButton("Открыть",delegate{OpenLink(val);}));
        else if(System.Text.RegularExpressions.Regex.IsMatch(val,@"^[\w. +\-]+@[\w\-]+(\.[\w\-]+)+$") && val.IndexOf(' ')<0)
            items.Add(ActionButton("Написать",delegate{OpenLink("mailto:"+val);}));
        if(qr!=null && picked==qr)items.Insert(0,Label(qr.Substring(0,Math.Min(qr.Length,64))));
        Strip(point,items.ToArray());
    }
    void OpenLink(string url){
        try{
            if(MessageBox.Show(host,url,"Открыть в приложении по умолчанию?",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true});Dismiss();
        }catch{Notice("Ссылка недоступна");}
    }
    void Translate(){Lookup(true);}
    async void Lookup(bool translate){
        if(string.IsNullOrWhiteSpace(picked) || privateMode){Notice("В локальном режиме доступно копирование");return;}
        if(picked.Length>4500){Notice("Слишком длинный текст. Выбери фрагмент до 4500 символов.");return;}
        side=true;
        var value=picked;
        settingText=true;input.Text=value;settingText=false;
        await Search(translate?TranslationUrl(value,lang):Destination(value),null);
    }
    async Task SendRegion(bool debounce){
        if(privateMode){Notice("В локальном режиме Google Объектив отключён");return;}
        int request=++requestId;
        if(debounce)await Task.Delay(editDelay);
        if(frozen==null || request!=requestId || showing || region.IsEmpty)return;
        confirmBox=false;
        var frame=frozen;var box=region;
        awaiting=true;
        try{
            if(boot==null)Prepare();
            var encoding=Task.Run(()=>Encode(Crop(frame,box)));
            LiveBackdrop(true);
            var png=await encoding;
            if(frozen!=frame || request!=requestId || showing || privateMode)return;
            side=true;await Search(GoogleLens.Upload,png);
        }catch(Exception ex){Notice("Ошибка фрагмента   "+ex.Message);}
        finally{if(requestId==request)awaiting=false;}
    }
    void EditRegion(bool confirm=false){
        if(frozen==null || region.IsEmpty)return;
        modifying=photo=forced=true;
        confirmBox=confirm;
        tips.Children.Clear();DrawFrame();
        var box=View(region);
        Strip(new Point(box.Left+box.Width*.5,box.Bottom+62<host.Height?box.Bottom+55:box.Top-9),
            ActionButton("Искать",async delegate{await SendRegion(false);}),ActionButton("Очистить",ClearSelection));
    }
    void OfferManual(){
        web.Visibility=Visibility.Hidden;
        Btn("manual").Visibility=Visibility.Visible;
        Get<Border>("offline").Visibility=Visibility.Visible;
    }
    void BeforeSearch(){
        LiveBackdrop(true);
        requestId++;dragging=awaiting=false;Mouse.Capture(null);
        ink.Children.Clear();tips.Children.Clear();host.Cursor=null;
        Fade(selection,selection.Opacity,0,animate.IsChecked==true?175:1);
        Fade(freeze,freeze.Opacity,0,animate.IsChecked==true?210:1);
        var edge=searchLeft?HorizontalAlignment.Left:HorizontalAlignment.Right;
        sheet.HorizontalAlignment=side?edge:HorizontalAlignment.Center;
        sheet.Margin=side?new Thickness(searchLeft?18:0,0,searchLeft?0:18,0):new Thickness(0);
        sheet.VerticalAlignment=VerticalAlignment.Center;
        sheet.Height=Math.Min(1100,host.Height-36);
        if(!side)host.UpdateLayout();
        Edges(.36);
    }
    void AfterSearch(bool fresh){
        side=false;
        if(restoring){
            selection.BeginAnimation(UIElement.OpacityProperty,null);selection.Opacity=1;
            Fade(freeze,freeze.Opacity,1,animate.IsChecked==true?145:1);
            return;
        }
        if(frozen!=null && !fresh){
            SelectMode("frame");
            var fade=Ease(freeze.Opacity,1,animate.IsChecked==true?195:1);
            fade.Completed+=delegate{if(!closed && host.IsVisible && !showing && !pending && !awaiting)LiveBackdrop(false);};
            freeze.BeginAnimation(UIElement.OpacityProperty,fade);
            if(words.Count==0 && recognition!=null && recognition.IsCompleted){
                recognition=ReadFrame(frozen,version);
                ReadWords(version,recognition);
            }
            return;
        }
        if(frozen!=null){
            host.Hide();FlushDesktop();
            try{
                var frame=Grab(System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(host).Handle).Bounds);
                StartFrame(frame);
            }catch{freeze.BeginAnimation(UIElement.OpacityProperty,null);freeze.Opacity=1;ClearSelection();}
            host.Show();host.Activate();input.Focus();input.SelectAll();
        }
    }
    void GestureKeys(object sender,KeyEventArgs e){
        if(e.Handled || showing || PrefsOpen || frozen==null || !input.IsKeyboardFocusWithin)return;
        if(dragging && !photo && (e.Key==Key.LeftShift || e.Key==Key.RightShift) && EditHeld())editFirst=true;
        if(e.Key==Key.C && (Keyboard.Modifiers&ModifierKeys.Control)!=0 && !string.IsNullOrEmpty(picked)){CopyText();e.Handled=true;return;}
        if(e.Key==Key.A && (Keyboard.Modifiers&ModifierKeys.Control)!=0 && mode=="type" && words.Count>0){SelectText(words);e.Handled=true;return;}
        if(e.Key==Key.Enter && !region.IsEmpty && !photo && !dragging && input.Text.Length==0){
            e.Handled=true;FinishShot((Keyboard.Modifiers&ModifierKeys.Shift)!=0);return;
        }
        // Only the explicit action may send OCR content. A focused button handles its own Enter.
        if(e.Key==Key.Enter && !string.IsNullOrEmpty(picked) && input.Text.Length==0){e.Handled=true;return;}
        if(dragging || awaiting || modifying || photo && !region.IsEmpty || (Keyboard.Modifiers&ModifierKeys.Shift)==0 || input.Text.Length>0)return;
        if(e.Key!=Key.Right && e.Key!=Key.Left && e.Key!=Key.Up && e.Key!=Key.Down)return;
        e.Handled=true;
        if(region.IsEmpty){
            anchor=Pixel(Mouse.GetPosition(host));pointer=View(anchor);photo=false;
        }
        double step=(Keyboard.Modifiers&ModifierKeys.Control)==0?1:10;
        pointer.X+=e.Key==Key.Left?-step*ScaleX:e.Key==Key.Right?step*ScaleX:0;
        pointer.Y+=e.Key==Key.Up?-step*ScaleY:e.Key==Key.Down?step*ScaleY:0;
        region=new Rect(anchor,Pixel(pointer));DrawFrame();
    }
}
