namespace Winshot;
using SD=System.Drawing;
using G=System.Drawing.Drawing2D;
using Imaging=System.Drawing.Imaging;

// No unredacted frame files. The source decoder, compositor and encoder exchange
// one BGRA frame at a time over local pipes.
internal sealed class RawMovie : IDisposable {
    readonly Process proc;
    readonly CancellationTokenRegistration cancel;
    readonly CancellationToken token;
    readonly Task<string> error;
    RawMovie(List<string> args,CancellationToken ct){
        token=ct;ct.ThrowIfCancellationRequested();
        args.AddRange(["-an","-sn","-threads","1","-pix_fmt","bgra","-f","rawvideo","pipe:1"]);
        proc=Media.Run(args,true);error=proc.StandardError.ReadToEndAsync();
        cancel=ct.Register(Stop);
    }
    // Validation must decode each transmitted frame exactly once, without
    // the clip editor's padding, fixed-rate sampling or final frame cloning.
    internal static RawMovie DecodeAll(string path,int w,int h,CancellationToken ct)=>
        new(["-nostdin","-threads","2","-protocol_whitelist","file,pipe","-i",path,
            "-vf",$"scale={w}:{h}:flags=bicubic,format=bgra","-fps_mode","passthrough"],ct);
    public static RawMovie Source(EditClip c,int width,int height,int fps,CancellationToken ct){
        // tpad also gives very short and low-frame-rate takes an initial sample.
        return new(["-nostdin","-threads","2","-ss",Media.Num(c.Start),"-t",Media.Num(c.End-c.Start),
            "-protocol_whitelist","file,pipe","-i",c.Source.Path,"-vf",
            $"setpts=(PTS-STARTPTS)/{Media.Num(c.Rate)},tpad=stop_mode=clone:stop_duration=1,fps={fps}:round=near,scale={width}:{height}:flags=bicubic,format=bgra"],ct);
    }
    public static RawMovie? Camera(EditClip clip,SceneLook look,double t,CancellationToken ct){
        if(!look.Camera||clip.CameraPath==null)return null;
        return new(["-nostdin","-threads","2","-ss",Media.Num(t),"-protocol_whitelist","file,pipe","-i",clip.CameraPath,"-vf",
            $"setpts=(PTS-STARTPTS)/{Media.Num(clip.Rate)},fps=30,scale=640:360:force_original_aspect_ratio=increase,crop=640:360"],ct);
    }
    public static RawMovie Background(string path,int w,int h,double at,CancellationToken ct){
        return new(["-nostdin","-threads","2","-stream_loop","-1","-protocol_whitelist","file,pipe","-i",path,
            "-ss",Media.Num(at),"-vf",$"fps=30,scale={w}:{h}:force_original_aspect_ratio=increase,crop={w}:{h},format=bgra"],ct);
    }
    public bool Next(byte[] bytes){
        token.ThrowIfCancellationRequested();
        try{proc.StandardOutput.BaseStream.ReadExactly(bytes);return true;}
        catch(EndOfStreamException){
            token.ThrowIfCancellationRequested();
            if(proc.WaitForExit(3000)&&proc.ExitCode==0)return false;
            if(!proc.HasExited)Stop();
            var message=error.GetAwaiter().GetResult();
            throw new IOException(Tr("영상 프레임을 읽지 못했습니다. ")+message[..Min(message.Length,350)]);
        }
    }
    void Stop(){try{if(!proc.HasExited)proc.Kill();}catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}}
    public void Dispose(){cancel.Dispose();Stop();proc.Dispose();}
}

