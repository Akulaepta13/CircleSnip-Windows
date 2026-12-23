using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// The four-connected component must have a boundary inside our sample.
internal static class ObjectBounds {
    static int Distance(int a,int b){
        int blue=(a&255)-(b&255),green=((a>>8)&255)-((b>>8)&255),red=((a>>16)&255)-((b>>16)&255);
        return red*red+green*green+blue*blue;
    }
    // An ambiguous click stays local to the pointer. Only the screen button sends the whole frame.
    internal static Rect Around(BitmapSource image,Point point){
        int w=image.PixelWidth,h=image.PixelHeight;
        int size=Math.Max(1,Math.Min(384,Math.Min(w,h)/3));
        return new Rect(Math.Max(0,Math.Min(w-size,(int)point.X-size/2)),
            Math.Max(0,Math.Min(h-size,(int)point.Y-size/2)),size,size);
    }
    internal static Rect Suggest(BitmapSource image,Point point){
        const int radius=480;
        int x=(int)point.X,y=(int)point.Y;
        if(x<1 || y<1 || x>=image.PixelWidth-1 || y>=image.PixelHeight-1)return Rect.Empty;
        int ox=Math.Max(0,x-radius),oy=Math.Max(0,y-radius);
        int w=Math.Min(x+radius,image.PixelWidth)-ox,h=Math.Min(y+radius,image.PixelHeight)-oy;
        if(image.Format!=PixelFormats.Bgr32)image=new FormatConvertedBitmap(image,PixelFormats.Bgr32,null,0);
        int[] pixels=new int[w*h],queue=new int[w*h];
        image.CopyPixels(new Int32Rect(ox,oy,w,h),pixels,w*4,0);
        int center=(y-oy)*w+x-ox;
        var visited=new bool[pixels.Length];
        var component=Component(pixels,w,h,center,queue,visited,168);
        if(component.IsEmpty || component.Width*component.Height>w*h*.12){
            Array.Clear(visited,0,visited.Length);
            var compact=Component(pixels,w,h,center,queue,visited,58);
            if(!compact.IsEmpty && (component.IsEmpty || compact.Width*compact.Height<component.Width*component.Height*.3))component=compact;
        }
        if(component.IsEmpty || component.Width*component.Height>image.PixelWidth*image.PixelHeight*.38)return Rect.Empty;
        component.Offset(ox,oy);
        int pad=Math.Max(5,(int)Math.Min(component.Width,component.Height)/14);
        component.Inflate(pad,pad);component.Intersect(new Rect(0,0,image.PixelWidth,image.PixelHeight));
        return component;
    }
    static Rect Component(int[] pixels,int w,int h,int center,int[] queue,bool[] visited,int limit){
        int sample=pixels[center],minX=w,minY=h,maxX=0,maxY=0,tail=1;
        queue[0]=center;visited[center]=true;
        var steps=new[]{-1,1,-w,w};
        for(int head=0;head<tail;head++){
            int n=queue[head],col=n%w,row=n/w;
            if(row<1 || col<1 || row>=h-1 || col>=w-1)return Rect.Empty;
            minX=Math.Min(minX,col);maxX=Math.Max(maxX,col);
            minY=Math.Min(minY,row);maxY=Math.Max(maxY,row);
            foreach(int step in steps){
                int j=n+step;
                if(visited[j])continue;
                int delta=Distance(sample,pixels[j]);
                if(delta>limit*limit){visited[j]=true;continue;}
                if(delta>=68*68 && Distance(pixels[n],pixels[j])>24*24)continue;
                visited[j]=true;
                queue[tail++]=j;
            }
        }
        w=maxX-minX+1;h=maxY-minY+1;
        if(Math.Min(w,h)<16 || tail<w*h*.16)return Rect.Empty;
        return new Rect(minX,minY,w,h);
    }
}
