using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

sealed partial class Motion {
    static BitmapFrame GuideImage(string name){
        using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)){
            var image=BitmapFrame.Create(source,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            image.Freeze();
            return image;
        }
    }
    bool Guide(Window owner){
        Window view;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Guide.xaml"))
            view=(Window)XamlReader.Load(stream);
        if(owner!=null){view.Owner=owner;view.WindowStartupLocation=WindowStartupLocation.CenterOwner;}
        view.MaxHeight=SystemParameters.WorkArea.Height-8;
        view.Width=Math.Min(view.Width,SystemParameters.WorkArea.Width-8);
        ReadTheme();
        PreferencePalette(view,lightTheme,SystemParameters.HighContrast);
        view.Icon=((Image)view.FindName("dove")).Source=GuideImage("Dove.png");
        ((Image)view.FindName("photo")).Source=GuideImage("Practice.jpg");
        var stage=(Grid)view.FindName("scene");
        var marker=(Border)view.FindName("area");
        var caption=(TextBlock)view.FindName("caption");
        var body=(StackPanel)view.FindName("body");
        var offlineBox=(CheckBox)view.FindName("offline");
        var start=(Button)view.FindName("start");
        var trial=(Button)view.FindName("trial");
        var privacy=(TextBlock)view.FindName("privacy");
        string normal=privacy.Text;
        Action privacyNote=delegate{
            privacy.Text=offlineBox.IsChecked==true?"Поиск и перевод отключены. Снимки и копирование текста работают локально. Изменить выбор можно в настройках приватности.":normal;
        };
        offlineBox.IsChecked=offline;privacyNote();
        offlineBox.Click+=delegate{privacyNote();};
        ((Button)view.FindName("exit")).Click+=delegate{view.Close();};
        view.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;view.Close();}};
        ((DockPanel)view.FindName("header")).MouseLeftButtonDown+=(s,e)=>{
            if(e.LeftButton==MouseButtonState.Pressed)view.DragMove();
        };
        bool effects=animate.IsChecked==true && SystemParameters.ClientAreaAnimation;
        view.Loaded+=delegate{
            if(effects){
                var shift=new TranslateTransform();
                body.RenderTransform=shift;
                shift.BeginAnimation(TranslateTransform.YProperty,Glide(9,0,255));
                Fade(body,.2,1,190);
            }
        };
        Action<Rect,int,bool> show=(box,kind,done)=>{
            Canvas.SetLeft(marker,box.X);Canvas.SetTop(marker,box.Y);
            marker.Width=box.Width;marker.Height=box.Height;
            marker.BorderBrush=kind==0?Brushes.White:kind==1?Brushes.LightSkyBlue:Brushes.PeachPuff;
            if(marker.Visibility!=Visibility.Visible || done)marker.Background=new SolidColorBrush(Color.FromArgb((byte)(kind==1?120:40),48,149,255));
            marker.Visibility=Visibility.Visible;
            caption.Visibility=done?Visibility.Visible:Visibility.Collapsed;
            if(!done)return;
            caption.Text=kind==0?"Снимок   ·   "+(int)box.Width+" × "+(int)box.Height:
                kind==1?"Копировать    Найти    Перевести":"В Lens попала бы эта область";
            if(effects)Fade(caption,0,1,140);
        };
        var words=new Rect(126,440,327,66);
        var peak=new Rect(65,55,430,282);
        ((Button)view.FindName("shot")).Click+=delegate{show(peak,0,true);};
        ((Button)view.FindName("word")).Click+=delegate{show(words,1,true);};
        ((Button)view.FindName("lens")).Click+=delegate{show(new Rect(108,75,320,200),2,true);};
        var origin=new Point();
        int action=0;
        MouseButton button=MouseButton.Left;
        stage.MouseDown+=(s,e)=>{
            if(stage.IsMouseCaptured || (e.ChangedButton!=MouseButton.Left && e.ChangedButton!=MouseButton.Right))return;
            button=e.ChangedButton;origin=e.GetPosition(stage);
            action=button==MouseButton.Left?0:words.Contains(origin)?1:2;
            marker.Visibility=Visibility.Hidden;
            if(stage.CaptureMouse())show(action==1?words:new Rect(origin,origin),action,false);
        };
        Action<Point,bool> update=(pt,done)=>{
            var box=new Rect(origin,new Point(Math.Max(0,Math.Min(1120,pt.X)),Math.Max(0,Math.Min(630,pt.Y))));
            if(action==1)box=words;
            else if(done && (box.Width<9 || box.Height<9)){
                box=new Rect(Math.Max(0,Math.Min(820,origin.X-150)),Math.Max(0,Math.Min(450,origin.Y-90)),300,180);
            }
            show(box,action,done);
        };
        stage.MouseMove+=(s,e)=>{if(stage.IsMouseCaptured)update(e.GetPosition(stage),false);};
        stage.MouseUp+=(s,e)=>{
            if(!stage.IsMouseCaptured || button!=e.ChangedButton)return;
            update(e.GetPosition(stage),true);
            stage.ReleaseMouseCapture();
        };
        if(owner!=null){
            ((StackPanel)view.FindName("choices")).Visibility=Visibility.Collapsed;
            ((TextBlock)view.FindName("startup")).Text=privateMode?"В локальном режиме Google отключён.":"В рабочем режиме поиск отправит область в Google.";
            trial.Visibility=Visibility.Collapsed;
            start.Content="Готово";
            start.Click+=delegate{view.Close();};
        }else{
            Action<bool> accept=enable=>{
                if(enable && !SetStartup(view,true))return;
                offline=offlineBox.IsChecked==true;
                snipKeys=true;
                if(Hotkeys.IsSnipping(shortcut))shortcut="";
                view.DialogResult=true;
            };
            start.Click+=delegate{accept(true);};
            trial.Click+=delegate{accept(false);};
        }
        return view.ShowDialog()==true;
    }
}