internal sealed class SceneFrames {
    internal static async Task Send(MoviePlan plan,Stream pipe,int w,int h,CancellationToken token,WorkRange? range=null){
        using(pipe){
            double elapsed=0,from=range?.From??0,to=range?.To??plan.Duration;int frame=0;
            var look=plan.Scene;
            byte[] output=new byte[checked(w*h*4)];
            byte[]? moving=look.Frame&&look.Back==4?new byte[output.Length]:null;
            using var video=moving==null?null:RawMovie.Background(look.MediaPath!,w,h,from,token);
            foreach(var c in plan.Clips){
                token.ThrowIfCancellationRequested();
                if(elapsed>=to)break;
                if(elapsed+c.Duration<=from){elapsed+=c.Duration;continue;}
                // Keep the original clip for all effects. Seek the decoder straight to the first visible frame.
                double cut=Max(0,from-elapsed);
                double anchor=Min(c.End-.0001,c.Start+cut*c.Rate);
                double readFrom=anchor>c.End-.09?Max(c.Start,c.End-.11):anchor;
                var partial=c with{Start=readFrom};
                using var decoder=RawMovie.Source(partial,c.Source.Width,c.Source.Height,30,token);
                using var art=new SceneRaster(c,look,PointerTrack.For(c),w,h);
                using var camera=RawMovie.Camera(c,look,readFrom,token);
                var face=camera!=null?new byte[640*360*4]:null;
                var bytes=new byte[checked(c.Source.Width*c.Source.Height*4)];
                int end=(int)Round((Min(elapsed+c.Duration,to)-from)*30),first=frame;
                for(int skip=0;skip<(int)Floor((anchor-readFrom)*30/c.Rate);skip++){
                    if(!decoder.Next(bytes))break;
                    if(face!=null&&!camera!.Next(face))face=null;
                }
                while(frame<end){
                    token.ThrowIfCancellationRequested();
                    double t=Min(c.End-.0001,anchor+(frame-first)*c.Rate/30);
                    if(frame==first||t<c.End-.00011){
                        if(!decoder.Next(bytes))throw new IOException(Tr("영상이 선택한 구간보다 짧습니다. 구간 끝을 확인하세요."));
                    }
                    if(video!=null&&!video.Next(moving!))throw new IOException(Tr("동영상 배경을 읽지 못했습니다."));
                    if(face!=null&&(frame==first||t<c.End-.00011)&&!camera!.Next(face))face=null;
                    art.Draw(bytes,c.Source.Width,c.Source.Height,t,output,moving,face);
                    await pipe.WriteAsync(output,token).ConfigureAwait(false);frame++;
                }
                elapsed+=c.Duration;
            }
        }
    }
}

