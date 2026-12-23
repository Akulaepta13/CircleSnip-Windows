using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class EdgeTest {
    const int Width=1280, Height=720;
    static readonly Brush Dark=new SolidColorBrush(Color.FromRgb(21,26,39));
    static readonly Brush Light=new SolidColorBrush(Color.FromRgb(248,249,252));
    static string folder;
    static void Assert(bool accepted,string message){if(!accepted)throw new Exception(message);}
    static void Save(BitmapSource image,string name) {
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using(var stream=File.Create(Path.Combine(folder,name+".png")))encoder.Save(stream);
    }
    static RenderTargetBitmap Image(Visual visual,int w,int h) {
        var image=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        image.Render(visual);
        return image;
    }
    static void Paint(BitmapSource image,string name,Brush background) {
        var frame=new DrawingVisual();
        using(var dc=frame.RenderOpen()) {
            var bounds=new Rect(0,0,image.PixelWidth,image.PixelHeight);
            dc.DrawRectangle(background,null,bounds);
            dc.DrawImage(image,bounds);
        }
        Save(Image(frame,image.PixelWidth,image.PixelHeight),name);
    }
    static int Alpha(BitmapSource image,int x,int y){
        var pixel=new byte[4];
        image.CopyPixels(new Int32Rect(x,y,1,1),pixel,4,0);
        return pixel[3];
    }
    static int Brightness(BitmapSource image,int x,int y,bool white) {
        var pixel=new byte[4];
        image.CopyPixels(new Int32Rect(x,y,1,1),pixel,4,0);
        return (pixel[0]+2*pixel[1]+pixel[2])/4+(white?255-pixel[3]:0);
    }
    static void Layout(EdgeLight light,int w,int h) {
        light.Measure(new Size(w,h));
        light.Arrange(new Rect(0,0,w,h));
        light.UpdateLayout();
    }
    [STAThread] static void Main(string[] args) {
        folder=AppDomain.CurrentDomain.BaseDirectory;
        var edge=new EdgeLight();
        Layout(edge,Width,Height);
        edge.Play(.86);
        var board=new DrawingVisual();
        var watch=new Stopwatch();
        int frames=0;
        using(var dc=board.RenderOpen()){
            var row=0;
            for(int ms=0;ms<=2400;ms+=10) {
                watch.Start();edge.Frame(ms);watch.Stop();
                if(ms>1100 && ms%100!=0)continue;
                var image=Image(edge,Width,Height);
                frames++;
                Assert(Alpha(image,Width/2,Height/2)==0,"centre");
                Assert(Alpha(image,Width/2,64)==0,"top overspill");
                if(ms==0 || ms==2400)Assert(Alpha(image,Width/2,Height-2)==0,"not cleared");
                if(ms==100)Assert(Alpha(image,Width/2,Height-2)>100 && Alpha(image,40,Height-2)==0,"bottom travel");
                if(ms==330)Assert(Alpha(image,2,Height-50)>100 && Alpha(image,2,55)==0,"side travel");
                if(ms==510)Assert(Alpha(image,Width/2,2)==0 && Alpha(image,78,2)>100,"top travel");
                if(ms==680 || ms==740 || ms==850) {
                    int x=Width/2-(ms==680?42:ms==740?110:221),y=10;
                    for(int j=11;j<23;j++)
                        if(Brightness(image,x,j,false)>Brightness(image,x,y,false))y=j;
                    Assert(y>=(ms==850?11:16),"crest too shallow "+ms+" y="+y);
                    foreach(bool white in new[]{false,true})
                        Assert(Brightness(image,x,y,white)>Brightness(image,x,y+3,white)+22,"crest contrast "+ms+" white="+white);
                    if(ms==850)Assert(Brightness(image,x,y,false)>Brightness(image,Width/2,y,false)+70,"outward travel");
                }
                if(ms>=110 && ms<600) {
                    double t=ms/600.0;
                    int s=(int)Math.Round((Width+Height)*(.7*t+.3*t*t*(3-2*t)));
                    int x=s<Width/2?Width/2-s:s<Width/2+Height?1:s-Width/2-Height;
                    int y=s<Width/2?Height-2:s<Width/2+Height?Height-1-(s-Width/2):1;
                    int a=Alpha(image,x,y),b=Alpha(image,Width-1-x,y);
                    Assert(Math.Abs(a-b)<=8,"asymmetric fronts "+ms+" "+a+" "+b);
                }
                if(ms>=540 && ms<=1100 && ms%20==0) {
                    int cw=820,ch=62;
                    var cap=new CroppedBitmap(image,new Int32Rect(Width/2-cw/2,0,cw,ch));
                    for(int side=0;side<2;side++){
                        var box=new Rect(side*(cw+6),row*(ch+3),cw,ch);
                        dc.DrawRectangle(side==0?Dark:Light,null,box);
                        dc.DrawImage(cap,box);
                    }
                    row++;
                }
                if(ms==120 || ms==320 || ms==560 || ms==680 || ms==740 || ms==850 || ms==1400 || ms==2100) {
                    Paint(image,"dark-"+ms,Dark);
                    Paint(image,"light-"+ms,Light);
                }
            }
        }
        Save(Image(board,1646,1885),"collision-v2");
        Console.WriteLine("PASS {0} offscreen frames, {1:F2}ms total for 241 animation ticks (draw time excluded)",frames,watch.Elapsed.TotalMilliseconds);
        foreach(var size in new[]{new Size(1920,1080),new Size(1024,768),new Size(720,1280),new Size(1281,719)}) {
            int w=(int)size.Width,h=(int)size.Height;
            Layout(edge,w,h);
            edge.Play(1);
            edge.Frame(735);
            var raster=Image(edge,w,h);
            Assert(Alpha(raster,w/2,h/2)==0 && Alpha(raster,w/2,4)>80,"size "+size);
            Assert(Math.Abs(Alpha(raster,w/2,h-3)-Alpha(raster,w/2-3,h-3))<6,"centre seam");
            if(w==1920 || w==1281)Paint(raster,"neutral-"+w,Dark);
            edge.FadeOut();
            edge.Frame(2000);
            Assert(Alpha(Image(edge,w,h),w/2,3)==0,"fade");
            edge.Play(.82);
            edge.Frame(383);
            edge.Stop();
            Assert(Alpha(Image(edge,w,h),w/2,h-3)==0,"stop");
        }
        Console.WriteLine("PASS 4 additional sizes, fade and stop");
        if(Array.IndexOf(args,"--frames")>=0) {
            Directory.CreateDirectory(Path.Combine(folder,"frames-v2"));
            Layout(edge,Width,Height);
            for(int pass=0;pass<2;pass++) {
                edge.Play(.86);
                for(int i=0;i<144;i++) {
                    edge.Frame(1000.0*i/60);
                    Paint(Image(edge,Width,Height),"frames-v2/"+(pass*144+i).ToString("D3"),pass==0?Dark:Light);
                }
                edge.Stop();
            }
        }
    }
}
