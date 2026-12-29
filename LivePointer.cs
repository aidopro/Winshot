using SD=System.Drawing;
using System.ComponentModel;
namespace Winshot;

internal record LiveStyle(int Mode=1,int Hue=0,int Rate=30,double Zoom=1,double Hold=1.25,double Ramp=.30){
    internal static string[] Styles=>[Tr("클릭만"),Tr("강조 원 + 클릭"),Tr("잔상 + 클릭")];
    internal static string[] Colors=>[Tr("옐로"),Tr("블루"),Tr("민트"),Tr("핑크")];
    internal SD.Color Color=>SD.Color.FromArgb(Hue switch{1=>0x2687ff,2=>0x10ceab,3=>0xff507a,_=>0xffba08});
}

// A very small, premultiplied surface. The underlying window receives hit tests.
// The same DC and bitmap are reused until the presentation ends.
internal sealed class PointerLayer:Forms.NativeWindow,IDisposable {
    [StructLayout(LayoutKind.Sequential)]
    struct Info {public uint cb; public int w,h;public ushort planes,bits; public uint compression,length;public int x,y;public uint colors,important,table;}
    [StructLayout(LayoutKind.Sequential,Pack=1)]struct Blend {public byte op,flags,alpha,format;}
    [DllImport("user32.dll",SetLastError=true)]static extern bool UpdateLayeredWindow(nint hwnd,nint target,ref SD.Point at,ref SD.Size size,nint dc,ref SD.Point origin,uint key,ref Blend blend,uint flags);
    [DllImport("user32.dll")]static extern bool ShowWindow(nint hwnd,int mode);
    [DllImport("user32.dll")]static extern bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,uint flags);
    [DllImport("gdi32.dll",SetLastError=true)]static extern nint CreateCompatibleDC(nint src);
    [DllImport("gdi32.dll",SetLastError=true)]static extern nint CreateDIBSection(nint dc,ref Info info,uint use,out nint data,nint h,uint off);
    [DllImport("gdi32.dll")]static extern nint SelectObject(nint dc,nint obj);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")]static extern bool DeleteDC(nint dc);
    nint dc,dib,previous;
    SD.Bitmap? bitmap;
    SD.Graphics? graphics;
    bool shown;
    public readonly int Half;
    public int Paints{get;private set;}
    public PointerLayer(int half){
        Half=half;
        try{
            int n=2*half;
            CreateHandle(new Forms.CreateParams{Caption="Winshot Pointer",Style=unchecked((int)0x80000000),
                ExStyle=0x80000|0x20|8|0x80|0x8000000,Width=n,Height=n});
            dc=CreateCompatibleDC(0);if(dc==0)throw new Win32Exception();
            var info=new Info{cb=40,w=n,h=-n,planes=1,bits=32};
            dib=CreateDIBSection(dc,ref info,0,out var data,0,0);if(data==0||dib==0)throw new Win32Exception();
            previous=SelectObject(dc,dib);if(previous==0||previous==-1)throw new Win32Exception();
            bitmap=new SD.Bitmap(n,n,n*4,SD.Imaging.PixelFormat.Format32bppPArgb,data);
            graphics=SD.Graphics.FromImage(bitmap);
            graphics.SmoothingMode=SD.Drawing2D.SmoothingMode.AntiAlias;
            graphics.TranslateTransform(half,half);
        }catch{Dispose();throw;}
    }
    protected override void WndProc(ref Forms.Message m){
        if(m.Msg==0x84){m.Result=-1;return;}
        if(m.Msg==0x21){m.Result=3;return;}
        base.WndProc(ref m);
    }
    internal void Compose(SD.Graphics g,int x,int y){if(shown)g.DrawImageUnscaled(bitmap!,x-Half,y-Half);}
    public void Hide(){if(shown){ShowWindow(Handle,0);shown=false;}}
    public SD.Graphics Begin(){
        var g=graphics!;g.Clear(SD.Color.Transparent);return g;
    }
    public void ShowAt(int x,int y){
        graphics!.Flush();
        SD.Point at=new(x-Half,y-Half),origin=default;SD.Size size=new(Half*2,Half*2);
        Blend blend=new(){alpha=255,format=1};
        if(!UpdateLayeredWindow(Handle,0,ref at,ref size,dc,ref origin,0,ref blend,2))throw new Win32Exception();
        if(!shown){SetWindowPos(Handle,-1,0,0,0,0,1|2|16|64);shown=true;}
        Paints++;
    }
    public void Dispose(){
        graphics?.Dispose();graphics=null;bitmap?.Dispose();bitmap=null;
        if(previous!=0&&previous!=-1)SelectObject(dc,previous);previous=0;
        if(dib!=0)DeleteObject(dib);dib=0;
        if(dc!=0)DeleteDC(dc);dc=0;
        if(Handle!=0)DestroyHandle();
    }
}

