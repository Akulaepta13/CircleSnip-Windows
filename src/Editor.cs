using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Microsoft.Win32;
using Shape=System.Windows.Shapes.Path;

internal sealed class Editor {
    internal sealed class Frame {
        internal Rect Bounds;
        internal List<Drawing> Marks=new List<Drawing>();
        internal ImageBrush BlurInk;
        internal int BlurStep;
        internal Frame(Rect area){ Bounds=area; }
        internal Frame(Frame old){ Bounds=old.Bounds;Marks=new List<Drawing>(old.Marks); }
        internal static GeometryDrawing Cover(Rect box){
            var ink=new GeometryDrawing(Brushes.Black,null,new RectangleGeometry(box));
            ink.Freeze();
            return ink;
        }
        internal static bool IsCover(Drawing mark){
            var d=mark as GeometryDrawing;
            return d!=null && d.Brush==Brushes.Black && d.Geometry is RectangleGeometry;
        }
        internal void Paint(DrawingContext dc,BitmapSource image,Drawing preview=null,int step=1){
            dc.PushTransform(new TranslateTransform(-Bounds.Left,-Bounds.Top));
            dc.DrawImage(image,step>1?Bounds:new Rect(0,0,image.PixelWidth,image.PixelHeight));
            foreach(var mark in Marks)if(!IsCover(mark))dc.DrawDrawing(mark);
            if(preview!=null)dc.DrawDrawing(preview);
            foreach(var mark in Marks)if(IsCover(mark)){
                if(step==1)dc.DrawDrawing(mark);
                else dc.DrawRectangle(Brushes.Black,null,Rect.Inflate(mark.Bounds,step,step));
            }
            dc.Pop();
        }
        // Absolute mapping keeps the texture aligned to the pixels as the stroke grows.
        internal ImageBrush Blur(BitmapSource image,int step){
            if(BlurInk!=null && BlurStep==step)return BlurInk;
            var small=Flatten(image,step);
            int w=small.PixelWidth,h=small.PixelHeight;
            var pixels=new byte[checked(w*h*4)];
            var temp=new byte[pixels.Length];
            if(small.Format!=PixelFormats.Pbgra32)small=new FormatConvertedBitmap(small,PixelFormats.Pbgra32,null,0);
            small.CopyPixels(pixels,4*w,0);
            for(int pass=0;pass<2;pass++){
                Filter(pixels,temp,w,h);
                Filter(temp,pixels,h,w);
            }
            var bitmap=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,pixels,4*w);
            var brush=new ImageBrush(bitmap){ViewportUnits=BrushMappingMode.Absolute,Viewport=Bounds};
            brush.Freeze();
            return brush;
        }
        static void Filter(byte[] source,byte[] target,int w,int h){
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                int i=(y*w+x)*4,j=(x*h+y)*4;
                int a=x==0?i:i-4,b=x==w-1?i:i+4;
                for(int c=0;c<4;c++)target[j+c]=(byte)((source[a+c]+2*source[i+c]+source[b+c]+2)>>2);
            }
        }
        internal BitmapSource Flatten(BitmapSource image,int step=1){
            if(Marks.Count==0 || step>1){
                if(Bounds.Width!=image.PixelWidth || Bounds.Height!=image.PixelHeight)
                    image=new CroppedBitmap(image,new Int32Rect((int)Bounds.X,(int)Bounds.Y,(int)Bounds.Width,(int)Bounds.Height));
                if(step>1)image=new TransformedBitmap(image,new ScaleTransform(1.0/step,1.0/step));
                if(Marks.Count==0){image.Freeze();return image;}
            }
            int w=step>1?image.PixelWidth:(int)Bounds.Width,h=step>1?image.PixelHeight:(int)Bounds.Height;
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen()){
                if(step>1)dc.PushTransform(new ScaleTransform(w/Bounds.Width,h/Bounds.Height));
                Paint(dc,image,null,step);
                if(step>1)dc.Pop();
            }
            var output=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            output.Render(visual);output.Freeze();return output;
        }
    }
    sealed class Document {
        public readonly Shots.Shot Source;
        public Frame Current,Saved,Favorite;
        public FileInfo FavoriteFile;
        public readonly Stack<Frame> Undo=new Stack<Frame>(),Redo=new Stack<Frame>();
        public Document(Shots.Shot source){
            Source=source;
            Current=Saved=new Frame(new Rect(0,0,source.Image.PixelWidth,source.Image.PixelHeight));
        }
    }
    sealed class Picture : FrameworkElement {
        public Document Doc;
        public Drawing Preview;
        public Rect Crop;
        protected override void OnRender(DrawingContext dc){
            if(Doc==null)return;
            Doc.Current.Paint(dc,Doc.Source.Image,Preview);
            var area=Doc.Current.Bounds;
            dc.PushTransform(new TranslateTransform(-area.Left,-area.Top));
            if(!Crop.IsEmpty && Crop.Width>0 && Crop.Height>0){
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(162,6,12,23)),null,
                    new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(area),new RectangleGeometry(Crop)));
                dc.DrawRectangle(null,new Pen(Brushes.White,Math.Max(1,area.Width/630)),Crop);
            }
            dc.Pop();
        }
    }
    internal static Rect Pixels(Rect box,Rect area){
        var result=new Rect(new Point(Math.Floor(box.Left),Math.Floor(box.Top)),
            new Point(Math.Ceiling(box.Right),Math.Ceiling(box.Bottom)));
        result.Intersect(area);
        return result;
    }

    const string Layout=@"<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Title='Редактор CircleSnip' Background='#10141E'
        WindowStyle='None' WindowStartupLocation='CenterScreen' Width='1060' Height='740' MinWidth='680' MinHeight='420'
        FontFamily='Segoe UI Variable Text, Segoe UI' FontSize='14' Foreground='#F4F6FC' TextOptions.TextFormattingMode='Display'>
      <Window.Resources>
       <Style TargetType='Button'>
        <Setter Property='Foreground' Value='#EDF3FF'/><Setter Property='Background' Value='Transparent'/>
        <Setter Property='Height' Value='40'/><Setter Property='MinWidth' Value='40'/>
        <Setter Property='Padding' Value='9,0'/><Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
         <Border x:Name='box' CornerRadius='12' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'
           BorderThickness='1' BorderBrush='Transparent'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
         <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='Background' Value='#394861'/></Trigger>
          <Trigger Property='Tag' Value='selected'><Setter TargetName='box' Property='Background' Value='#F1F5FF'/><Setter Property='Foreground' Value='#172239'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#9FCAFF'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='box' Property='Opacity' Value='.7'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='box' Property='Opacity' Value='.35'/></Trigger>
         </ControlTemplate.Triggers>
        </ControlTemplate></Setter.Value></Setter>
       </Style>
      </Window.Resources>
      <Grid Background='#10141E'>
       <Grid.RowDefinitions><RowDefinition Height='60'/><RowDefinition/><RowDefinition Height='Auto'/><RowDefinition Height='47'/></Grid.RowDefinitions>
       <DockPanel Name='title' Background='#192233' LastChildFill='False'>
        <StackPanel Name='actions' Orientation='Horizontal' DockPanel.Dock='Right' Margin='0,0,10,0'/>
        <StackPanel Margin='22,0,16,0' VerticalAlignment='Center'>
         <TextBlock Text='CircleSnip' FontWeight='SemiBold' FontSize='16'/>
         <TextBlock Name='size' FontSize='12' Foreground='#B6C6DF'/>
        </StackPanel>
        <StackPanel Name='gallery' Orientation='Horizontal' VerticalAlignment='Center'/>
       </DockPanel>
       <Viewbox Name='fit' Grid.Row='1' Margin='22' Stretch='Uniform'>
        <Canvas Name='stage' ClipToBounds='True' Background='#202838'/>
       </Viewbox>
       <Border Grid.Row='2' HorizontalAlignment='Center' BorderThickness='1' BorderBrush='#49E0ECFF'
          CornerRadius='23' Padding='8'>
        <Border.Background><LinearGradientBrush StartPoint='0,0' EndPoint='.75,1'>
         <GradientStop Color='#293550' Offset='0'/><GradientStop Color='#1B253D' Offset='.52'/><GradientStop Color='#141D33' Offset='1'/>
        </LinearGradientBrush></Border.Background>
        <StackPanel Name='tools' Orientation='Horizontal'/>
       </Border>
       <TextBlock Name='tip' Grid.Row='3' Foreground='#BFCEE7' HorizontalAlignment='Center' VerticalAlignment='Center'
         Margin='16,0' TextTrimming='CharacterEllipsis'/>
      </Grid></Window>";

    readonly Window window=(Window)XamlReader.Parse(Layout);
    readonly Picture picture=new Picture();
    readonly Border footprint=new Border{IsHitTestVisible=false,Visibility=Visibility.Collapsed,
        BorderBrush=Brushes.Black,Opacity=.84,RenderTransform=new TranslateTransform(),
        Child=new Border{BorderBrush=Brushes.White}};
    readonly Document[] docs;
    Document Doc {get{return picture.Doc;}}
    readonly Canvas stage;
    readonly TextBlock tip;
    readonly Button undo,redo,auto,favorite,thickness;
    readonly List<Button> modes=new List<Button>(),swatches=new List<Button>(),tabs=new List<Button>();
    readonly Button[] strengths=new Button[3];
    readonly string[] names={"Кисть","Стрелка","Текст","Размытие","Обрезать","Прямоугольник","Овал"};
    readonly SolidColorBrush[] colors={new SolidColorBrush(Color.FromRgb(255,100,105)),
        new SolidColorBrush(Color.FromRgb(255,208,86)),new SolidColorBrush(Color.FromRgb(105,219,255)),Brushes.White};
    const int Redact=7;
    int tool,color,weight=1,blur=1;
    Point first;
    Pen stroke;
    PolyLineSegment line;
    TextBox entry;
    bool busy,closing;
    T Get<T>(string key) where T:class {return (T)window.FindName(key);}
    static Button ButtonAt(Panel target,string label,object content,Action action){
        var button=new Button{Content=content,ToolTip=label};
        ToolTipService.SetInitialShowDelay(button,290);
        AutomationProperties.SetName(button,label);
        button.Click+=delegate{action();};
        target.Children.Add(button);
        return button;
    }
    static Button Icon(Panel panel,string label,string path,Action action,string caption=null,int size=19){
        var glyph=new Shape{Data=Geometry.Parse(path),StrokeThickness=size>14?1.7:1.1,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Stretch=Stretch.Uniform,
            Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
        var row=new StackPanel{Orientation=Orientation.Horizontal};
        row.Children.Add(glyph);
        if(caption!=null)row.Children.Add(new TextBlock{Text=caption,Margin=new Thickness(8,0,1,0),VerticalAlignment=VerticalAlignment.Center});
        var button=ButtonAt(panel,label,row,action);
        glyph.SetBinding(Shape.StrokeProperty,new System.Windows.Data.Binding("Foreground"){Source=button});
        return button;
    }
    static void Gap(Panel panel){
        panel.Children.Add(new Border{Width=1,Height=22,Margin=new Thickness(8,0,8,0),
            Background=new SolidColorBrush(Color.FromArgb(58,222,235,255))});
    }
    public Editor(Shots.Shot[] group,Point? source=null){
        WindowChrome.SetWindowChrome(window,new WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(6),
            GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false});
        docs=group.Select(s=>new Document(s)).ToArray();
        var area=SystemParameters.WorkArea;
        window.Width=Math.Min(window.Width,area.Width*.92);window.Height=Math.Min(window.Height,area.Height*.94);
        var actions=Get<StackPanel>("actions");
        var tools=Get<StackPanel>("tools");
        tip=Get<TextBlock>("tip");
        stage=Get<Canvas>("stage");
        picture.IsHitTestVisible=false;
        stage.Children.Add(picture);
        stage.Children.Add(footprint);
        var gallery=Get<StackPanel>("gallery");
        if(docs.Length>1)foreach(var doc in docs){
            var item=doc;
            var preview=new Image{Source=doc.Source.Image,Width=38,Height=28,Stretch=Stretch.Uniform};
            var tab=ButtonAt(gallery,"Снимок "+(tabs.Count+1),preview,delegate{Select(item);});
            tab.Padding=new Thickness(5,0,5,0);
            tabs.Add(tab);
        }
        favorite=Icon(actions,"Сохранить копию в «Избранное»","M12 2L15.1 8.5 22 9.5 17 14.4 18.2 21.3 12 18 5.8 21.3 7 14.4 2 9.5 8.9 8.5Z",
            delegate{Save(false,true);});
        var copy=Icon(actions,"Копировать (Ctrl+C)","M9 8H19Q21 8 21 10V20Q21 22 19 22H9Q7 22 7 20V10Q7 8 9 8 M4 16H3Q2 16 2 15V4Q2 2 4 2H14Q16 2 16 4V5",
            Copy,"Копировать");
        ((FrameworkElement)window.Content).SizeChanged+=delegate(object s,SizeChangedEventArgs e){
            ((StackPanel)copy.Content).Children[1].Visibility=e.NewSize.Width<755?Visibility.Collapsed:Visibility.Visible;
        };
        Icon(actions,"Сохранить PNG (Ctrl+S)","M4 3H16L21 8V21H3V3Z M8 3V9H15V3 M8 21V14H16V21",
            delegate{Save(false);},"Сохранить").Background=new SolidColorBrush(Color.FromRgb(53,72,104));
        Icon(actions,"Сохранить как… (Ctrl+Shift+S)","M12 3V15M7 10L12 15 17 10M3 15V21H21V15",delegate{Save(true);});
        Gap(actions);
        Icon(actions,"Свернуть","M1 6H11",delegate{window.WindowState=WindowState.Minimized;},null,12);
        Icon(actions,"Развернуть или восстановить","M1 1H11V11H1Z",Maximize,null,12);
        Icon(actions,"Закрыть (Esc)","M1 1L11 11M1 11L11 1",window.Close,null,12);
        Get<DockPanel>("title").MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
            if(e.ClickCount==2)Maximize();
            else if(e.LeftButton==MouseButtonState.Pressed)window.DragMove();
        };
        undo=Icon(tools,"Отменить (Ctrl+Z)","M9 4L3 10 9 16 M4 10H15A6 6 0 0 1 15 22",delegate{History(false);});
        redo=Icon(tools,"Повторить (Ctrl+Y)","M15 4L21 10 15 16 M20 10H9A6 6 0 0 0 9 22",delegate{History(true);});
        Gap(tools);
        string[] paths={"M4 15L16 3Q18 1 20 3L21 4Q23 6 21 8L9 20 2 22Z M14 5L19 10",
            "M3 21L21 3M7 3H21V17","M3 7V4H21V7 M12 4V20 M8 20H16",
            "M2 12A10 10 0 1 0 22 12A10 10 0 1 0 2 12Z M12 5.6h.1 M8.8 8.8h.1 M12 8.8h.1 M15.2 8.8h.1 "+
            "M5.6 12h.1 M8.8 12h.1 M12 12h.1 M15.2 12h.1 M18.4 12h.1 M8.8 15.2h.1 M12 15.2h.1 M15.2 15.2h.1 M12 18.4h.1",
            "M6 2V18H22 M2 6H18V22","M3 4H21V20H3Z","M3 12A9 9 0 1 0 21 12A9 9 0 1 0 3 12Z"};
        for(int i=0;i<names.Length;i++){
            int k=i;
            var mode=Icon(tools,names[i],paths[i],delegate{Mode(k);});
            mode.Padding=new Thickness(6,0,6,0);mode.MinWidth=35;
            modes.Add(mode);
        }
        auto=Icon(tools,"Скрыть номера, IP и почту на устройстве","M10 3L12 10 19 12 12 14 10 21 8 14 1 12 8 10Z M20 1V7M17 4H23",DetectText,"Авто");
        Gap(tools);
        var labels=new[]{"Коралловый","Жёлтый","Голубой","Белый"};
        for(int i=0;i<colors.Length;i++){
            int k=i;
            var dot=new Border{Width=16,Height=16,Background=colors[k],CornerRadius=new CornerRadius(8)};
            var ring=new Border{Child=dot,Padding=new Thickness(3),BorderThickness=new Thickness(1.5),CornerRadius=new CornerRadius(14)};
            var swatch=ButtonAt(tools,labels[i],ring,delegate{Tint(k);});
            swatch.MinWidth=31;swatch.Padding=new Thickness(3,0,3,0);
            swatches.Add(swatch);
        }
        var sample=new Border{Background=Brushes.White,Height=4,Width=19,CornerRadius=new CornerRadius(4)};
        thickness=ButtonAt(tools,"Толщина линии и размер текста",sample,delegate{
            weight=(weight+1)%3;sample.Height=2+2*weight;
            Tell((tool==2?"Размер текста — ":tool==3?"Диаметр кисти — ":"Толщина линии — ")+Math.Round(tool==2?TextSize:Width,1)+" px");
        });
        string[] levels={"Слабо","Средне","Сильно"};
        for(int i=0;i<levels.Length;i++){
            int k=i;
            strengths[i]=ButtonAt(tools,"Размытие · "+levels[i],levels[i],delegate{blur=k;Mode(3);});
            strengths[i].Padding=new Thickness(4,0,4,0);
        }
        stage.MouseLeftButtonDown+=Start;
        stage.MouseMove+=Move;
        stage.MouseLeave+=delegate{footprint.Visibility=Visibility.Collapsed;};
        stage.MouseLeftButtonUp+=Finish;
        stage.LostMouseCapture+=delegate{if(!stage.IsMouseCaptured)Cancel();};
        window.PreviewKeyDown+=Keys;
        window.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
            if(closing)return;
            CommitText();
            if(busy){e.Cancel=true;return;}
            if(docs.Any(d=>d.Saved!=d.Current) && MessageBox.Show(window,
                "Изменения не сохранены. Закрыть редактор и потерять их?","CircleSnip",
                MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)e.Cancel=true;
            if(!e.Cancel)closing=true;
        };
        Select(docs[0]);Tint(0);Mode(0);
        if(Shots.Animate){
            var origin=source??group[0].Release;
            window.Loaded+=delegate{Enter(origin);};
        }
    }
    void Enter(Point? origin){
        if(!window.IsVisible || stage.IsMouseCaptured || entry!=null)return;
        double w=stage.Width,h=stage.Height;
        var p=origin.HasValue?stage.PointFromScreen(origin.Value):new Point(w*.5,h*.5);
        p.X=Math.Max(0,Math.Min(w,p.X));p.Y=Math.Max(0,Math.Min(h,p.Y));
        // Reveal the actual pixels from the release point. The input surface never moves.
        var full=new Rect(0,0,w,h);
        var mask=new RectangleGeometry(full);
        var reveal=new RectAnimation(new Rect(.12*p.X,.12*p.Y,.88*w,.88*h),full,TimeSpan.FromMilliseconds(205)){
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
        reveal.Completed+=delegate{if(picture.Clip==mask)picture.Clip=null;};
        picture.Clip=mask;
        mask.BeginAnimation(RectangleGeometry.RectProperty,reveal);
        var bar=(FrameworkElement)VisualTreeHelper.GetParent(Get<StackPanel>("tools"));
        var lift=new TranslateTransform();
        bar.RenderTransform=lift;
        lift.BeginAnimation(TranslateTransform.YProperty,Shots.Arrive(7,0,180));
        bar.BeginAnimation(UIElement.OpacityProperty,Shots.Arrive(.24,1,155));
        Get<DockPanel>("title").BeginAnimation(UIElement.OpacityProperty,Shots.Arrive(.42,1,135));
    }
    public void Show(){window.Show();window.Activate();}
    void Maximize(){window.WindowState=window.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
    void Tell(string text){tip.Text=text;tip.ToolTip=text;}
    void Select(Document item){
        CommitText();Cancel();
        picture.Doc=item;
        for(int i=0;i<tabs.Count;i++)tabs[i].Tag=item==docs[i]?"selected":null;
        Refresh();
    }
    void Mode(int index){
        CommitText();Cancel();tool=index;
        for(int i=0;i<modes.Count;i++)modes[i].Tag=i==tool?"selected":null;
        auto.Tag=tool==Redact?"selected":null;
        thickness.IsEnabled=tool!=4 && tool!=Redact;
        thickness.ToolTip=tool==3?"Диаметр кисти размытия":"Толщина линии и размер текста";
        AutomationProperties.SetName(thickness,(string)thickness.ToolTip);
        footprint.Visibility=Visibility.Collapsed;
        foreach(var button in swatches){
            button.IsEnabled=thickness.IsEnabled;
            button.Visibility=tool==3?Visibility.Collapsed:Visibility.Visible;
        }
        for(int i=0;i<strengths.Length;i++){
            strengths[i].Visibility=tool==3?Visibility.Visible:Visibility.Collapsed;
            strengths[i].Tag=i==blur?"selected":null;
        }
        stage.Cursor=tool==2?Cursors.IBeam:Cursors.Cross;
        Tell("");
    }
    void Tint(int index){
        color=index;
        for(int i=0;i<swatches.Count;i++)((Border)swatches[i].Content).BorderBrush=i==index?Brushes.White:Brushes.Transparent;
    }
    void Refresh(){
        picture.Clip=null;
        var area=Doc.Current.Bounds;
        stage.Width=picture.Width=area.Width;stage.Height=picture.Height=area.Height;
        picture.InvalidateVisual();
        Get<TextBlock>("size").Text=area.Width+" × "+area.Height+" px"+(Doc.Saved!=Doc.Current?"  •":"");
        undo.IsEnabled=Doc.Undo.Count>0;redo.IsEnabled=Doc.Redo.Count>0;
        bool marked=Doc.Favorite==Doc.Current;
        favorite.Tag=marked?"selected":null;
        favorite.ToolTip=marked?"Копия в «Избранном» · "+Doc.FavoriteFile.Name:"Сохранить копию в «Избранное»";
        Tell("");
    }
    void Apply(Frame frame){
        Doc.Undo.Push(Doc.Current);Doc.Current=frame;Doc.Redo.Clear();Refresh();
    }
    void Add(Drawing mark){
        mark.Freeze();
        var next=new Frame(Doc.Current);next.Marks.Add(mark);Apply(next);
    }
    void History(bool forward){
        Cancel();
        var from=forward?Doc.Redo:Doc.Undo;
        if(from.Count==0)return;
        (forward?Doc.Undo:Doc.Redo).Push(Doc.Current);
        Doc.Current=from.Pop();Refresh();
    }
    void Keys(object sender,KeyEventArgs e){
        if(busy){e.Handled=true;return;}
        bool ctrl=(Keyboard.Modifiers&ModifierKeys.Control)!=0;
        if(e.Key==Key.Escape){
            if(entry!=null)RemoveText();
            else if(stage.IsMouseCaptured)Cancel();
            else window.Close();
        } else if(entry!=null && e.Key==Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))CommitText();
        else if(ctrl && e.Key==Key.S)Save(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        else if(entry==null && ctrl && e.Key==Key.C)Copy();
        else if(entry==null && ctrl && (e.Key==Key.Z || e.Key==Key.Y))History(e.Key==Key.Y);
        else return;
        e.Handled=true;
    }
    double Units {
        get {
            var fit=Get<Viewbox>("fit");
            if(fit.ActualWidth<1 || fit.ActualHeight<1)return 1;
            return Math.Max(.35,Math.Min(6,Math.Max(stage.Width/fit.ActualWidth,stage.Height/fit.ActualHeight)));
        }
    }
    double Width {get{return Math.Max(1,Units*(tool==3?(weight==0?14:weight==1?32:64):(weight==0?2:weight==1?5:9)));}}
    int BlurStep {get{return blur==0?4:blur==1?8:15;}}
    double TextSize {get{return Math.Max(7,Math.Round(Units*(weight==0?16:weight==1?25:38)));}}
    Point Location(MouseEventArgs e){
        var at=e.GetPosition(stage);
        var bounds=Doc.Current.Bounds;
        return new Point(Math.Max(0,Math.Min(at.X,bounds.Width))+bounds.Left,
            Math.Max(0,Math.Min(at.Y,bounds.Height))+bounds.Top);
    }
    void Start(object sender,MouseButtonEventArgs e){
        if(busy || entry!=null && entry.IsMouseOver)return;
        CommitText();
        BeginStroke(Location(e),stage.CaptureMouse);
    }
    void BeginStroke(Point at,Func<bool> capture){
        picture.Clip=null;
        first=at;
        if(tool==2){TextAt(first);return;}
        // CaptureMouse synchronously raises MouseMove. Build the stroke before taking capture.
        if(tool==0 || tool==3){
            Brush ink=colors[color];
            if(tool==3){
                try{ink=Doc.Current.Blur(Doc.Source.Image,BlurStep);}
                catch(Exception ex){Cancel();Tell("Не удалось размыть область. "+ex.Message);return;}
            }
            stroke=new Pen(ink,Width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
            picture.Preview=new GeometryDrawing(ink,null,new EllipseGeometry(first,stroke.Thickness/2,stroke.Thickness/2));
        }
        if(!capture()){Cancel();return;}
        picture.InvalidateVisual();
    }
    internal static Drawing Arrow(Point from,Point end,double width,Brush ink){
        var v=end-from;
        double length=v.Length;
        if(length<1)return null;
        v.Normalize();
        var n=new Vector(-v.Y,v.X);
        var tip=end-v*Math.Min(length*.56,width*3+7);
        var d=n*(width/2);
        var side=n*Math.Min(length*.29,width*1.6+2);
        var shape=new StreamGeometry();
        using(var dc=shape.Open()){
            dc.BeginFigure(from-d,true,true);
            dc.PolyLineTo(new[]{from+d,tip+d,tip+side,end,tip-side,tip-d},true,false);
        }
        return new GeometryDrawing(ink,null,shape);
    }
    void Move(object sender,MouseEventArgs e){
        if(tool==3 && stage.IsMouseOver){
            double diameter=stroke==null?Width:stroke.Thickness;
            if(footprint.Width!=diameter){
                footprint.Height=footprint.Width=diameter;
                var inside=(Border)footprint.Child;
                inside.CornerRadius=footprint.CornerRadius=new CornerRadius(diameter/2);
                inside.BorderThickness=footprint.BorderThickness=new Thickness(Units);
            }
            var at=e.GetPosition(stage);
            var offset=(TranslateTransform)footprint.RenderTransform;
            offset.X=at.X-diameter/2;offset.Y=at.Y-diameter/2;
            footprint.Visibility=Visibility.Visible;
        }
        if(stage.IsMouseCaptured)ExtendStroke(Location(e));
    }
    void ExtendStroke(Point p){
        if(stroke!=null){
            var last=line==null?first:line.Points[line.Points.Count-1];
            if((p-last).LengthSquared<.36)return;
            if(line==null){
                line=new PolyLineSegment();
                var path=new PathGeometry(new[]{new PathFigure(first,new PathSegment[]{line},false)});
                picture.Preview=new GeometryDrawing(null,stroke,path);
                picture.InvalidateVisual();
            }
            line.Points.Add(p);
            return;
        }
        if(tool==1)picture.Preview=Arrow(first,p,Width,colors[color]);
        if(tool==Redact)picture.Preview=Frame.Cover(Pixels(new Rect(first,p),Doc.Current.Bounds));
        if(tool==4)picture.Crop=Pixels(new Rect(first,p),Doc.Current.Bounds);
        if(tool==5 || tool==6){
            var b=new Rect(first,p);
            Geometry shape=tool==5?(Geometry)new RectangleGeometry(b):new EllipseGeometry(b);
            picture.Preview=b.Width<1 || b.Height<1?null:new GeometryDrawing(null,new Pen(colors[color],Width),shape);
        }
        picture.InvalidateVisual();
    }
    void Cancel(){
        picture.Preview=null;picture.Crop=Rect.Empty;line=null;stroke=null;
        if(stage.IsMouseCaptured)stage.ReleaseMouseCapture();
        picture.InvalidateVisual();
    }
    void Finish(object sender,MouseButtonEventArgs e){
        if(stage.IsMouseCaptured)FinishStroke(Location(e));
    }
    void FinishStroke(Point p){
        ExtendStroke(p);
        var preview=picture.Preview;
        var crop=picture.Crop;
        var ink=stroke==null?null:stroke.Brush as ImageBrush;
        Cancel();
        if(tool==Redact && (p-first).Length<3*Units){
            var next=new Frame(Doc.Current);
            int mask=next.Marks.FindLastIndex(m=>Frame.IsCover(m) && m.Bounds.Contains(first));
            if(mask>=0){next.Marks.RemoveAt(mask);Apply(next);}
        } else if(tool==4){
            if(!crop.IsEmpty && crop.Width>=2 && crop.Height>=2 && crop!=Doc.Current.Bounds)Apply(new Frame(Doc.Current){Bounds=crop});
        } else if(preview!=null){
            Add(preview);
            if(ink!=null){Doc.Current.BlurInk=ink;Doc.Current.BlurStep=BlurStep;}
        }
    }
    void TextAt(Point at){
        var area=Doc.Current.Bounds;
        double size=TextSize;
        entry=new TextBox{FontSize=size,FontWeight=FontWeights.SemiBold,Foreground=colors[color],
            FontFamily=window.FontFamily,CaretBrush=Brushes.White,BorderThickness=new Thickness(0),
            Background=new SolidColorBrush(Color.FromArgb(165,16,22,36)),Padding=new Thickness(0),AcceptsReturn=true};
        double left=Math.Max(0,Math.Min(area.Width-size*3,at.X-area.Left));
        double top=Math.Max(0,Math.Min(area.Height-size*1.45,at.Y-area.Top));
        entry.MaxWidth=area.Width-left;entry.MaxHeight=area.Height-top;
        entry.MinWidth=Math.Min(entry.MaxWidth,3*size);
        entry.TextWrapping=TextWrapping.Wrap;
        Canvas.SetLeft(entry,left);Canvas.SetTop(entry,top);
        stage.Children.Add(entry);
        entry.LostKeyboardFocus+=delegate{CommitText();};
        entry.Focus();
    }
    void RemoveText(){
        var control=entry;entry=null;
        stage.Children.Remove(control);Tell("");
    }
    void CommitText(){
        if(entry==null)return;
        var input=entry;
        RemoveText();
        if(string.IsNullOrWhiteSpace(input.Text))return;
        var font=new Typeface(input.FontFamily,FontStyles.Normal,input.FontWeight,FontStretches.Normal);
        var text=new FormattedText(input.Text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,font,input.FontSize,input.Foreground,1);
        text.MaxTextWidth=Math.Max(1,input.MaxWidth-2);
        var at=new Point(Canvas.GetLeft(input)+Doc.Current.Bounds.X,Canvas.GetTop(input)+Doc.Current.Bounds.Y);
        var shape=text.BuildGeometry(at);
        var composite=new DrawingGroup();
        composite.Children.Add(new GeometryDrawing(null,new Pen(new SolidColorBrush(Color.FromArgb(130,0,0,0)),
            Math.Max(.8,input.FontSize*.07)){LineJoin=PenLineJoin.Round},shape));
        composite.Children.Add(new GeometryDrawing(input.Foreground,null,shape));
        Add(composite);
    }
    async void DetectText(){
        if(busy || !auto.IsEnabled)return;
        Mode(Redact);
        var doc=Doc;
        var frame=doc.Current;
        auto.IsEnabled=false;
        Tell("Распознаю текст на устройстве…");
        try {
            var words=await LocalOcr.Read(frame.Flatten(doc.Source.Image));
            if(closing || busy || doc!=Doc || frame!=doc.Current || stage.IsMouseCaptured || tool!=Redact)return;
            var next=new Frame(frame);
            foreach(var found in LocalOcr.SensitiveBounds(words)){
                if(found.IsEmpty)continue;
                var r=found;
                r.Inflate(3,3);r.Offset(frame.Bounds.X,frame.Bounds.Y);
                r=Pixels(r,frame.Bounds);
                if(!r.IsEmpty && r.Width>0 && r.Height>0)next.Marks.Add(Frame.Cover(r));
            }
            int count=next.Marks.Count-frame.Marks.Count;
            if(count>0)Apply(next);
            Tell(count==0?"Ничего не распознано для скрытия. Проверьте снимок вручную":
                "Скрыто областей — "+count+". Проверьте результат. Нажмите на маску, чтобы снять её");
        }catch(Exception ex){Tell("Ошибка распознавания. "+ex.Message);}
        finally {auto.IsEnabled=true;}
    }
    void Wait(bool value){
        busy=value;
        ((UIElement)window.Content).IsEnabled=!value;
    }
    async void Copy(){
        if(busy)return;
        CommitText();Cancel();Wait(true);
        try {
            await Doc.Source.Pending;
            var bitmap=Doc.Current.Flatten(Doc.Source.Image);
            await Shots.Copy(bitmap);
            Shots.Resolved(Doc.Source,bitmap,false);
            Tell("Скопировано в буфер обмена");
        }catch(Exception ex){Tell("Не удалось скопировать. Повторите Ctrl+C. "+ex.Message);}
        finally{Wait(false);}
    }
    async void Save(bool saveAs,bool toFavorites=false){
        if(busy)return;
        CommitText();Cancel();
        string name=null;
        if(saveAs){
            var picker=new SaveFileDialog{FileName=Shots.Name(),DefaultExt=".png",Filter="Изображение PNG|*.png",OverwritePrompt=false};
            if(picker.ShowDialog(window)!=true)return;
            name=picker.FileName;
            if(!string.Equals(Path.GetExtension(name),".png",StringComparison.OrdinalIgnoreCase) || File.Exists(name)){
                Tell("Выберите новое имя файла с расширением .png");return;
            }
        }
        Wait(true);
        try {
            var shot=Doc.Source;
            await shot.Pending;
            if(toFavorites && Doc.Favorite==Doc.Current && Shots.Current(Doc.FavoriteFile)){
                Tell("Уже в «Избранном». "+Doc.FavoriteFile.FullName);return;
            }
            var bitmap=Doc.Current.Flatten(shot.Image);
            var directory=toFavorites?Path.Combine(Shots.Folder,"Избранное"):Shots.Destination(shot.App);
            var prior=toFavorites || Shots.SaveCopy?null:shot.File;
            var saved=await Shots.WriteAsync(bitmap,directory,prior,name);
            if(toFavorites){
                Doc.Favorite=Doc.Current;Doc.FavoriteFile=saved;
            } else {
                shot.File=saved;
                Shots.Resolved(shot,bitmap,true);
            }
            Doc.Saved=Doc.Current;
            Refresh();
            if(tabs.Count>0)((Image)tabs[Array.IndexOf(docs,Doc)].Content).Source=bitmap;
            if(toFavorites){Tell("Копия в «Избранном». "+saved.FullName);return;}
            try {
                await Shots.Copy(bitmap);
                Tell("Сохранено и скопировано. "+shot.File.FullName);
            }catch(Exception ex){Tell("PNG сохранён. Повторите копирование через Ctrl+C. "+ex.Message);}
        }catch(Exception ex){Tell("Не удалось сохранить. Повторите Ctrl+S или выберите другую папку. "+ex.Message);}
        finally{Wait(false);}
    }
}
