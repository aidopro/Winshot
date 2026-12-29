namespace Winshot;

using Drawing=System.Drawing;
using Imaging=System.Drawing.Imaging;
using Graphics=System.Drawing.Graphics;

internal record CameraChoice(string Device,int Position=0,int Size=24,bool Circle=true,bool Mirror=true) {
    internal DRect Bounds(int w,int h){
        int m=Max(2,Min(w,h)/35);
        int size=Max(8,Min((int)(w*Size*.01),Min(w,h)-2*m));
        int height=Circle?size:Max(6,size*9/16);
        return new(Position is 1 or 3?m:w-size-m,Position>=2?m:h-height-m,size,height);
    }
}

// A single camera session serves both the live test and compositing. Only the latest
// frame is held in memory. A separate silent video requires explicit selection.
internal sealed class WebcamFeed : IDisposable {
    const int W=640,H=360;
    readonly Process process;
    readonly Task<string> errors;
    readonly Task frames;
    readonly TaskCompletionSource first=new(TaskCreationOptions.RunContinuationsAsynchronously);
    byte[]? latest;
    volatile bool disposed;
    internal bool Lost=>frames.IsCompleted;
    internal static async Task<string[]> Devices(){
        // DirectShow prints its device list at INFO, not ERROR, and exits with no input.
        using var find=Media.Run(["-loglevel","info","-list_devices","true","-f","dshow","-i","dummy"]);
        var info=find.StandardError.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(8000);
        try{await find.WaitForExitAsync(timeout.Token);}
        catch(OperationCanceledException){find.Kill();throw new TimeoutException(Tr("웹캠 목록을 읽지 못했습니다."));}
        var names=Regex.Matches(await info,"\"([^\"\\r\\n]+)\"\\s+\\((?:video|none)\\)",RegexOptions.IgnoreCase);
        return names.Select(m=>m.Groups[1].Value).Distinct().ToArray();
    }
    WebcamFeed(CameraChoice settings,bool synthetic){
        var args=new List<string>{"-nostdin"};
        if(synthetic)args.AddRange(["-re","-f","lavfi","-i","color=c=0xff4010:s=640x360:r=15,drawbox=x=20:y=40:w=100:h=220:c=blue:t=fill"]);
        else args.AddRange(["-f","dshow","-rtbufsize","96M","-i","video="+settings.Device]);
        string filter="fps=24,scale=640:360:force_original_aspect_ratio=increase,crop=640:360"+(settings.Mirror?",hflip":"");
        args.AddRange(["-an","-sn","-vf",filter,"-pix_fmt","bgra","-c:v","rawvideo","-threads","1","-f","rawvideo","pipe:1"]);
        process=Media.Run(args,true);
        errors=process.StandardError.ReadToEndAsync();
        frames=Task.Run(Read);
    }
    async Task Read(){
        try{
            var data=new byte[W*H*4];
            while(!disposed){
                await process.StandardOutput.BaseStream.ReadExactlyAsync(data);
                lock(first){
                    var swap=latest;latest=data;data=swap??new byte[W*H*4];
                }
                first.TrySetResult();
            }
        }catch(Exception e){
            if(!disposed){
                var err=errors.IsCompletedSuccessfully?errors.Result:e.Message;
                first.TrySetException(new IOException(Tr("카메라를 열 수 없습니다. 다른 앱이 사용 중인지, Windows 카메라 권한이 켜져 있는지 확인하세요.\n")+err[..Min(300,err.Length)]));
            }
        }
    }
    internal static async Task<WebcamFeed> Open(CameraChoice choice,CancellationToken ct,bool synthetic=false){
        var feed=new WebcamFeed(choice,synthetic);
        try{await feed.first.Task.WaitAsync(TimeSpan.FromSeconds(10),ct);return feed;}
        catch(TimeoutException){feed.Dispose();throw new TimeoutException(Tr("웹캠이 10초 안에 응답하지 않았습니다. 다른 장치를 선택하거나 카메라를 꺼 주세요."));}
        catch{feed.Dispose();throw;}
    }
    internal BitmapSource? Preview(){
        lock(first){return latest==null?null:Pixels.From(latest,W,H);}
    }
    internal async Task SaveLayer(string target,CancellationToken stop){
        using var writer=Media.Run(["-f","rawvideo","-video_size","640x360","-pixel_format","bgra","-framerate","24","-i","pipe:0",
            "-an","-c:v","libx264","-crf","19","-preset","veryfast","-pix_fmt","yuv420p","-movflags","+faststart",target]);
        var errors=writer.StandardError.ReadToEndAsync();
        var copy=new byte[W*H*4];var sw=Stopwatch.StartNew();
        using var timeout=new CancellationTokenSource();
        using var ending=stop.Register(()=>timeout.CancelAfter(9000));
        using var limit=timeout.Token.Register(()=>{try{if(!writer.HasExited)writer.Kill();}catch{}});
        try{
            using(var input=writer.StandardInput.BaseStream){
                for(int i=0;!stop.IsCancellationRequested;i++){
                    lock(first){if(latest==null||Lost)break;Buffer.BlockCopy(latest,0,copy,0,copy.Length);}
                    await input.WriteAsync(copy,timeout.Token).ConfigureAwait(false);
                    var delay=(int)Clamp((i+1)*1000d/24-sw.Elapsed.TotalMilliseconds,0,45);
                    if(delay>0)try{await Task.Delay(delay,stop).ConfigureAwait(false);}catch(OperationCanceledException){break;}
                }
            }
            await writer.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            var message=await errors;
            if(writer.ExitCode!=0||!File.Exists(target)||new FileInfo(target).Length<512)
                throw new IOException(Tr("웹캠 트랙을 만들 수 없습니다. ")+message[..Min(message.Length,180)]);
        }finally{if(!writer.HasExited)writer.Kill();}
    }
    internal unsafe void Paint(Graphics g,CameraChoice choice,int width,int height){
        var r=choice.Bounds(width,height);
        var state=g.Save();
        using var clip=new Drawing.Drawing2D.GraphicsPath();
        if(choice.Circle)clip.AddEllipse(r);else clip.AddRectangle(r);
        g.SetClip(clip);
        try{
            lock(first){
                if(latest==null||Lost)return;
                fixed(byte* scan=latest){
                    using var cam=new Drawing.Bitmap(W,H,4*W,Imaging.PixelFormat.Format32bppRgb,(nint)scan);
                    var src=choice.Circle?new DRect((W-H)/2,0,H,H):new DRect(0,0,W,H);
                    g.DrawImage(cam,r,src,Drawing.GraphicsUnit.Pixel);
                }
            }
        }finally{g.Restore(state);}
        using var pen=new Drawing.Pen(Drawing.Color.White,Max(1,Min(width,height)/330f));
        g.SmoothingMode=Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if(choice.Circle)g.DrawEllipse(pen,r);else g.DrawRectangle(pen,r);
    }
    public void Dispose(){
        if(disposed)return;disposed=true;
        try{if(!process.HasExited)process.Kill();process.WaitForExit(1500);}catch(InvalidOperationException){}
        process.Dispose();
        lock(first)latest=null;
    }
}

