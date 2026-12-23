using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

sealed partial class Motion {
    // All positions refer to the 1120 × 630 practice photo, never to the user's screen.
    sealed class GuideMotion : FrameworkElement {
        static readonly Rect Screen=new Rect(0,0,1120,630), Peak=new Rect(61,66,456,288), Wide=new Rect(58,48,880,484);
        static readonly Point Rest=new Point(796,477);
        static readonly int[] Ends={2720,6280,3100,2650,2600,2040,6980};
        readonly BitmapSource photo;
        readonly bool effects;
        readonly EdgeLight light=new EdgeLight{Width=1120,Height=630};
        readonly Selection area=new Selection{Width=1120,Height=630};
        readonly Border shade=new Border{Width=1120,Height=630,Opacity=0,Background=Dark};
        readonly DrawingVisual drawing=new DrawingVisual();
        readonly Stopwatch watch=new Stopwatch();
        readonly ImageBrush crop,wide;
        readonly ScaleTransform progress;
        Pen blur;
        readonly Brush spectrum;
        readonly Pen glow;
        readonly Geometry[] tools=new Geometry[9];
        readonly Dictionary<string,FormattedText> captions=new Dictionary<string,FormattedText>();
        static readonly Typeface Font=new Typeface("Segoe UI Semibold");
        static readonly Brush Dark=Paint(16,24,42), Glass=Paint(21,32,55,248), Ice=Paint(145,216,255),
            Mark=Paint(58,154,255,126), Film=Paint(255,88,85), Soft=Paint(255,255,255,34);
        static readonly Pen Hair=Line(Paint(220,238,255,114),2), White=Line(Brushes.White,2.3), Ink=Line(Dark,2.3),
            Outline=Line(Dark,3.4), Highlight=Line(Ice,4), Arrow=Line(Paint(255,196,86),10);
        static readonly Geometry Pointer=Geometry.Parse("M0,0 L3,43 L14,33 L23,52 L33,47 L24,29 L39,28 Z"),
            MouseButton=Geometry.Parse("M0,0 V-22 A16,16 0 0 0 -16,-6 V0 Z"),
            Check=Geometry.Parse("M3 12 L9 18 L21 5"),
            Copy=Geometry.Parse("M8,8 H21 V21 H8 Z M3,16 V3 H16"),
            Enter=Geometry.Parse("M21 5 V14 H3 M9 8 L3 14 L9 20");
        static Brush Paint(byte r,byte g,byte b,byte a=255){
            var brush=new SolidColorBrush(Color.FromArgb(a,r,g,b));brush.Freeze();return brush;
        }
        static Pen Line(Brush brush,double width){
            var stroke=new Pen(brush,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
            stroke.Freeze();return stroke;
        }

        internal GuideMotion(Canvas canvas,ImageSource image,bool effects,Motion app,ScaleTransform progress){
            this.progress=progress;
            this.effects=effects;
            photo=(BitmapSource)image;
            crop=new ImageBrush(photo){Viewbox=new Rect(Peak.X/1120,Peak.Y/630,Peak.Width/1120,Peak.Height/630)};
            crop.Freeze();
            wide=new ImageBrush(photo){Viewbox=new Rect(Wide.X/1120,Wide.Y/630,Wide.Width/1120,Wide.Height/630)};
            wide.Freeze();
            spectrum=((Brush)app.host.FindResource("Spectrum")).CloneCurrentValue();
            spectrum.Freeze();glow=Line(spectrum,4);
            string[] ids={"frame","video","lens","whole","type","translate","loupe","settings","exit"};
            for(int i=0;i<ids.Length;i++){
                if(i==6){tools[i]=app.Get<System.Windows.Shapes.Path>("loupe").Data;continue;}
                var icon=(Viewbox)(i==1 && app.cameraIcon!=null?app.cameraIcon:app.Btn(ids[i]).Content);
                tools[i]=((System.Windows.Shapes.Path)((Canvas)icon.Child).Children[0]).Data;
            }
            Width=1120;Height=630;IsHitTestVisible=false;
            AddVisualChild(drawing);
            canvas.Children.Add(shade);canvas.Children.Add(area);canvas.Children.Add(this);canvas.Children.Add(light);
            canvas.Unloaded+=delegate{Stop();};
            canvas.IsVisibleChanged+=delegate{
                if(!canvas.IsVisible && watch.IsRunning){Finish();Frame(Ends[scene]);}
            };
        }
        protected override int VisualChildrenCount{get{return 1;}}
        protected override Visual GetVisualChild(int index){return drawing;}

        int scene;
        bool released;
        internal void Play(int index){
            Stop();
            scene=index;
            Visibility=Visibility.Visible;
            if(!effects || !SystemParameters.ClientAreaAnimation){Frame(Ends[scene]);return;}
            watch.Restart();light.Play(1);
            CompositionTarget.Rendering+=Tick;
            Frame(0);
        }
        void Finish(){
            if(watch.IsRunning)CompositionTarget.Rendering-=Tick;
            watch.Reset();light.Stop();area.Clear();released=false;
        }
        internal void Stop(){
            Finish();progress.ScaleX=0;area.Opacity=1;shade.Opacity=0;
            Visibility=Visibility.Hidden;
        }
        void Tick(object sender,EventArgs args){
            double t=watch.Elapsed.TotalMilliseconds;
            if(t>=Ends[scene] || !SystemParameters.ClientAreaAnimation){Finish();t=Ends[scene];}
            Frame(t);
        }

        static double Mix(double a,double b,double u){return a+(b-a)*u;}
        static Point Travel(Point a,Point b,double u,double arc){
            return new Point(Mix(a.X,b.X,u),Mix(a.Y,b.Y,u)-4*u*(1-u)*arc);
        }
        static Rect Move(Rect a,Rect b,double u,double arc){
            return new Rect(Travel(a.TopLeft,b.TopLeft,u,arc),new Size(Mix(a.Width,b.Width,u),Mix(a.Height,b.Height,u)));
        }
        void Label(DrawingContext dc,string value,double x,double y,int size=28){
            if(value.Length==0)return;
            FormattedText text;
            if(!captions.TryGetValue(value,out text)){
                text=new FormattedText(value,CultureInfo.CurrentUICulture,System.Windows.FlowDirection.LeftToRight,Font,size,Brushes.White,1);
                captions.Add(value,text);
            }
            dc.DrawText(text,new Point(x-text.Width*.5,y-text.Height*.5));
        }
        static void Panel(DrawingContext dc,Rect r,double radius){
            dc.DrawRoundedRectangle(Glass,Hair,r,radius,radius);
        }
        static void Symbol(DrawingContext dc,Geometry icon,double x,double y,double scale=1.5,Pen pen=null){
            dc.PushTransform(new MatrixTransform(scale,0,0,scale,x-12*scale,y-12*scale));
            dc.DrawGeometry(null,pen??White,icon);dc.Pop();
        }
        void CursorAt(DrawingContext dc,Point at,double press,double ripple,bool right=false,bool shift=false){
            double size=1-.12*press;
            dc.PushTransform(new MatrixTransform(size,0,0,size,at.X,at.Y));
            if(ripple>0 && ripple<1){
                dc.PushOpacity(1-ripple);
                dc.DrawEllipse(Mark,Highlight,new Point(),12+55*ripple,12+55*ripple);dc.Pop();
            }
            dc.DrawGeometry(Brushes.White,Outline,Pointer);
            if(press>0){
                dc.PushOpacity(press);
                dc.PushTransform(new TranslateTransform(0,-136*Blend(at.Y,430,525)));
                Panel(dc,new Rect(41,37,48,70),23);
                dc.PushTransform(new MatrixTransform(right?-1:1,0,0,1,65,66));
                dc.DrawGeometry(Ice,null,MouseButton);
                dc.DrawLine(Hair,new Point(0,-23),new Point());
                dc.DrawLine(Hair,new Point(-17,0),new Point(17,0));dc.Pop();
                if(shift){Panel(dc,new Rect(97,45,107,54),14);Label(dc,"Shift",150,70);}
                dc.Pop();dc.Pop();
            }
            dc.Pop();
        }

        static readonly string[] Typing={"","ф","фь","фьо","фьор","фьорд","фьорды"};
        void Toolbar(DrawingContext dc,double t){
            bool search=scene==4,translate=scene==5;
            double show=Blend(t,0,320),hide=search?Blend(t,1770,2090):translate?0:Blend(t,760,1100);
            if(hide>=1)return;
            double ext=search?Blend(t,505,830)*52:0;
            double width=Mix(218,786,show)+ext-(search?660:92)*hide;
            var bar=new Rect(560-width*.5,21-13*(1-show)+(search?92:-12)*hide,width,78);
            dc.PushOpacity(Blend(t,0,180)*(1-hide));
            Panel(dc,bar,39);
            dc.PushClip(new RectangleGeometry(bar,39,39));
            int active=scene==6?1:translate && t>=880?5:0;
            for(int i=0;i<tools.Length;i++){
                double u=Blend(t,110+20*i,305+20*i);
                double x=(i<6?211+68*i:i==6?632:i==7?840:908)+(i>6?ext*.5:-ext*.5);
                double y=60+10*(1-u)+(search?92:-12)*hide;
                dc.PushOpacity(u);
                if(i==active)dc.DrawEllipse(Brushes.White,null,new Point(x,y),30,30);
                Symbol(dc,tools[i],x,y,1.43,i==active?Ink:White);
                dc.Pop();
            }
            dc.PushOpacity(Blend(t,220,400));
            int n=search?Math.Min(6,(int)(Math.Max(0,t-480)/108)):0;
            Label(dc,n>0?Typing[n]:"Найти…",730,bar.Y+38);
            dc.Pop();dc.Pop();dc.Pop();
        }

        void Frame(double t){
            progress.ScaleX=Math.Min(1,t/Ends[scene]);
            shade.Opacity=Blend(t,0,270)*.27;
            using(var dc=drawing.RenderOpen()){
                Toolbar(dc,t);
                if(scene==2)Words(dc,t);
                else if(scene==4)Search(dc,t);
                else if(scene==5)Translate(dc,t);
                else Region(dc,t);
            }
        }
        void Region(DrawingContext dc,double t){
            bool lens=scene==3,editor=scene==1;
            var target=editor?Wide:Peak;
            Point a=target.TopLeft,b=target.BottomRight;
            double p=Blend(t,1000,1930);
            Point cursor=t<1000?Travel(Rest,a,Blend(t,180,875),95):Travel(a,b,p,19);
            if(p>0 && !released){
                area.Show(photo,Screen,new Rect(a,cursor),lens,lens?spectrum:null,lens&&p==1&&watch.IsRunning,p<1,a);
                released=p==1;
            }
            if(t>1990){
                double slide=Blend(t,1990,2650);
                cursor=Travel(b,new Point(lens?557:616,440),slide,-13);
                if(lens)Lens(dc,slide);
                else if(scene==6){
                    Record(dc,t,slide);
                    cursor=Travel(b,new Point(778,408),slide,-50);
                    if(t>=5570){
                        cursor=Travel(cursor,new Point(637,442),Blend(t,5570,6130),34);
                        cursor=Travel(cursor,new Point(764,480),Blend(t,6380,6980),-24);
                        CursorAt(dc,cursor,Blend(t,6130,6230)*(1-Blend(t,6330,6440)),Blend(t,6230,6650));
                        return;
                    }
                }
                else{
                    area.Opacity=0;
                    shade.Opacity=editor?Mix(.27,.67,slide):.27*(1-slide);
                    if(editor){
                        Edit(dc,t,slide);
                        return;
                    }else Thumbnail(dc,slide);
                }
            }else area.Opacity=1;
            CursorAt(dc,cursor,Blend(t,860,1000)*(1-Blend(t,1920,2060)),Blend(t,920,1380),lens,editor);
        }
        void Thumbnail(DrawingContext dc,double u){
            var r=Move(Peak,new Rect(791,361,286,181),u,102);
            double panel=Blend(u,.34,1);
            Panel(dc,new Rect(r.X-13*panel,r.Y-13*panel,r.Width+26*panel,r.Height+76*panel),28*panel);
            dc.DrawRoundedRectangle(crop,White,r,17*u,17*u);
            dc.PushOpacity(panel);
            Label(dc,"PNG",r.Left+54,r.Bottom+31);
            Symbol(dc,Copy,r.Right-109,r.Bottom+32);
            Symbol(dc,tools[8],r.Right-31,r.Bottom+32,1.75);
            dc.Pop();
        }
        void Edit(DrawingContext dc,double t,double u){
            var r=Move(Wide,new Rect(120,30,880,484),u,24);
            dc.DrawRoundedRectangle(wide,Hair,r,18*u,18*u);
            double select=Blend(t,2600,2770),swap=Blend(t,4260,4470);
            dc.PushOpacity(u);
            dc.PushTransform(new TranslateTransform(0,18*(1-u)));
            Panel(dc,new Rect(382,530,356,76),36);
            dc.DrawEllipse(Arrow.Brush,null,new Point(429,568),16,16);
            dc.PushOpacity(select);
            dc.DrawEllipse(Mark,null,new Point(504+78*swap,568),29,29);
            dc.Pop();
            dc.DrawLine(White,new Point(491,581),new Point(517,555));
            dc.DrawLine(White,new Point(517,555),new Point(498,555));
            dc.DrawLine(White,new Point(517,555),new Point(517,574));
            for(int y=-2;y<=2;y++)for(int x=-2;x<=2;x++){
                int d=x*x+y*y;
                if(d<=5)dc.DrawEllipse(Brushes.White,null,new Point(582+7*x,568+7*y),3-d*.3,3-d*.3);
            }
            Symbol(dc,Check,680,568);
            dc.Pop();dc.Pop();

            var start=new Point(599,233);
            var tip=Travel(start,new Point(344,103),Blend(t,3200,3820),0);
            var arrow=Editor.Arrow(start,tip,10,Arrow.Brush);
            if(arrow!=null)dc.DrawDrawing(arrow);
            var pen=new Point(504,568);
            var dots=new Point(582,568);
            Point cursor=Travel(Wide.BottomRight,pen,Blend(t,1990,2600),-30);
            cursor=Travel(cursor,start,Blend(t,2750,3130),-30);
            if(t>=3200)cursor=Travel(tip,dots,Blend(t,3850,4270),-12);
            var first=new Point(210,451);
            cursor=Travel(cursor,first,Blend(t,4460,4930),-22);
            double stroke=Blend(t,5010,5840);
            if(stroke>0){
                if(blur==null)blur=Line(new Editor.Frame(Screen).Blur(photo,15),64);
                var end=Travel(first,new Point(493,451),stroke,0);
                var offset=new Vector(62,-18);
                dc.PushTransform(new TranslateTransform(offset.X,offset.Y));
                dc.DrawLine(blur,first-offset,end-offset);
                dc.Pop();
                cursor=Travel(end,new Point(731,414),Blend(t,5870,6280),-17);
                dc.PushOpacity(1-Blend(t,5820,6030));
                dc.DrawEllipse(null,White,end,32,32);
                dc.Pop();
            }
            double click=Blend(t,2560,2640)*(1-Blend(t,2670,2770))+Blend(t,4240,4310)*(1-Blend(t,4370,4470));
            CursorAt(dc,cursor,click,t<4000?Blend(t,2630,3000):Blend(t,4300,4670));
        }
        void Lens(DrawingContext dc,double u){
            dc.PushOpacity(u);
            dc.PushTransform(new TranslateTransform(312*(1-u),24*(1-u)));
            Panel(dc,new Rect(626,61,460,503),36);
            Symbol(dc,tools[2],674,110,1.6);
            Label(dc,"Google Объектив",841,107,31);
            dc.DrawRoundedRectangle(crop,glow,new Rect(650,163,412,260),21,21);
            dc.PushOpacity(Blend(u,.56,1));
            Label(dc,"Горная вершина",856,488,36);
            dc.Pop();dc.Pop();dc.Pop();
        }
        void Record(DrawingContext dc,double t,double u){
            shade.Opacity=.27*(1-u);
            dc.PushOpacity(u);
            Panel(dc,new Rect(406,400,286,90),45);
            double saved=Blend(t,6330,6800);
            area.Opacity=1-saved;
            dc.PushOpacity(1-saved);
            if(t<4990){
                Label(dc,t<2990?"Через 3":t<3990?"Через 2":"Через 1",518,443,34);
                Symbol(dc,tools[8],638,445,1.8);
            }else{
                dc.DrawEllipse(Film,null,new Point(447,445),10,10);
                Label(dc,t<5990?"00:00":"00:01",534,445,34);
                dc.DrawRoundedRectangle(Film,null,new Rect(619,426,38,38),7,7);
            }
            dc.Pop();
            if(saved>0){
                dc.PushOpacity(saved);
                Symbol(dc,tools[1],453,445,1.6);
                Label(dc,"Готово · MP4",577,443,30);
                dc.Pop();
            }
            dc.Pop();
        }

        void Words(DrawingContext dc,double t){
            Point a=new Point(140,472),b=new Point(439,472);
            double drag=Blend(t,960,1840),show=Blend(t,1840,2170),done=Blend(t,2690,3010);
            Point cursor=t<960?Travel(Rest,a,Blend(t,220,830),99):Travel(a,b,drag,0);
            if(drag>0){
                double x=129+316*drag;
                dc.DrawRoundedRectangle(Mark,null,new Rect(129,445,x-129,54),4,4);
                dc.DrawLine(Highlight,new Point(x,445),new Point(x,499));
            }
            if(show>0){
                cursor=Travel(b,new Point(158,390),Blend(t,1930,2540),36);
                dc.PushOpacity(show);
                dc.PushTransform(new TranslateTransform(0,14*(1-show)));
                Panel(dc,new Rect(45,346,Mix(544,286,done),75),37);
                if(done<1){
                    dc.PushOpacity(1-done);
                    if(t>=2470)dc.DrawRoundedRectangle(Soft,null,new Rect(56,355,189,57),28,28);
                    Label(dc,"Копировать",150,382);
                    Label(dc,"Найти",317,382);
                    Label(dc,"Перевести",491,382);
                    dc.Pop();
                }
                if(done>0){
                    dc.PushOpacity(done);
                    Symbol(dc,Check,86,384);
                    Label(dc,"Скопировано",213,382);
                    dc.Pop();
                    cursor=Travel(cursor,new Point(500,411),done,-22);
                }
                dc.Pop();dc.Pop();
            }
            if(t<2100)CursorAt(dc,cursor,Blend(t,840,960)*(1-Blend(t,1840,1970)),Blend(t,865,1320),true);
            else CursorAt(dc,cursor,Blend(t,2500,2620)*(1-Blend(t,2660,2770)),Blend(t,2560,2990));
        }
        void Search(DrawingContext dc,double t){
            double open=Blend(t,1850,2550),enter=Blend(t,1210,1460)*(1-Blend(t,1710,1910));
            if(enter>0){
                dc.PushOpacity(enter);
                Panel(dc,new Rect(473,156,174,75),22);
                Label(dc,"Enter",543,191,30);
                Symbol(dc,Enter,605,194);
                dc.Pop();
            }
            if(open==0)return;
            var r=Move(new Rect(513,121,94,76),new Rect(296,29,528,572),open,0);
            dc.PushOpacity(Blend(t,1850,2030));
            dc.PushClip(new RectangleGeometry(r,39,39));
            dc.DrawRoundedRectangle(Glass,glow,r,39,39);
            Point icon=Travel(new Point(560,159),new Point(347,82),open,0);
            Symbol(dc,tools[6],icon.X,icon.Y);
            dc.PushOpacity(Blend(t,2170,2600));
            Label(dc,"фьорды",455,81);
            Symbol(dc,tools[8],769,82);
            dc.DrawRoundedRectangle(crop,null,new Rect(318,128,484,306),21,21);
            Label(dc,"Фьорд",560,476,36);
            Label(dc,"Узкий залив с крутыми берегами",560,535,26);
            dc.Pop();dc.Pop();dc.Pop();
        }
        void Translate(DrawingContext dc,double t){
            var button=new Point(551,61);
            Point cursor=Travel(Rest,button,Blend(t,245,790),-36);
            double done=Blend(t,1310,1990);
            if(done>0){
                dc.PushClip(new RectangleGeometry(new Rect(99,417,506*done,100)));
                dc.DrawRoundedRectangle(Dark,null,new Rect(119,442,425,62),13,13);
                Label(dc,"Северное сияние",331,469,42);
                dc.Pop();
            }
            if(t>1080)cursor=Travel(button,new Point(629,420),Blend(t,1080,2040),-40);
            CursorAt(dc,cursor,Blend(t,785,895)*(1-Blend(t,966,1100)),Blend(t,850,1250));
        }
    }
}
