using System;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

static class SceneTest {
    static int exact,fallback;
    static void TryPoint(string file,int width,int x,int y,int boxWidth,int boxHeight){
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Web",file);
        if(!File.Exists(path))return;
        var image=new BitmapImage();
        image.BeginInit();image.UriSource=new Uri(path);image.DecodePixelWidth=width;image.CacheOption=BitmapCacheOption.OnLoad;image.EndInit();image.Freeze();
        var click=new Point(x,y);
        var r=ObjectBounds.Suggest(image,click);
        bool guessed=!r.IsEmpty;
        if(!guessed)r=ObjectBounds.Around(image,click);
        var target=new Rect(x-boxWidth/2,y-boxHeight/2,boxWidth,boxHeight);
        var common=Rect.Intersect(target,r);
        double overlap=common.Width*common.Height/(r.Width*r.Height+target.Width*target.Height-common.Width*common.Height);
        if(!r.Contains(click) || !new Rect(0,0,image.PixelWidth,image.PixelHeight).Contains(r) ||
            r.Width*r.Height>image.PixelWidth*image.PixelHeight*.55)throw new Exception("Unbounded region");
        if(guessed && overlap>.4)exact++;
        if(!guessed)fallback++;
        Console.WriteLine("{0} {1} {2} {3} {4:F2}",file,x,guessed?"bound":"crop",r,overlap);
    }
    [STAThread] static void Main(){
        const string forms=@"Wallpaper\ThemeB\img27.jpg";
        TryPoint(forms,1440,244,310,155,94);
        TryPoint(forms,1440,318,244,84,62);
        TryPoint(forms,1440,664,173,99,69);
        TryPoint(forms,1440,995,670,86,137);
        TryPoint(forms,1440,1170,532,177,462);
        TryPoint(@"Screen\img102.jpg",1260,630,392,74,74);
        Console.WriteLine("IoU > 0.4: "+exact+"; fallback: "+fallback);
    }
}
