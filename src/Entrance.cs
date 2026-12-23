using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

sealed partial class Motion {
    sealed partial class Immediate {
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("gdi32.dll")] static extern int SaveDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool RestoreDC(IntPtr dc,int state);
        [DllImport("gdi32.dll")] static extern int ExtSelectClipRgn(IntPtr dc,IntPtr clip,int mode);
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int action,int param,out int value,int update);
        internal static double Now {get{return Stopwatch.GetTimestamp()*1000.0/Stopwatch.Frequency;}}
        internal static readonly string[] Buttons={"frame","video","lens","whole","type","translate","query","settings","exit"};
        sealed class Sprite : IDisposable {
            internal readonly int w,h;
            internal readonly Dib dib;
            internal Sprite(BinaryReader reader){
                w=reader.ReadInt32();h=reader.ReadInt32();
                dib=new Dib(w,h);
                int stride=w*4;
                var row=new byte[stride];
                for(int y=0;y<h;y++){
                    for(int p=0;p<stride;){
                        int n=reader.Read(row,p,stride-p);
                        if(n<=0)throw new EndOfStreamException();
                        p+=n;
                    }
                    Marshal.Copy(row,0,IntPtr.Add(dib.Data,y*stride),stride);
                }
            }
            public void Dispose(){dib.Dispose();}
        }
        readonly Sprite[] sprites=new Sprite[6];
        readonly byte[][] glow=new byte[6][];
        const int Width=320,Depth=62;
        readonly int[] band=new int[Width*Depth];
        Dib pixels,vertical;
        double panelTime,cancelTime;
        double started,dpi,left,top,fieldWidth,brightness=1.15;
        bool motion=true,colour=true,playing;
        int modes,pressed=-1,chosen=-1;
        double fading=-1;

        void PreparePanel(string[] settings){
            int enabled;
            motion=!SystemParametersInfo(0x1042,0,out enabled,0) || enabled!=0;
            bool light=false;
            try{light=Convert.ToInt32(Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))!=0;}
            catch(UnauthorizedAccessException){}
            foreach(var line in settings){
                if(line.StartsWith("anim="))motion=line=="anim=1";
                if(line.StartsWith("color="))colour=line=="color=1";
                if(line=="theme=light" || line=="theme=dark")light=line=="theme=light";
                int power;
                if(line.StartsWith("light=") && int.TryParse(line.Substring(6),out power))brightness=Math.Max(.15,Math.Min(1.15,power/100.0));
            }
            if(Forms.SystemInformation.HighContrast)return;
            using(var source=typeof(Immediate).Assembly.GetManifestResourceStream(light?"Light.bin":"Dark.bin")){
                if(source==null)return;
                using(var reader=new BinaryReader(new DeflateStream(source,CompressionMode.Decompress)))
                    for(int i=0;i<sprites.Length;i++)sprites[i]=new Sprite(reader);
            }
            if(!motion || !colour)return;
            for(int i=0;i<glow.Length;i++)glow[i]=LightProfile.Texture(LightProfile.Colors[i]);
            pixels=new Dib(Width,Depth);vertical=new Dib(Depth,Width);
        }
        void ClearPanel(){
            playing=false;
            foreach(var image in sprites)if(image!=null)image.Dispose();
            if(pixels!=null)pixels.Dispose();
            if(vertical!=null)vertical.Dispose();
        }
        void LocatePanel(string request){
            dpi=Math.Max(1,GetDpiForWindow(Handle)/96d);
            fieldWidth=Math.Min(Math.Max(85,bounds.Width/dpi-432),Math.Max(127,Math.Min(215,bounds.Width/dpi*.13)));
            left=(bounds.Width/dpi-fieldWidth-410)*.5;
            top=Math.Max(15,Math.Min(46,bounds.Height/dpi*.038));
            modes=request=="Win+Shift+T"?5:request=="Win+Shift+R"?4:3;
        }
        int Hit(int px,int py){
            if(sprites[0]==null || button!=0)return -1;
            double u=px/dpi-left,v=py/dpi-top;
            if(u<0 || u>=410+fieldWidth || v<0 || v>57)return -1;
            u-=8;
            if(v>=8 && v<=49){
                if(u>=0 && u<264)return (int)(u/44);
                if(u>=285 && u<285+fieldWidth)return 6;
                u-=306+fieldWidth;
                if(u>=0 && u<88)return 7+(int)(u/44);
            }
            return 9;
        }
        bool PanelMouse(int msg,int px,int py){
            if(msg==516 && Hit(px,py)>=0)return true;
            if(msg==513){
                pressed=Hit(px,py);
                if(pressed>=0){SetCapture(Handle);return true;}
            }
            if(pressed<0)return false;
            if(msg==514){
                int hit=Hit(px,py);
                if(pressed==hit && hit<9){
                    if(hit==8)Cancel();
                    else if(hit==6){if(px/dpi-left<328)enter=true;}
                    else chosen=hit;
                }
                pressed=-1;ReleaseCapture();
            }
            return true;
        }
        static double EaseIn(double v){
            double r=1-Math.Max(0,Math.Min(1,v));
            return 1-r*r*r*r;
        }
        int D(double x){return (int)Math.Round(dpi*x);}
        static int Blend(double strength){return (1<<24)|((int)Math.Round(255*Math.Max(0,Math.Min(1,strength)))<<16);}
        void Layer(IntPtr dc,int index,double x,double y,double w,double h,double a){
            if(a<=0)return;
            var src=sprites[index];
            AlphaBlend(dc,D(x),D(y),D(x+w)-D(x),D(y+h)-D(y),src.dib.DC,0,0,src.w,src.h,Blend(a));
        }
        void DrawPanel(IntPtr dc,double ms){
            if(sprites[0]==null)return;
            double k=motion?(cancelTime>0?cancelTime:Now)-panelTime:500;
            double closing=cancelTime>0?LightProfile.Smooth(Now-cancelTime,0,ExitMs):0;
            double quiet=fading<0?0:EaseIn((ms-fading)/132);
            double a=(.48+.52*LightProfile.Smooth(k,0,146))*(1-.68*quiet)*(1-closing);
            double y=top-14*(1-EaseIn(k/345))-6*quiet-12*closing;
            double width=410+fieldWidth;
            int saved=SaveDC(dc);
            double opening=LightProfile.Smooth(k,0,300),shadow=LightProfile.Smooth(k,300,376);
            if(shadow<1){
                double trim=width*(.35*(1-opening)+.19*closing)-32*shadow;
                int diameter=D(57+64*shadow);
                var region=CreateRoundRectRgn(D(left+trim),D(y-32*shadow),D(left+width-trim),D(y+57+32*shadow),diameter,diameter);
                if(region!=IntPtr.Zero){ExtSelectClipRgn(dc,region,1);DeleteObject(region);}
            }
            Layer(dc,0,left-32,y-32,width+64,121,a);
            double m=LightProfile.Smooth(k,60,255),o=LightProfile.Smooth(k,100,298);
            Layer(dc,modes,left+8,y+8+5*(1-m),285,41,a*m);
            var text=sprites[1];
            int tw=D(Math.Min(200,fieldWidth));
            AlphaBlend(dc,D(left+293),D(y+8+5*(1-EaseIn(k/265))),tw,D(41),text.dib.DC,0,0,
                Math.Min(text.w,(int)Math.Round(text.w*fieldWidth/200)),text.h,Blend(a*LightProfile.Smooth(k,20,183)));
            Layer(dc,2,left+293+fieldWidth,y+8+5*(1-o),109,41,a*o);
            RestoreDC(dc,saved);
        }

        // Resample the same premultiplied textures as EdgeLight, only along the narrow perimeter.
        void DrawLight(IntPtr dc,double ms){
            if(pixels==null)return;
            double t=Phase(ms);
            double distance=LightProfile.Distance((bounds.Width+bounds.Height)/dpi,t);
            double fade=fading<0?1:1-LightProfile.Smooth(ms,fading,fading+180);
            if(cancelTime>0)fade*=1-LightProfile.Smooth(Now-cancelTime,0,ExitMs);
            for(int i=0;i<6 && fade>0;i+=2){
                bool side=i==2;
                int width=side?bounds.Height:bounds.Width/2;
                double front=distance-(i==0?0:(bounds.Width*.5+(side?0:bounds.Height))/dpi);
                if(front<=-108)break;
                double shift,depth;
                double strength=LightProfile.Pulse(i,fading<0?t:Math.Min(t,fading),out shift,out depth);
                if(strength<=0)continue;
                int alpha=Blend(.86*brightness*fade*strength);
                int thickness=D(Depth*depth);
                for(int j=i;j<=i+1;j++){
                    bool flip=j==0 || j==5;
                    var source=glow[j];
                    for(int u=0;u<Width;u++){
                        double along=(u+.5)/Width;
                        double delta=along*width/dpi-front;
                        double mask=1-LightProfile.Smooth(delta,-142,108);
                        int x=Math.Max(0,Math.Min(192,(int)Math.Round(((along-shift+.16)/1.32)*192)));
                        int p=x*4;
                        int loc=side?(Width-u-1)*Depth:flip?Width-1-u:u;
                        if(i==0)loc+=(Depth-1)*Width;
                        if(j==3)loc+=Depth-1;
                        int step=side?(j==2?1:-1):i==0?-Width:Width;
                        double head=(delta+40)/190,core=(delta+19)/78;
                        double broad=head*head,fine=core*core;
                        for(int v=0;v<Depth;v++,p+=772,loc+=step){
                            double dy=v*depth;
                            double spot=broad+dy*dy/1764;
                            double tip=fine+dy*dy/100;
                            double flash=0;
                            if(spot<1){double f=1-Math.Sqrt(spot);flash=.60*f*f;}
                            if(tip<1){double f=1-Math.Sqrt(tip);flash+=.60*f*f*(1-flash);}
                            double a=(1-flash)*mask;
                            int white=(int)(255*flash*mask);
                            band[loc]=white+(int)(source[p]*a) | (white+(int)(source[p+1]*a))<<8 |
                                (white+(int)(source[p+2]*a))<<16 | (white+(int)(source[p+3]*a))<<24;
                        }
                    }
                    var bitmap=side?vertical:pixels;
                    GdiFlush();Marshal.Copy(band,0,bitmap.Data,band.Length);
                    int dx=j==1 || j==5?width:j==3?bounds.Width-thickness:0;
                    AlphaBlend(dc,dx,i==0?bounds.Height-thickness:0,side?thickness:width,side?width:thickness,
                        bitmap.DC,0,0,side?Depth:Width,side?Width:Depth,alpha);
                }
            }
        }
        // Reserve the collision for the full compositor even during a slow first launch.
        internal static double Phase(double t){return t<=440?t:440+101*(1-Math.Exp((440-t)/101));}
        void PaintEntrance(IntPtr dc){
            double ms=Now-started;
            DrawLight(dc,ms);
            DrawPanel(dc,ms);
        }
        void Redraw(int l,int t,int r,int b){
            var box=new Box{l=l,t=t,r=r,b=b};
            InvalidateRect(Handle,ref box,false);
        }
        async void AnimateEntrance(){
            if(!motion || sprites[0]==null)return;
            playing=true;
            while(playing && (cancelTime>0?Now-cancelTime<ExitMs:Now-started<1200)){
                await System.Threading.Tasks.Task.Run((Action)delegate{FlushDesktop();});
                if(!playing || Handle==IntPtr.Zero)return;
                int w=bounds.Width,h=bounds.Height,d=D(63);
                Redraw(D(left-34),0,D(left+444+fieldWidth),D(top+94));
                if(colour){
                    Redraw(0,h-d,w,h);
                    Redraw(0,0,w,d);
                    Redraw(0,d,d,h-d);
                    Redraw(w-d,d,w,h-d);
                }
                UpdateWindow(Handle);
            }
        }
    }
}
