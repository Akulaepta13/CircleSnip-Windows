using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
sealed partial class Motion {
    async void ClearPage(int id) {
        await Task.Delay(ReturnMs+70);
        if(id==serial && !closed && !showing && !pending && web!=null && web.CoreWebView2!=null)
            web.CoreWebView2.Navigate("about:blank");
    }
    void ResetMotion(){
        dock.Clip=null;
        field.Width=target;
        sheet.Clip=null;
        captionOffset.BeginAnimation(TranslateTransform.XProperty,null);
        Btn("expand").BeginAnimation(UIElement.OpacityProperty,null);
        Btn("dismiss").BeginAnimation(UIElement.OpacityProperty,null);
        page.BeginAnimation(UIElement.OpacityProperty,null);page.Opacity=1;
        Get<FrameworkElement>("loupe").Opacity=1;
        token.Visibility=surface.Visibility=Visibility.Hidden;
        mainShape=null;
        surface.BeginAnimation(UIElement.OpacityProperty,null);
        if(symbol!=null)symbol.Opacity=1;
    }
    const int ReturnMs=244;
    // An HWND ignores WPF transforms and opacity. Keep only the visible viewport for the exit.
    bool HoldPage(){
        if(web==null || !web.IsVisible || !revealed || exposure<1 || web.ActualWidth<60 || web.ActualHeight<60)return false;
        var hwnd=new System.Windows.Interop.WindowInteropHelper(host).Handle;
        if(GetForegroundWindow()!=hwnd)return false;
        try{
            var a=web.PointToScreen(new Point());
            var b=web.PointToScreen(new Point(web.ActualWidth,web.ActualHeight));
            var box=System.Drawing.Rectangle.FromLTRB((int)Math.Round(a.X),(int)Math.Round(a.Y),(int)Math.Round(b.X),(int)Math.Round(b.Y));
            if(!System.Windows.Forms.Screen.FromHandle(hwnd).Bounds.Contains(box))return false;
            for(int i=0;i<3;i++)for(int j=0;j<3;j++){
                var p=new System.Drawing.Point(box.X+box.Width*(1+i*4)/10,box.Y+box.Height*(1+j*4)/10);
                if(RootOf(SurfaceAt(p),2)!=hwnd)return false;
            }
            Get<Image>("departing").Source=Grab(box);
            return true;
        }catch(InvalidOperationException){return false;}
    }
    async void RetreatPage(bool edge,int id){
        // Let WPF present the viewport behind the child window before hiding that window.
        await Task.Delay(42);
        if(closed || id!=serial || showing || !host.IsVisible)return;
        if(web!=null)web.Visibility=Visibility.Hidden;
        Retract(edge);
    }
    void Retract(bool edge){
        var shift=new TranslateTransform();
        var zoom=new ScaleTransform();
        sheet.RenderTransformOrigin=new Point(edge?(searchLeft?0:1):.5,edge?.5:0);
        sheet.RenderTransform=new TransformGroup{Children={zoom,shift}};
        var size=Ease(1,edge?.942:.89,ReturnMs);
        zoom.BeginAnimation(ScaleTransform.ScaleXProperty,size);
        zoom.BeginAnimation(ScaleTransform.ScaleYProperty,size);
        if(edge)shift.BeginAnimation(TranslateTransform.XProperty,Ease(0,searchLeft?-72:72,ReturnMs));
        else shift.BeginAnimation(TranslateTransform.YProperty,Ease(0,-18,ReturnMs));
        var fade=Ease(sheet.Opacity,0,ReturnMs-12);
        var image=Get<Image>("departing");
        fade.Completed+=delegate{image.Source=null;};
        sheet.BeginAnimation(UIElement.OpacityProperty,fade);
    }
    static DoubleAnimation Ease(double a,double b,int ms,int delay=0) {
        return new DoubleAnimation(a,b,TimeSpan.FromMilliseconds(ms)){
            BeginTime=TimeSpan.FromMilliseconds(delay),
            EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}
        };
    }
    static double Blend(double time,double start,double finish) {
        double t=Math.Max(0,Math.Min(1,(time-start)/(finish-start)));
        return t*t*(3-2*t);
    }
    bool revealed,checkingPaint;
    async void PreviewContent(int id,ulong navigation){
        if(checkingPaint || revealed || !showing || closed)return;
        checkingPaint=true;
        var view=web;
        // Ignore a paint of the prefetched home page while a search is committing.
        string condition=expected==Home?"true":"location.href!=='https://www.google.com/' && location.protocol==='https:'";
        string script="("+condition+") && performance.getEntriesByName('first-contentful-paint').length>0";
        for(int i=0;i<10;i++){
            // A hidden document cannot be revealed during the initial pinch.
            await Task.Delay(i==0?Math.Max(32,(int)(earliestPaint-openTime.ElapsedMilliseconds)):i<4?46:94);
            if(id!=serial || closed || navigation!=nav || web!=view || revealed)return;
            string ready;
            try {ready=await view.CoreWebView2.ExecuteScriptAsync(script);}
            catch(Exception){break;}
            if(id!=serial || closed || navigation!=nav || web!=view || revealed)return;
            if(ready=="true"){RevealWeb(id);return;}
        }
        if(id==serial && !closed && navigation==nav && web==view){
            checkingPaint=false;
            if(loaded)RevealWeb(id);
        }
    }
    void RevealWeb(int id){
        if(closed || serial!=id || revealed || web==null)return;
        revealed=true;
#if RECORD && !STEP
        paintDetected=timeline.ElapsedMilliseconds;
#endif
#if LOAD
        layerAt=At;
#endif
        var layer=Get<Grid>("browserLayer");
        layer.IsHitTestVisible=true;
        layer.Opacity=1;
        var loadHint=Get<StackPanel>("loadHint");
        Fade(loadHint,loadHint.Opacity,0,85);
        ((TranslateTransform)Get<Border>("shine").RenderTransform).BeginAnimation(TranslateTransform.XProperty,null);
        ShowWeb();
    }
    sealed class Contour:FrameworkElement {
        internal readonly RectangleGeometry Shape=new RectangleGeometry{RadiusX=31,RadiusY=31};
        internal bool Colorful=true;
        internal Brush glass;
        readonly Pen[] pens=new Pen[7];
        internal readonly TranslateTransform drift=new TranslateTransform();
        internal Contour(Brush background,LinearGradientBrush spectrum){
            glass=background;
            IsHitTestVisible=false;
            Visibility=Visibility.Hidden;
            int[] widths={50,36,25,16,9,5,2};
            double[] intensity={.026,.046,.074,.104,.163,.23,.96};
            for(int i=0;i<widths.Length;i++){
                var c=spectrum.Clone();c.Opacity=intensity[i];c.RelativeTransform=drift;
                pens[i]=new Pen(c,widths[i]);
            }
        }
        protected override void OnRender(DrawingContext dc){
            if(!Colorful){dc.DrawGeometry(glass,null,Shape);return;}
            for(int i=0;i<pens.Length;i++)dc.DrawGeometry(i==pens.Length-1?glass:null,pens[i],Shape);
        }
    }
    readonly EdgeLight edges=new EdgeLight();
    void Edges(double peak){
        if(animate.IsChecked!=true || !color || peak<=0)edges.Stop();
        else if(peak<.5)edges.FadeOut();
        else edges.Play(peak*intensity);
    }
    static void Fade(UIElement element,double from,double to,int ms,int delay=0){
        element.BeginAnimation(UIElement.OpacityProperty,null);
        element.Opacity=from;
        element.BeginAnimation(UIElement.OpacityProperty,Ease(from,to,ms,delay));
    }
    Rect origin,destination;
    const int Duration=400;
    Point source,targetIcon;
    readonly TranslateTransform captionOffset=new TranslateTransform();
    readonly RectangleGeometry dockCut=new RectangleGeometry{RadiusX=31,RadiusY=31};
    readonly RectangleGeometry revealCut=new RectangleGeometry{RadiusX=31,RadiusY=31};
    StackPanel actions;
    DockPanel pageHeader;
    FrameworkElement symbol;
    int transition,earliestPaint;
    readonly System.Diagnostics.Stopwatch openTime=new System.Diagnostics.Stopwatch();
    AnimationClock mainShape;
    void StopFlow(){
        Get<Image>("departing").Source=null;
        if(!closed && web!=null)web.Visibility=Visibility.Hidden;
        mainShape=null;
        StopCurtain();
    }
