using SD=System.Drawing;
using Imaging=System.Drawing.Imaging;
namespace Winshot;

// Immutable snapshots keep the capture thread independent of the WPF input timer.
// All coordinates are physical, including desktops to the left of the primary one.
internal sealed class LiveZoom(DRect bounds,LiveStyle style) {
    internal readonly record struct View(double Scale,double X,double Y);
    sealed record Move(double At,View From,View Target);
    Move? last;
    readonly View home=new(1,bounds.X+bounds.Width*.5,bounds.Y+bounds.Height*.5);
    readonly double ramp=Clamp(style.Ramp,.14,.8),hold=Clamp(style.Hold,.4,5);
    static double Smooth(double k){k=Clamp(k,0,1);return k*k*k*(10+k*(-15+6*k));}
    static View Pan(View a,View b,double k)=>new(a.Scale+(b.Scale-a.Scale)*k,a.X+(b.X-a.X)*k,a.Y+(b.Y-a.Y)*k);
    internal View At(double seconds){
        var move=Volatile.Read(ref last);
        if(move==null)return home;
        double elapsed=seconds-move.At;
        if(elapsed<ramp)return Pan(move.From,move.Target,Smooth(elapsed/ramp));
        if(elapsed<ramp+hold)return move.Target;
        return Pan(move.Target,home,Smooth((elapsed-ramp-hold)/(ramp*1.22)));
    }
    internal void Hit(int x,int y,double time){
        if(!bounds.Contains(x,y)||style.Zoom<=1)return;
        double z=Clamp(style.Zoom,1,4);
        double w=bounds.Width/(2*z),h=bounds.Height/(2*z);
        var target=new View(z,Clamp(x,bounds.Left+w,bounds.Right-w),Clamp(y,bounds.Top+h,bounds.Bottom-h));
        Volatile.Write(ref last,new Move(time,At(time),target));
    }
    internal DRect Crop(double t){
        var v=At(t);if(v.Scale<1.0001)return bounds;
        int w=Clamp((int)Round(bounds.Width/v.Scale),2,bounds.Width),h=Clamp((int)Round(bounds.Height/v.Scale),2,bounds.Height);
        return new(Clamp((int)Round(v.X-w*.5),bounds.Left,bounds.Right-w),Clamp((int)Round(v.Y-h*.5),bounds.Top,bounds.Bottom-h),w,h);
    }
    internal static DRect Project(DRect area,DRect crop,FrameBox box,int padding=3){
        // Round outwards and cover the resampling kernel at the black edge.
        var pixels=box.Pixels(area.Width,area.Height);pixels.Offset(area.Location);
        pixels.Inflate(padding,padding);pixels.Intersect(crop);
        if(pixels.Width<=0||pixels.Height<=0)return DRect.Empty;
        double kx=area.Width/(double)crop.Width,ky=area.Height/(double)crop.Height;
        return DRect.FromLTRB((int)Floor((pixels.Left-crop.Left)*kx),(int)Floor((pixels.Top-crop.Top)*ky),
            (int)Ceiling((pixels.Right-crop.Left)*kx),(int)Ceiling((pixels.Bottom-crop.Top)*ky));
    }
}

// Scale before drawing the cursor, fixed masks and camera. Never transform global Windows input.
internal static partial class DesktopFrames {
    [DllImport("user32.dll")]static extern nint GetDC(nint window);
    [DllImport("user32.dll")]static extern int ReleaseDC(nint window,nint dc);
    [DllImport("user32.dll")]static extern int GetSystemMetrics(int metric);
    [DllImport("gdi32.dll")]static extern int SetStretchBltMode(nint dc,int mode);
    [DllImport("gdi32.dll")]static extern bool SetBrushOrgEx(nint dc,int x,int y,nint old);
    [DllImport("gdi32.dll",SetLastError=true)]static extern bool StretchBlt(nint to,int x,int y,int w,int h,nint from,int left,int top,int width,int height,uint operation);
    static void CaptureFrame(SD.Graphics g,DRect area,DRect crop){
        if(crop==area){
            g.CopyFromScreen(area.Location,SD.Point.Empty,area.Size,SD.CopyPixelOperation.SourceCopy);
            return;
        }
        var dc=GetDC(0);if(dc==0)throw new IOException(Tr("화면을 읽을 수 없습니다."));
        try{
            var dest=g.GetHdc();
            try{
                var prev=SetStretchBltMode(dest,4);
                try{
                    SetBrushOrgEx(dest,0,0,0);
                    if(!StretchBlt(dest,0,0,area.Width,area.Height,dc,crop.X,crop.Y,crop.Width,crop.Height,0x40CC0020))
                        throw new System.ComponentModel.Win32Exception();
                }finally{if(prev!=0)SetStretchBltMode(dest,prev);}
            }finally{g.ReleaseHdc(dest);}
        }finally{ReleaseDC(0,dc);}
    }
    internal static void Blackout(SD.Graphics graphics,DRect area,DRect crop,FrameBox[]? masks){
        if(masks==null)return;
        foreach(var mask in masks){
            var rect=LiveZoom.Project(area,crop,mask);
            if(rect.Width>0&&rect.Height>0)graphics.FillRectangle(SD.Brushes.Black,rect);
        }
    }
    static BitmapSource MonitorFrame(SD.Bitmap src){
        double k=Min(1,Min(312d/src.Width,162d/src.Height));
        int w=Max(2,(int)Round(src.Width*k)),h=Max(2,(int)Round(src.Height*k));
        using var small=new SD.Bitmap(w,h,Imaging.PixelFormat.Format32bppArgb);
        using(var g=SD.Graphics.FromImage(small))g.DrawImage(src,0,0,w,h);
        var bytes=new byte[4*w*h];
        var bits=small.LockBits(new DRect(0,0,w,h),Imaging.ImageLockMode.ReadOnly,small.PixelFormat);
        try{Marshal.Copy(bits.Scan0,bytes,0,bytes.Length);}finally{small.UnlockBits(bits);}
        return Pixels.From(bytes,w,h);
    }
}

internal static class LiveRelay {
    public const int Port=48762;
    internal static string Input(int port)=>$"udp://127.0.0.1:{port}?localaddr=127.0.0.1&overrun_nonfatal=1&fifo_size=8192";
    public static void Output(List<string> args,RecordPlan plan,string path){
        if(plan.Obs==0){args.Add(path);return;}
        if(plan.Obs is not (1 or 2)||plan.Gif||plan.Port is <1024 or >65535)throw new InvalidOperationException(Tr("방송 출력과 포트 설정을 확인하세요."));
        var endpoint=$"udp://127.0.0.1:{plan.Port}?pkt_size=1316&localaddr=127.0.0.1";
        // One H.264 encoder feeds the recording and the local MPEG-TS receiver.
        args.AddRange(["-map","0:v:0","-an","-tune","zerolatency","-g",Max(4,plan.Fps/2).ToString(),"-sc_threshold","0","-x264-params","repeat-headers=1"]);
        if(plan.Obs==2)args.AddRange(["-f","mpegts","-muxdelay","0","-flush_packets","1",endpoint]);
        else{
            var name=Path.GetFileName(path);
            if(!Regex.IsMatch(name,@"^\.winshot-[a-f0-9]{32}\.mp4$"))throw new InvalidOperationException(Tr("임시 녹화 경로 오류"));
            args.AddRange(["-f","tee",$"[f=mp4:movflags=+faststart]{name}|[f=mpegts:flush_packets=1:onfail=ignore]{endpoint}"]);
        }
    }
}
