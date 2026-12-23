using System;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXing;

internal static class LocalQr {
    public static Task<string> Read(BitmapSource frozen) {
        if(frozen==null || !frozen.IsFrozen) throw new ArgumentException("A frozen bitmap is required.","frozen");
        return Task.Run(delegate {
            BitmapSource image=frozen;
            if(image.PixelWidth<21 || image.PixelHeight<21) return null;
            double scale=4096.0/Math.Max(image.PixelWidth,image.PixelHeight);
            if(scale<1) image=new TransformedBitmap(image,new ScaleTransform(scale,scale));
            if(image.Format!=PixelFormats.Gray8) image=new FormatConvertedBitmap(image,PixelFormats.Gray8,null,0);
            int width=image.PixelWidth,height=image.PixelHeight;
            if(width<21 || height<21) return null;
            var pixels=new byte[checked(width*height)];
            image.CopyPixels(pixels,width,0);
            var reader=new BarcodeReaderGeneric();
            reader.Options.PossibleFormats=new[]{BarcodeFormat.QR_CODE};
            reader.Options.TryInverted=true;
            var result=reader.Decode(pixels,width,height,RGBLuminanceSource.BitmapFormat.Gray8);
            return result==null?null:result.Text;
        });
    }
}