#if STEP
    readonly System.Collections.Generic.List<ClockController> manual=new System.Collections.Generic.List<ClockController>();
    void Position(double ms){
        foreach(var control in manual)control.SeekAlignedToLastTick(TimeSpan.FromMilliseconds(ms),TimeSeekOrigin.BeginTime);
    }
#endif
    AnimationClock Drive(IAnimatable element,DependencyProperty prop,AnimationTimeline track){
        var clock=track.CreateClock();
#if STEP
        clock.Controller.Pause();
        manual.Add(clock.Controller);
#endif
        element.ApplyAnimationClock(prop,clock);
        return clock;
    }
    void Sweep(IAnimatable element,DependencyProperty prop,double start,double end,int begin,int finish){
        var track=new DoubleAnimationUsingKeyFrames();
        track.KeyFrames.Add(new DiscreteDoubleKeyFrame(start,TimeSpan.Zero));
        if(begin>0)track.KeyFrames.Add(new DiscreteDoubleKeyFrame(start,TimeSpan.FromMilliseconds(begin)));
        track.KeyFrames.Add(new SplineDoubleKeyFrame(end,TimeSpan.FromMilliseconds(finish),new KeySpline(1d/3,0,2d/3,1)));
        Drive(element,prop,track);
    }
    Rect BoundsAt(double t){
        double pull=Blend(t,0,152),grow=Blend(t,110,350),unfold=Blend(t,132,Duration);
        Point icon=source+(targetIcon-source)*Blend(t,0,334);
        double w=origin.Width*(1-pull)+64*(pull-grow)+destination.Width*grow;
        double h=origin.Height*(1-pull)+54*(pull-unfold)+destination.Height*unfold;
        double left=icon.X-((source.X-origin.Left)*(1-pull)+32*(pull-grow)+(targetIcon.X-destination.Left)*grow);
        double top=icon.Y-((source.Y-origin.Top)*(1-pull)+27*(pull-grow)+(targetIcon.Y-destination.Top)*grow);
        return new Rect(left,top,w,h);
    }
    void StartFlow(int id){
        // One clock moves the contour and both clips, even while WebView occupies the UI thread.
        var shape=new RectAnimationUsingKeyFrames();
        for(int t=0;t<=Duration;t+=8)
            shape.KeyFrames.Add(new LinearRectKeyFrame(BoundsAt(t),TimeSpan.FromMilliseconds(t)));
        dockCut.Transform=new TranslateTransform(-origin.X,-origin.Y);
        revealCut.Transform=new TranslateTransform(-destination.X,-destination.Y);
        mainShape=Drive(surface.Shape,RectangleGeometry.RectProperty,shape);
        dockCut.ApplyAnimationClock(RectangleGeometry.RectProperty,mainShape);
        revealCut.ApplyAnimationClock(RectangleGeometry.RectProperty,mainShape);
#if !STEP
        mainShape.Completed+=delegate{FinishOpen(id);};
#endif
        Sweep(surface.drift,TranslateTransform.XProperty,.19,-.17,15,Duration);
        if(color)Sweep(surface,UIElement.OpacityProperty,0,1,0,52);
        else {
            var opacity=new DoubleAnimationUsingKeyFrames();
            foreach(int ms in new[]{0,52,300,Duration})
                opacity.KeyFrames.Add(new LinearDoubleKeyFrame(ms==0 || ms==Duration?0:1,TimeSpan.FromMilliseconds(ms)));
            Drive(surface,UIElement.OpacityProperty,opacity);
        }
        Sweep(actions,UIElement.OpacityProperty,actions.Opacity,0,0,82);
        Sweep(dock,UIElement.OpacityProperty,dock.Opacity,0,10,100);
        Sweep(sheet,UIElement.OpacityProperty,0,1,193,278);
        var pos=(TranslateTransform)token.RenderTransform;
        Sweep(pos,TranslateTransform.XProperty,source.X-23,targetIcon.X-23,0,334);
        Sweep(pos,TranslateTransform.YProperty,source.Y-23,targetIcon.Y-23,0,334);
        Sweep(pageHeader,UIElement.OpacityProperty,0,1,226,306);
        Sweep(captionOffset,TranslateTransform.XProperty,source.X-targetIcon.X,0,0,334);
        Sweep(Btn("expand"),UIElement.OpacityProperty,0,1,320,386);
        Sweep(Btn("dismiss"),UIElement.OpacityProperty,0,1,320,386);
        Sweep(page,UIElement.OpacityProperty,0,1,282,395);
        Sweep(veil,UIElement.OpacityProperty,veil.Opacity,.38,0,286);
    }
    static Point Center(FrameworkElement item,FrameworkElement root){
        return item.TranslatePoint(new Point(item.ActualWidth*.5,item.ActualHeight*.5),root);
    }
    void OpenSide(int id){
        var slide=new TranslateTransform();
        sheet.RenderTransform=slide;
        var cut=new RectangleGeometry{RadiusX=31,RadiusY=31};
        sheet.Clip=cut;
        double y=!region.IsEmpty?View(region).Top+View(region).Height*.5:host.Height*.5;
        y=Clamp(y-(host.Height-sheet.Height)*.5-38,Math.Max(0,sheet.Height-76));
        var expand=new RectAnimationUsingKeyFrames();
        expand.KeyFrames.Add(new DiscreteRectKeyFrame(new Rect(searchLeft?0:sheet.Width*.74,y,sheet.Width*.26,76),TimeSpan.Zero));
        expand.KeyFrames.Add(new SplineRectKeyFrame(new Rect(0,0,sheet.Width,sheet.Height),TimeSpan.FromMilliseconds(390),new KeySpline(.26,.035,.20,1)));
        expand.Completed+=delegate{FinishOpen(id);};
        cut.BeginAnimation(RectangleGeometry.RectProperty,expand);
        slide.BeginAnimation(TranslateTransform.XProperty,Ease(searchLeft?-42:42,0,302));
        Fade(veil,veil.Opacity,.41,190);
        Fade(sheet,0,1,206);Fade(dock,dock.Opacity,0,110);
        Fade(page,0,1,204,118);
        Fade(Get<DockPanel>("header"),0,1,162,130);
    }
    void Gather(int id){
        Get<Image>("departing").Source=null;
        StopCurtain();
        openTime.Restart();
        earliestPaint=animate.IsChecked==true?(side?185:225):0;
        loaded=revealed=checkingPaint=false;
        showing=true;
        var layer=Get<Grid>("browserLayer");
        layer.BeginAnimation(UIElement.OpacityProperty,null);
        layer.Opacity=0;
        layer.IsHitTestVisible=false;
        Get<TextBlock>("requestText").Text=input.Text.Trim().Length>0?input.Text.Trim():"Google";
        var loadHint=Get<StackPanel>("loadHint");
        Fade(loadHint,0,1,120,animate.IsChecked==true?235:0);
        var sweep=Ease(-54,145,925);
        sweep.RepeatBehavior=RepeatBehavior.Forever;
        ((TranslateTransform)Get<Border>("shine").RenderTransform).BeginAnimation(TranslateTransform.XProperty,animate.IsChecked==true?sweep:null);
        input.IsReadOnly=true;
        dock.IsHitTestVisible=false;
        sheet.IsHitTestVisible=false;
        sheet.BeginAnimation(UIElement.OpacityProperty,null);
        sheet.Opacity=0;
        var header=Get<DockPanel>("header");
        header.BeginAnimation(UIElement.OpacityProperty,null);header.Opacity=1;
        sheet.Clip=null;sheet.RenderTransform=Transform.Identity;sheet.RenderTransformOrigin=new Point();
        page.BeginAnimation(UIElement.OpacityProperty,null);page.Opacity=1;
        if(side && animate.IsChecked==true){OpenSide(id);return;}
        if(animate.IsChecked!=true){
            veil.BeginAnimation(UIElement.OpacityProperty,null);
            veil.Opacity=.38;
            dock.BeginAnimation(UIElement.OpacityProperty,null);
            dock.Opacity=0;sheet.Opacity=1;
            FinishOpen(id);return;
        }
        var root=Get<Grid>("root");
        actions=Get<StackPanel>("tools");
        symbol=Get<FrameworkElement>("symbol");
        pageHeader=header;title.RenderTransform=captionOffset;
        transition=id;
        var move=(TranslateTransform)dock.RenderTransform;
        double y=move.Y;move.BeginAnimation(TranslateTransform.YProperty,null);move.Y=y;
        foreach(var element in new UIElement[]{dock,actions,veil,surface}){
            var a=element.Opacity;
            element.BeginAnimation(UIElement.OpacityProperty,null);element.Opacity=a;
        }
        double width=field.ActualWidth;
        field.BeginAnimation(FrameworkElement.WidthProperty,null);
        field.Width=width;
        origin=new Rect(dock.TranslatePoint(new Point(),root),dock.RenderSize);
        source=Center(Get<FrameworkElement>("loupe"),root);
        targetIcon=Center(symbol,root);
        destination=new Rect(sheet.TranslatePoint(new Point(),root),sheet.RenderSize);
        symbol.Opacity=Get<FrameworkElement>("loupe").Opacity=0;
        dock.Clip=dockCut;sheet.Clip=revealCut;
        surface.Colorful=color;
        surface.InvalidateVisual();
        surface.Visibility=token.Visibility=Visibility.Visible;
        StartFlow(id);
    }
    void FinishOpen(int id) {
        if(closed || serial!=id || !showing)return;
        mainShape=null;
        if(symbol!=null)symbol.Opacity=1;
        token.Visibility=Visibility.Hidden;
        dock.Clip=null;
        Get<FrameworkElement>("loupe").Opacity=1;
        if(surface.Visibility==Visibility.Visible)Fade(surface,surface.Opacity,0,205);
        sheet.Clip=null;
        field.Width=target;
        sheet.IsHitTestVisible=true;
        ShowWeb();
#if LOAD
        openedAt=At;
#endif
    }
}
