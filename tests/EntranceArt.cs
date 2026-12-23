using System;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Bake the actual controls separately so the first layer can stagger their motion without loading WPF.
sealed partial class Motion {
    static void Bake(BinaryWriter output,FrameworkElement target,int padding){
        double w=target.ActualWidth+padding*2,h=target.ActualHeight+padding*2;
        const double scale=1.25;
        int width=(int)Math.Round(w*scale),height=(int)Math.Round(h*scale);
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            var offset=VisualTreeHelper.GetOffset(target);
            var brush=new VisualBrush(target){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(offset.X-padding,offset.Y-padding,w,h)};
            dc.DrawRectangle(brush,null,new Rect(0,0,width,height));
        }
        var pixels=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        pixels.Render(visual);
        var data=new byte[width*height*4];
        pixels.CopyPixels(data,width*4,0);
        if(Array.TrueForAll(data,b=>b==0))throw new Exception("Blank toolbar art: "+target.Name);
        output.Write(width);output.Write(height);output.Write(data);
    }
    [STAThread] static void Main(string[] args){
        foreach(bool light in new[]{false,true})
        using(var file=File.Create(Path.Combine(args[0],light?"Light.bin":"Dark.bin")))
        using(var output=new BinaryWriter(new DeflateStream(file,CompressionMode.Compress))){
            Window window;
            using(var source=File.OpenRead(@"src\Motion.xaml"))window=(Window)XamlReader.Load(source);
            var root=(Grid)window.Content;
            var dock=(Grid)window.FindName("dock");
            var tools=(FrameworkElement)window.FindName("tools");
            var field=(Border)window.FindName("field");
            var area=new Size(1536,864);
            dock.Opacity=1;
            field.Background=Brushes.Transparent;
            Palette(window,light,false);
            tools.Opacity=0;
            root.Measure(area);root.Arrange(new Rect(area));root.UpdateLayout();
            if(Math.Abs(dock.ActualWidth-610)>.01 || Math.Abs(dock.ActualHeight-57)>.01)
                throw new Exception("Update early toolbar geometry for "+dock.RenderSize);
            Bake(output,dock,32);
            tools.Opacity=1;
            Bake(output,field,0);
            Bake(output,(FrameworkElement)window.FindName("options"),0);
            foreach(string mode in new[]{"frame","video","type"}){
                var button=(Button)window.FindName(mode);
                button.Tag="active";
                root.UpdateLayout();
                Bake(output,(FrameworkElement)window.FindName("modes"),0);
                button.Tag=null;
            }
        }
    }
}