internal sealed class LivePointer:IDisposable {
    [DllImport("user32.dll")]static extern bool GetCursorPos(out SD.Point point);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int button);
    static int MouseButtons()=>(GetAsyncKeyState(1)<0?1:0)|(GetAsyncKeyState(2)<0?2:0);
    sealed class Pulse:IDisposable {
        public readonly PointerLayer Layer=new(68);
        public double Start;
        public int X,Y;
        public SD.Color Color;
        public bool Active;
        public void Dispose()=>Layer.Dispose();
    }
    readonly LiveStyle style;
    readonly DRect area;
    readonly PointerLayer? pen;
    readonly Pulse?[] pulses=new Pulse?[3];
    readonly (int X,int Y,double When)[] trail=new (int,int,double)[12];
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly DispatcherTimer timer=new(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(12)};
    readonly bool demo,externalClicks;
    readonly nint exclude;
    readonly Action<string>? onError;
    int buttons,index,count,head;
    SD.Point? last;
    double lastFrame=-10;
    bool closed;
    internal LiveZoom? Lens{get;}
    internal bool Simulated=>demo;
    internal DRect Source=>Lens?.Crop(clock.Elapsed.TotalSeconds)??area;
    public int Uploads=>(pen?.Paints??0)+pulses.Sum(p=>p?.Layer.Paints??0);
    public LivePointer(LiveStyle style,DRect box,bool synthetic=false,bool externalClicks=false,Action<string>? onError=null,nint excludeWindow=0){
        exclude=excludeWindow;
        this.style=style;area=box;this.externalClicks=externalClicks;this.onError=onError;demo=synthetic;
        if(style.Zoom>1)Lens=new LiveZoom(box,style);
        if(style.Mode!=0||demo)pen=new(style.Mode==2?112:48);
        if(synthetic)return;
        buttons=MouseButtons();timer.Tick+=Tick;timer.Start();Tick(null,EventArgs.Empty);
    }
    void Tick(object? sender,EventArgs e){
        if(closed)return;
        try{
            int down=externalClicks?0:MouseButtons();
            if(GetCursorPos(out var p)&&!PointerRecorder.OnControl(exclude,p))Step(p.X,p.Y,down,clock.Elapsed.TotalSeconds);
            else Step(int.MinValue,int.MinValue,down,clock.Elapsed.TotalSeconds);
        }catch(Exception ex){Fail(ex);}
    }
    void Fail(Exception ex){Dispose();onError?.Invoke(Tr("포인터 효과 중지 · ")+ex.Message);}
    // When recording a track, use exactly its click coordinates, including very fast double clicks.
    internal void RecordedClick(SD.Point p,int button){
        timer.Dispatcher.BeginInvoke(()=>{
            if(closed)return;
            try{StartPulse(p.X,p.Y,button,clock.Elapsed.TotalSeconds);}catch(Exception e){Fail(e);}
        });
    }
    static void Disc(SD.Graphics g,SD.Color color,int alpha,float r,float x=0,float y=0){
        using var brush=new SD.SolidBrush(SD.Color.FromArgb(alpha,color));g.FillEllipse(brush,x-r,y-r,r*2,r*2);
    }
    static void Ring(SD.Graphics g,SD.Color color,int alpha,float r,float width){
        using var line=new SD.Pen(SD.Color.FromArgb(alpha,color),width);
        g.DrawEllipse(line,-r,-r,r*2,r*2);
    }
    void StartPulse(int x,int y,int pressed,double t){
        if(!area.Contains(x,y))return;
        Lens?.Hit(x,y,t);
        var pulse=pulses[index]??=new Pulse();index=(index+1)%pulses.Length;
        pulse.Active=true;pulse.Start=t;pulse.X=x;pulse.Y=y;
        pulse.Color=pressed==2?SD.Color.FromArgb(0xdc,0x45,0x94):style.Color;
        lastFrame=-10;
    }
    internal void Step(int x,int y,int down,double t){
        if(closed)return;
        int pressed=down&~buttons;buttons=down;
        if(pressed!=0)StartPulse(x,y,pressed,t);
        double interval=1d/style.Rate;
        if(t-lastFrame<interval-.001)return;
        lastFrame=t-lastFrame>interval*2?t:lastFrame+interval;
        foreach(var p in pulses){
            if(p==null||!p.Active)continue;
            float f=(float)((t-p.Start)/.47);
            if(f>=1){p.Layer.Hide();p.Active=false;continue;}
            f=Clamp(f,0,1);
            var g=p.Layer.Begin();float r=13+43*(1-(1-f)*(1-f));
            Disc(g,p.Color,(int)(65*(1-f)),r);
            Ring(g,SD.Color.White,(int)(210*(1-f)),r+2,2);
            Ring(g,p.Color,(int)(255*(1-f*f)),r,4-f*2);
            if(f<.66f)Ring(g,p.Color,(int)(160*(1-f/.66f)),r*.63f,2);
            p.Layer.ShowAt(p.X,p.Y);
        }
        if(pen==null)return;
        if(!area.Contains(x,y)){pen.Hide();last=null;count=0;return;}
        bool changed=last is not SD.Point point||point.X!=x||point.Y!=y;
        if(!changed&&count==0)return;
        if(style.Mode==2&&changed&&last is SD.Point prev){
            trail[head]=(prev.X,prev.Y,t);head=(head+1)%trail.Length;
            count=Min(count+1,trail.Length);
        }
        last=new SD.Point(x,y);
        var draw=pen.Begin();
        while(count>0&&t-trail[(head-count+trail.Length)%trail.Length].When>.195)count--;
        for(int i=count;i>0;i--){
            var dot=trail[(head-i+trail.Length)%trail.Length];
            float strength=(float)Max(0,1-(t-dot.When)/.195);
            if(Abs(dot.X-x)<99&&Abs(dot.Y-y)<99)
                Disc(draw,style.Color,(int)(120*strength),2+8*strength,dot.X-x,dot.Y-y);
        }
        if(style.Mode!=0){
            Disc(draw,style.Color,74,21);
            Ring(draw,SD.Color.White,172,22,1.7f);Ring(draw,style.Color,230,20,2.4f);
        }
        if(demo){
            SD.Point[] pts=[new(0,0),new(2,25),new(8,19),new(14,29),new(19,26),new(13,16),new(22,15)];
            using var outline=new SD.Pen(SD.Color.FromArgb(25,31,46),2){LineJoin=SD.Drawing2D.LineJoin.Round};
            draw.FillPolygon(SD.Brushes.White,pts);draw.DrawPolygon(outline,pts);
        }
        pen.ShowAt(x,y);
    }
    internal void ComposeDemo(SD.Graphics canvas){
        if(!demo)return;
        if(last is SD.Point xy)pen?.Compose(canvas,xy.X,xy.Y);
        foreach(var p in pulses)if(p!=null&&p.Active)p.Layer.Compose(canvas,p.X,p.Y);
    }
    public void Dispose(){
        if(closed)return;closed=true;timer.Stop();timer.Tick-=Tick;
        pen?.Dispose();foreach(var item in pulses)item?.Dispose();
    }
}