// Fallback for devices whose desktop coordinates are rejected by gdigrab.
// BitBlt happens in the per-monitor DPI-aware application. Closing the pipe
// cleanly finalizes the output container even if stdin commands are unsupported.
internal static partial class DesktopFrames {
    [StructLayout(LayoutKind.Sequential)]struct CursorInfo{public int Size,Flags;public nint Cursor;public Drawing.Point Position;}
    [StructLayout(LayoutKind.Sequential)]struct IconInfo{public int Icon,X,Y;public nint Mask,Color;}
    [DllImport("user32.dll")]static extern bool GetCursorInfo(ref CursorInfo info);
    [DllImport("user32.dll")]static extern bool GetIconInfo(nint cursor,out IconInfo info);
    [DllImport("user32.dll")]static extern bool DrawIconEx(nint dc,int x,int y,nint icon,int w,int h,uint step,nint brush,uint flags);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(nint o);
    static void DrawCursor(Graphics g,DRect box,DRect crop){
        var ci=new CursorInfo{Size=Marshal.SizeOf<CursorInfo>()};
        if(!GetCursorInfo(ref ci)||ci.Flags!=1||!GetIconInfo(ci.Cursor,out var ico))return;
        try{
            var dc=g.GetHdc();
            try{
                if(!box.Contains(ci.Position))return;
                double sx=box.Width/(double)crop.Width,sy=box.Height/(double)crop.Height;
                int w=crop==box?0:(int)Round(GetSystemMetrics(13)*sx),h=crop==box?0:(int)Round(GetSystemMetrics(14)*sy);
                DrawIconEx(dc,(int)Round((ci.Position.X-ico.X-crop.X)*sx),(int)Round((ci.Position.Y-ico.Y-crop.Y)*sy),ci.Cursor,w,h,0,0,3);
            }
            finally{g.ReleaseHdc(dc);}
        }finally{if(ico.Mask!=0)DeleteObject(ico.Mask);if(ico.Color!=0)DeleteObject(ico.Color);}
    }
    internal static unsafe void Send(Stream stream,RecordPlan plan,WebcamFeed? camera,CancellationToken stop,LivePointer? overlay=null){
        using(stream){
            var box=plan.Area;
            using var bitmap=new Drawing.Bitmap(box.Width,box.Height,Imaging.PixelFormat.Format32bppRgb);
            using var graphics=Graphics.FromImage(bitmap);
            using var protection=plan.AutoMasks==null?null:new ScreenMosaic(box,plan.AutoMasks);
            bool covered=false;
            var clock=Stopwatch.StartNew();
            double next=0,nextPreview=0,interval=1000d/plan.Fps;
            do{
                if(!Desktop.Screens.Contains(box))throw new InvalidOperationException(Tr("녹화 중 모니터 배치가 바뀌었습니다."));
                var crop=overlay?.Source??box;
                bool hide=plan.Blank?.Invoke()==true;
                if(hide){
                    if(!covered)protection?.Reset();
                    graphics.Clear(Drawing.Color.Black);
                }else if(protection!=null){
                    CaptureFrame(protection.Input,box,box);
                    protection.Paint(graphics,box,crop,clock.Elapsed.TotalMilliseconds);
                }else CaptureFrame(graphics,box,crop);
                if(plan.Pointer&&overlay?.Simulated!=true)DrawCursor(graphics,box,crop);
                if(plan.MosaicFixed&&plan.FixedMasks is {Length:>0} locked){
                    graphics.Flush();MosaicPaint.Fixed(bitmap,box,crop,locked,plan.AutoMasks?.Block??14);
                }else Blackout(graphics,box,crop,plan.FixedMasks);
                if(camera!=null&&!camera.Lost)camera.Paint(graphics,plan.Camera!,box.Width,box.Height);
                if(hide||plan.Blank?.Invoke()==true)graphics.Clear(Drawing.Color.Black);
                covered=hide;
                graphics.Flush();
                if(plan.Monitor!=null&&clock.Elapsed.TotalMilliseconds>=nextPreview){
                    plan.Monitor(MonitorFrame(bitmap));nextPreview=clock.Elapsed.TotalMilliseconds+95;
                }
                var bits=bitmap.LockBits(new DRect(0,0,box.Width,box.Height),Imaging.ImageLockMode.ReadOnly,Imaging.PixelFormat.Format32bppRgb);
                try{stream.Write(new ReadOnlySpan<byte>((void*)bits.Scan0,checked(bits.Stride*box.Height)));}
                finally{bitmap.UnlockBits(bits);}
                next+=interval;
                double pause=next-clock.Elapsed.TotalMilliseconds;
                if(pause>0)stop.WaitHandle.WaitOne((int)Ceiling(pause));
                else if(pause < -interval*2)next=clock.Elapsed.TotalMilliseconds;
            }while(!stop.IsCancellationRequested);
        }
    }
}
