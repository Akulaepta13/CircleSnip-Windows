using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Media.Imaging;
using Point=System.Windows.Point;

static class OcrTest {
    static BitmapSource Fixture(int w,int h,bool dense=false) {
        using(var source=new Bitmap(w,h))
        using(var g=Graphics.FromImage(source))
        using(var font=new Font("Segoe UI",dense?14:28,GraphicsUnit.Pixel)) {
            g.Clear(Color.White);
            string[] lines={"Привет мир","Hello Windows","Поиск Google работает Windows","192.168.1.42   example.com   info@example.org",
                "+7 (999) 123-45-67","Текст Москва новая игра в браузере скачать видео поиск","Text and web search copy code test number settings" };
            if(dense)lines=new[]{"Добро јутро Љубљана Ћирилица Ђорђе","Dobar dan čaj žaba šuma ćirilica Đorđe",
                "Windows 125% · Снимок экрана 1920 x 1080","Запрос Lens, фрагмент, строка OCR 1234567890"};
            for(int i=0;i<lines.Length;i++)g.DrawString(lines[i],font,Brushes.Black,35,30+i*(dense?18:50));
            var data=source.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try {
                var result=BitmapSource.Create(w,h,144,144,System.Windows.Media.PixelFormats.Bgra32,null,data.Scan0,data.Stride*h,data.Stride);
                result.Freeze();
                return result;
            } finally {source.UnlockBits(data);}
        }
    }
    static void Check(bool value,string message) {
        if(!value) throw new Exception(message);
    }
    [STAThread] static void Main() {
        Console.OutputEncoding=System.Text.Encoding.UTF8;
        Console.WriteLine(LocalOcr.Languages);
        var dense=LocalOcr.Read(Fixture(570,150,true)).GetAwaiter().GetResult();
        Check(dense.Count>0 && dense.All(w=>w.Bounds.Top>=0 && w.Bounds.Right<=570),"dense bounds");
        Console.WriteLine("Dense text and Serbian, 14px: "+OcrSelection.Join(dense));
        foreach(var image in new[]{Fixture(920,420),Fixture(1920,1080),Fixture(12500,420)}) {
            var timer=Stopwatch.StartNew();
            var words=LocalOcr.Read(image).GetAwaiter().GetResult();
            Console.WriteLine("{0}x{1} {2} ms",image.PixelWidth,image.PixelHeight,timer.ElapsedMilliseconds);
            var text=OcrSelection.Join(words);
            Check(text.Contains("Привет мир") && text.Contains("Hello Windows") && text.Contains("Поиск Google работает Windows"),text);
            Check(text.Contains("новая игра в браузере") && text.Contains("Text and web search") && text.Contains("example.com"),text);
            Check(LocalOcr.SensitiveBounds(words).Count==3,"Expected one IP, one email and one phone");
            var phone=words.First(w=>w.Text.Contains("999")).Bounds;
            var click=new Point(phone.X+1,phone.Y+1);
            Check(OcrSelection.Join(OcrSelection.Select(words,click,click,false))=="+7 (999) 123-45-67","Phone click");
            var hello=words.First(w=>w.Text=="Hello").Bounds;
            Check(hello.X>=30 && hello.X<=50 && hello.Y>=80 && hello.Y<=100,"Coordinates should use source pixels");
            var a=new Point(hello.Left+hello.Width*.25,hello.Y+1);
            var b=new Point(hello.Left+hello.Width*.75,hello.Y+1);
            Check(OcrSelection.Join(OcrSelection.Select(words,b,a,false))=="ell","Reverse character drag");
            Check(OcrSelection.Join(OcrSelection.Select(words,a,b,true))=="Hello","Whole word drag");
            Check(OcrSelection.Hit(words,new Point(0,0))<0,"Blank hit");
        }
        Console.WriteLine("OCR passed: RU, EN, mixed, objects, masking, physical coordinates, selection.");
    }
}