internal sealed partial class SceneRaster:IDisposable {
    readonly int w,h;
    readonly EditClip clip;
    readonly SceneLook style;
    readonly PointerTrack track;
    readonly Motion camera;
    readonly SD.Bitmap canvas;
    readonly SD.Graphics g;
    readonly SD.Bitmap? paper;
    readonly SD.RectangleF box;
    readonly FrameBox crop;
    readonly float radius;
    readonly Shield[] masks;
    readonly double[] maskEnd;
    static SD.Color Ink(string value)=>SD.Color.FromArgb(255,Convert.ToInt32(value.Substring(1,2),16),
        Convert.ToInt32(value.Substring(3,2),16),Convert.ToInt32(value.Substring(5,2),16));
    internal SceneRaster(EditClip clip,SceneLook look,PointerTrack track,int w,int h){
        this.clip=clip;style=look;this.track=track;camera=new(clip,style,track);this.w=w;this.h=h;
        crop=clip.Zoom??new(0,0,1,1);
        masks=(clip.Masks??[]).OrderBy(m=>m.From).ToArray();
        maskEnd=new double[masks.Length];
        for(int i=0;i<masks.Length;i++)maskEnd[i]=Max(masks[i].To,i==0?0:maskEnd[i-1]);
        double sw=clip.Source.Width*crop.Width,sh=clip.Source.Height*crop.Height;
        double k=Min(w/sw,h/sh)*(look.Frame?1-.02*look.Padding:1);
        float fw=(float)(sw*k),fh=(float)(sh*k);
        box=new((w-fw)*.5f,(h-fh)*.5f,fw,fh);
        radius=look.Frame?(float)Min(Min(fw,fh)*.5,look.Radius*Max(w,h)/1200d):0;
        if(look.Frame&&look.Back!=4)paper=Backdrop(w,h,look);
        canvas=new(w,h,Imaging.PixelFormat.Format32bppRgb);g=SD.Graphics.FromImage(canvas);
        g.SmoothingMode=G.SmoothingMode.AntiAlias;
        g.InterpolationMode=G.InterpolationMode.Bilinear;
        g.PixelOffsetMode=G.PixelOffsetMode.Half;
    }
    static SD.Bitmap Backdrop(int w,int h,SceneLook style){
        var bitmap=new SD.Bitmap(w,h,Imaging.PixelFormat.Format32bppRgb);
        using(var p=SD.Graphics.FromImage(bitmap)){
            p.Clear(Ink(style.Color));
            if(style.Back==0){
                var palette=Pixels.Styles[style.Style];
                using var brush=new G.LinearGradientBrush(new DRect(0,0,w,h),Ink(palette.a),Ink(palette.c),36f);
                brush.InterpolationColors=new G.ColorBlend(3){Colors=[Ink(palette.a),Ink(palette.b),Ink(palette.c)],Positions=[0,.54f,1]};
                p.FillRectangle(brush,0,0,w,h);
            }else if(style.Back>=2){
                using var src=SD.Image.FromFile(style.MediaPath!);
                var k=Max((float)w/src.Width,(float)h/src.Height);float x=src.Width*k,y=src.Height*k;
                p.InterpolationMode=G.InterpolationMode.HighQualityBicubic;p.DrawImage(src,(w-x)/2,(h-y)/2,x,y);
            }
        }
        if(style.Blur<=0)return bitmap;
        using(bitmap)return Soften(bitmap,style.Blur);
    }
    static SD.Bitmap Soften(SD.Bitmap input,int amount){
        // Multiscale low pass. The final bicubic pass removes block boundaries.
        int w=input.Width,h=input.Height;
        double k=1+amount*Max(w,h)/3200d;
        using var small=new SD.Bitmap(Max(3,(int)(w/k)),Max(3,(int)(h/k)));
        using(var p=SD.Graphics.FromImage(small)){
            p.InterpolationMode=G.InterpolationMode.HighQualityBilinear;
            p.DrawImage(input,0,0,small.Width,small.Height);
        }
        var result=new SD.Bitmap(w,h);
        using(var p=SD.Graphics.FromImage(result)){
            p.InterpolationMode=G.InterpolationMode.HighQualityBicubic; p.PixelOffsetMode=G.PixelOffsetMode.Half;
            p.DrawImage(small,-(int)k,-(int)k,w+(int)k*2,h+(int)k*2);
        }
        return result;
    }
    static G.GraphicsPath RoundRect(SD.RectangleF r,float radius){
        var path=new G.GraphicsPath();float d=Min(Min(r.Width,r.Height),radius*2);
        if(d<1){path.AddRectangle(r);return path;}
        path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    internal IEnumerable<Shield> ActiveMasks(double time){
        int l=0,r=maskEnd.Length;
        while(l<r){int mid=(l+r)/2;if(maskEnd[mid]<time)l=mid+1;else r=mid;}
        for(int i=l;i<masks.Length&&masks[i].From<=time;i++)if(masks[i].To>=time)yield return masks[i];
    }
    static void Protect(byte[] bytes,int width,int height,DRect area,int block,bool black){
        for(int y=area.Top;y<area.Bottom;y+=block)for(int x=area.Left;x<area.Right;x+=block){
            int right=Min(area.Right,x+block),bottom=Min(area.Bottom,y+block),n=(bottom-y)*(right-x),b=0,g=0,r=0;
            if(!black)for(int j=y;j<bottom;j++)for(int i=x;i<right;i++){
                int offset=4*(j*width+i);b+=bytes[offset];g+=bytes[offset+1];r+=bytes[offset+2];
            }
            for(int j=y;j<bottom;j++)for(int i=x;i<right;i++){
                int offset=4*(j*width+i);bytes[offset]=(byte)(b/n);bytes[offset+1]=(byte)(g/n);bytes[offset+2]=(byte)(r/n);bytes[offset+3]=255;
            }
        }
    }
    internal unsafe void Draw(byte[] input,int width,int height,double t,byte[] target,byte[]? moving=null,byte[]? face=null){
        if(input.Length!=checked(4*width*height)||target.Length!=checked(w*h*4)||(moving!=null&&moving.Length!=target.Length))
            throw new ArgumentException(Tr("잘못된 영상 크기입니다."));
        var active=ActiveMasks(t).ToArray();
        if(clip.Cover!=null||active.Length>0){
            input=(byte[])input.Clone();
            foreach(var m in active)Protect(input,width,height,m.Area.Pixels(width,height),Max(3,(int)Round(clip.Block*(double)width/clip.Source.Width)),clip.MaskMode==1);
            if(clip.Cover!=null)Protect(input,width,height,clip.Cover.Pixels(width,height),24,true);
        }
        var pose=camera.At(t);
        var imageRect=crop.Pixels(width,height);
        fixed(byte* data=input,bg=moving){
            using var src=new SD.Bitmap(width,height,width*4,Imaging.PixelFormat.Format32bppRgb,(nint)data);
            using var background=moving==null?null:new SD.Bitmap(w,h,w*4,Imaging.PixelFormat.Format32bppRgb,(nint)bg);
            using var blurred=background!=null&&style.Blur>0?Soften(background,style.Blur):null;
            Paint(src,blurred??background??paper,imageRect,pose,t);
            if(face!=null)PaintCamera(face,pose.Level);
            PaintShortcut(t);
            g.Flush(G.FlushIntention.Sync);
            var bits=canvas.LockBits(new(0,0,w,h),Imaging.ImageLockMode.ReadOnly,Imaging.PixelFormat.Format32bppRgb);
            try{Marshal.Copy(bits.Scan0,target,0,target.Length);}finally{canvas.UnlockBits(bits);}
        }
        for(int i=3;i<target.Length;i+=4)target[i]=255;
    }
    SD.PointF ContentPoint(double x,double y)=>new(box.X+(float)((x-crop.X)/crop.Width)*box.Width,box.Y+(float)((y-crop.Y)/crop.Height)*box.Height);
    void Paint(SD.Bitmap src,SD.Bitmap? backdrop,DRect area,CameraState state,double time){
        g.ResetTransform();g.ResetClip();g.Clear(SD.Color.Black);
        float z=(float)state.Level;
        var focus=ContentPoint(state.X,state.Y);
        float dx=Clamp(w*.5f-z*focus.X,w*(1-z),0),dy=Clamp(h*.5f-z*focus.Y,h*(1-z),0);
        g.TranslateTransform(dx,dy);g.ScaleTransform(z,z);
        if(backdrop!=null)g.DrawImage(backdrop,0,0,w,h);
        using var path=RoundRect(box,radius);
        if(style.Frame&&style.Shadow>0){
            for(int step=12;step>0;step--){
                float q=step*Min(w,h)/380f;
                var rect=box;rect.Inflate(q,q);rect.Offset(0,Min(w,h)*.014f);
                using var shadow=RoundRect(rect,radius+q);
                using var shade=new SD.SolidBrush(SD.Color.FromArgb((int)((18-step)*style.Shadow/80d),4,10,22));
                g.FillPath(shade,shadow);
            }
        }
        g.SetClip(path);
        using var attr=new Imaging.ImageAttributes();attr.SetWrapMode(G.WrapMode.TileFlipXY);
        var dest=new SD.PointF[]{new(box.Left,box.Top),new(box.Right,box.Top),new(box.Left,box.Bottom)};
        g.DrawImage(src,dest,area,SD.GraphicsUnit.Pixel,attr);
        // Reproject only the CURRENT, already masked image. No prior unmasked frame is sampled.
        if(style.BlurMotion>0&&clip.Moves?.Length>0)for(int sample=4;sample>=1;sample--){
            var earlier=camera.At(Max(clip.Start,time-style.Shutter*.00025*sample*clip.Rate));var before=ContentPoint(earlier.X,earlier.Y);
            float zoom=(float)earlier.Level;
            var ox=(Clamp(w*.5f-zoom*before.X,w*(1-zoom),0)-dx)/z;var oy=(Clamp(h*.5f-zoom*before.Y,h*(1-zoom),0)-dy)/z;
            if(Abs(ox)+Abs(oy)+Abs(z-zoom)*h>1){
                var alpha=new Imaging.ColorMatrix{Matrix33=style.BlurMotion*(6-sample)*.00049f};attr.SetColorMatrix(alpha);
                var trail=dest.Select(p=>new SD.PointF(ox+p.X*zoom/z,oy+p.Y*zoom/z)).ToArray();
                g.DrawImage(src,trail,area,SD.GraphicsUnit.Pixel,attr);
            }
        }
        if(style.Show&&!track.Baked)DrawPointer(time);
        g.ResetClip();
        if(style.Frame&&style.Edge){using var edge=new SD.Pen(SD.Color.FromArgb(180,255,255,255),Max(1,Min(w,h)/580f));g.DrawPath(edge,path);}
        g.ResetTransform();
    }
    public void Dispose(){g.Dispose();canvas.Dispose();paper?.Dispose();}
}
