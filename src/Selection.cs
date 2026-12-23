using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

sealed class Selection : FrameworkElement {
    readonly ImageBrush pixels=new ImageBrush{ViewportUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill};
    readonly RectangleGeometry cut=new RectangleGeometry();
    static readonly Pen white=new Pen(Brushes.White,1.15),outline=new Pen(Brushes.White,1.65),
        corners=new Pen(Brushes.White,4){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
    Pen[] halo;
    Brush tint;
    static Pen Colored(Brush source,double width,double alpha){
        var b=source.CloneCurrentValue();
        b.RelativeTransform=source.RelativeTransform;
        b.Opacity=source.Opacity*alpha;
        return new Pen(b,width);
    }
    bool lens,held;
    Point start;
    readonly System.Diagnostics.Stopwatch clock=new System.Diagnostics.Stopwatch();
    public Selection(){RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.NearestNeighbor);}
    public void Clear(){
        Stop();
        cut.Rect=Rect.Empty;
        pixels.ImageSource=null;
        halo=null;tint=null;
        InvalidateVisual();
    }
    public void Show(BitmapSource source,Rect full,Rect box,bool photo,Brush color,bool wave,bool dragging,Point anchor){
        held=dragging;start=anchor;
        if(box.IsEmpty || box.Width<.5 || box.Height<.5){if(!cut.Rect.IsEmpty)Clear();return;}
        if(pixels.ImageSource!=source)pixels.ImageSource=source;
        if(pixels.Viewport!=full)pixels.Viewport=full;
        bool refresh=cut.Rect.IsEmpty || lens!=photo;
        lens=photo;
        cut.Rect=box;
        if(photo){
            cut.RadiusX=cut.RadiusY=Math.Min(17,Math.Min(box.Width,box.Height)*.25);
            if(color!=null && tint!=color){
                tint=color;
                halo=new[]{Colored(color,26,.027),Colored(color,20,.042),Colored(color,15,.06),Colored(color,11,.085),
                    Colored(color,8,.13),Colored(color,5.5,.21),Colored(color,3.5,.47)};
            }
            if(color==null){halo=null;tint=null;}
            if(wave && !clock.IsRunning){clock.Restart();CompositionTarget.Rendering+=Ripple;}
            InvalidateVisual();
        }else{
            if(refresh){cut.RadiusX=cut.RadiusY=0;InvalidateVisual();}
        }
        if(!wave)Stop();
    }
    void Stop(){
        if(!clock.IsRunning)return;
        CompositionTarget.Rendering-=Ripple;clock.Reset();
    }
    void Ripple(object sender,EventArgs e){
        if(clock.ElapsedMilliseconds>=380)Stop();
        InvalidateVisual();
    }
    static void Corner(StreamGeometryContext ctx,Point p,double dx,double dy,double a,double r){
        ctx.BeginFigure(new Point(p.X+a*dx,p.Y),false,false);
        ctx.LineTo(new Point(p.X+r*dx,p.Y),true,false);
        ctx.QuadraticBezierTo(p,new Point(p.X,p.Y+r*dy),true,true);
        ctx.LineTo(new Point(p.X,p.Y+a*dy),true,false);
    }
    void Side(StreamGeometryContext ctx,Point start,Point end,Point corner,Point next,int index){
        Vector span=end-start;double time=clock.Elapsed.TotalMilliseconds;
        int n=(int)Math.Ceiling(span.Length/12);
        Vector normal=new Vector(-span.Y,span.X);normal.Normalize();
        double amplitude=1.45*Math.Pow(Math.Max(0,1-time/380),1.7);
        for(int i=1;i<=n;i++){
            double u=(double)i/n;
            ctx.LineTo(start+span*u+normal*(Math.Sin(Math.PI*u)*Math.Sin(12*u-time*.022+index)*amplitude),true,true);
        }
        ctx.QuadraticBezierTo(corner,next,true,true);
    }
    Geometry Wave(Rect b,double r){
        var path=new StreamGeometry();
        using(var c=path.Open()){
            Vector dx=new Vector(r,0),dy=new Vector(0,r);
            c.BeginFigure(b.TopLeft+dx,false,true);
            Side(c,b.TopLeft+dx,b.TopRight-dx,b.TopRight,b.TopRight+dy,0);
            Side(c,b.TopRight+dy,b.BottomRight-dy,b.BottomRight,b.BottomRight-dx,1);
            Side(c,b.BottomRight-dx,b.BottomLeft+dx,b.BottomLeft,b.BottomLeft-dy,2);
            Side(c,b.BottomLeft-dy,b.TopLeft+dy,b.TopLeft,b.TopLeft+dx,3);
        }
        return path;
    }
    protected override void OnRender(DrawingContext dc){
        Rect b=cut.Rect;
        if(b.IsEmpty)return;
        dc.DrawGeometry(pixels,lens?null:white,cut);
        if(!lens)return;
        double r=cut.RadiusX,a=Math.Min(26,.46*Math.Min(b.Width,b.Height));
        Geometry shape=clock.IsRunning?Wave(b,r):cut;
        if(halo!=null)foreach(var pen in halo)dc.DrawGeometry(null,pen,shape);
        dc.DrawGeometry(null,outline,shape);
        if(held){
            Point end=new Point(start.X<=b.Left+1?b.Right:b.Left,start.Y<=b.Top+1?b.Bottom:b.Top);
            var focus=new StreamGeometry();
            using(var c=focus.Open())Corner(c,end,end.X==b.Right?-1:1,end.Y==b.Bottom?-1:1,a,r);
            if(a>=7)dc.DrawGeometry(null,corners,focus);
            return;
        }
        if(clock.IsRunning)a*=1-Math.Pow(1-Math.Min(1,clock.Elapsed.TotalMilliseconds/122),3);
        if(a<7)return;
        r=Math.Min(a,r);
        var path=new StreamGeometry();
        using(var c=path.Open()){
            Corner(c,b.TopLeft,1,1,a,r);Corner(c,b.TopRight,-1,1,a,r);
            Corner(c,b.BottomRight,-1,-1,a,r);Corner(c,b.BottomLeft,1,-1,a,r);
        }
        dc.DrawGeometry(null,corners,path);
    }
}
