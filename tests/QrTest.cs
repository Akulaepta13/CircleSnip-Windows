using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXing;
using ZXing.QrCode;

static class QrTest {
    static void Check(int width,int height,string expected,bool inverted) {
        var pixels=new byte[width*height*4];
        if(expected!=null) {
            var writer=new BarcodeWriterPixelData {Format=BarcodeFormat.QR_CODE,
                Options=new QrCodeEncodingOptions {Width=width,Height=height,CharacterSet="UTF-8"}};
            pixels=writer.Write(expected).Pixels;
            if(inverted) for(int i=0;i<pixels.Length;i++) if(i%4!=3) pixels[i]=(byte)(255-pixels[i]);
        }
        var image=BitmapSource.Create(width,height,144,144,PixelFormats.Bgra32,null,pixels,4*width);
        image.Freeze();
        string decoded=LocalQr.Read(image).GetAwaiter().GetResult();
        if(decoded!=expected) throw new Exception("Unexpected decode: "+decoded);
    }

    [STAThread] static void Main() {
        Check(240,240,"https://example.org/one?a=1&b=2",false);
        Check(600,360,"Привет Windows",true);
        Check(900,600,null,false);
        Check(12,12,null,false);
        Console.WriteLine("QR passed: URL, inverted UTF-8, blank, too small.");
    }
}
