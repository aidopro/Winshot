using SD=System.Drawing;
namespace Winshot;
internal static partial class Check {
    [DllImport("user32.dll")]static extern nint WindowFromPoint(SD.Point pt);
    static async Task MeasurePointer(DRect box){
        var style=new LiveStyle(2,0,30);
        var pt=new SD.Point(box.X+128,box.Y+76);
        var target=WindowFromPoint(pt);
        var reference=Pixels.Pick(Desktop.Capture(box),new(25,32));
        Verify(Abs(reference.R-72)+Abs(reference.G-152)+Abs(reference.B-185)<24,"Pointer fixture obscured");
        using(var layer=new LivePointer(style,box,true)){
            layer.Step(pt.X,pt.Y,0,0);await Task.Delay(120);
            Verify(target!=0&&target==WindowFromPoint(pt),"Live pointer took input");
            var pixels=Pixels.Read(Desktop.Capture(box));
            Verify(Yellow(pixels)>60,"Live pointer absent on preview");
            layer.Step(pt.X,pt.Y,1,.05);layer.Step(pt.X,pt.Y,0,.16);
            layer.Step(pt.X,pt.Y,1,.25);layer.Step(pt.X,pt.Y,0,.33);
            layer.Step(pt.X,pt.Y,2,.4);layer.Step(pt.X,pt.Y,0,1);
            int baseline=layer.Uploads;
            for(int i=0;i<1000;i++)layer.Step(pt.X,pt.Y,0,1+i/30d);
            Verify(layer.Uploads==baseline,"Still pointer redrew");
            using var host=Process.GetCurrentProcess();
            var cpu=host.TotalProcessorTime;
            long alloc=GC.GetAllocatedBytesForCurrentThread();
            var watch=Stopwatch.StartNew();
            for(int i=0;i<300;i++)layer.Step(pt.X+(int)(Sin(i*.18)*70),pt.Y+(int)(Cos(i*.18)*25),i%45==1?1:0,41+i/30d);
            watch.Stop();
            long mem=GC.GetAllocatedBytesForCurrentThread()-alloc;
            var used=host.TotalProcessorTime-cpu;
            Verify(layer.Uploads>baseline+300,"Missing ripple frames");
            Log($"Live pointer bench: 300 motion steps, 7 clicks, {layer.Uploads-baseline} small layers, {watch.Elapsed.TotalMilliseconds/300:F3} ms/step, Winshot process CPU {used.TotalMilliseconds:F1} ms for batch, {mem/300} managed bytes per step, idle 0/1000 uploads, hit test falls through");
        }
        await Task.Delay(130);
        foreach(string mode in new[]{"baseline","live","compatible"}){
            var path=At("pointer-"+mode+".mp4");Media.Remove(path);
            using var active=mode=="baseline"?null:new LivePointer(style,box,true);
            var tick=new DispatcherTimer(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(12)};
            var clock=Stopwatch.StartNew();
            void Update(){
                double t=clock.Elapsed.TotalSeconds;
                active?.Step(pt.X+(int)(Sin(4*t)*65),pt.Y+(int)(Cos(4*t)*25),t%.9<.09?1:0,t);
            }
            tick.Tick+=(_,_)=>Update();Update();tick.Start();
            try{
                using var stop=new CancellationTokenSource(3000);
                var plan=new RecordPlan(box,path,30,false,false,Compatible:mode=="compatible",Live:active==null?null:style);
                var done=await VideoCapture.Run(plan,s=>{},stop.Token);
                tick.Stop();
                var rec=await VideoFile.Probe(path);
                var frame=await rec.Still(1.21,default);
                int yellow=Yellow(Pixels.Read(frame));
                Pixels.Save(frame,At("read-"+mode+".png"));
                Log($"Pointer overlay {mode}: {rec.Duration:F2} s, {yellow} yellow pixels, fallback={done.Compatible}, layer updates={active?.Uploads??0}");
                Verify(rec.Duration>2.2&&(mode=="baseline"?yellow<10:yellow>60),"Live recording pixels "+mode);
            }finally{tick.Stop();}
        }
        static int Yellow(byte[] pixels){
            int count=0;
            for(int k=0;k<pixels.Length;k+=4)if(pixels[k+2]>160&&pixels[k+1]>112&&pixels[k]<126)count++;
            return count;
        }
    }
    // Render the same pointer surfaces on the wholly synthetic Yeosu project.
    // No desktop, keyboard, microphone or webcam is read for this distributable clip.
    static void LiveDemo(){
        const int w=1280,h=720;
        var path=At("Winshot-LiveZoom-1.5.mp4");Media.Remove(path);
        var screens=Enumerable.Range(0,4).Select(i=>Pixels.Read(Pixels.Render(w,h,dc=>dc.DrawImage(StudioDemo.Sheet(i),new Rect(0,0,w,h))))).ToArray();
        var points=new PointerTrack(PointerTrack.Read(ClipStudio.DemoPath));
        Verify(points.Clicks.Length==3);
        using var surface=new SD.Bitmap(w,h,SD.Imaging.PixelFormat.Format32bppPArgb);
        using var canvas=SD.Graphics.FromImage(surface);
        var bounds=new DRect(-30000,-30000,w,h);
        using var layer=new LivePointer(new LiveStyle(2,0,30,2,1.3,.17),bounds,true);
        using var projected=new SD.Bitmap(w,h,SD.Imaging.PixelFormat.Format32bppPArgb);
        using var projection=SD.Graphics.FromImage(projected);
        projection.InterpolationMode=SD.Drawing2D.InterpolationMode.Bilinear;
        projection.PixelOffsetMode=SD.Drawing2D.PixelOffsetMode.Half;
        using var writer=Media.Run(["-f","rawvideo","-pix_fmt","bgra","-video_size","1280x720","-framerate","30","-i","pipe:0",
            "-an","-c:v","libx264","-crf","15","-pix_fmt","yuv420p","-movflags","+faststart",path]);
        var messages=writer.StandardError.ReadToEndAsync();
        var output=new byte[w*h*4];
        var full=new DRect(0,0,w,h);
        using(var stream=writer.StandardInput.BaseStream)for(int i=0;i<228;i++){
            double t=i/30d;var xy=points.Position(t,.52)??points.Position(7.14,0)!;
            int screen=points.Clicks.Count(dot=>dot.Time<=t);
            var start=surface.LockBits(full,SD.Imaging.ImageLockMode.WriteOnly,surface.PixelFormat);
            Marshal.Copy(screens[screen],0,start.Scan0,output.Length);surface.UnlockBits(start);
            layer.Step(-30000+(int)Round(xy.X*w),-30000+(int)Round(xy.Y*h),points.Clicks.Any(p=>p.Time<=t&&p.Time+.098>t)?1:0,t);
            canvas.TranslateTransform(30000,30000);layer.ComposeDemo(canvas);canvas.ResetTransform();canvas.Flush();
            var crop=layer.Lens!.Crop(t);crop.Offset(-bounds.Left,-bounds.Top);
            projection.DrawImage(surface,full,crop,SD.GraphicsUnit.Pixel);projection.Flush();
            var bits=projected.LockBits(full,SD.Imaging.ImageLockMode.ReadOnly,projected.PixelFormat);
            Marshal.Copy(bits.Scan0,output,0,output.Length);projected.UnlockBits(bits);
            stream.Write(output);
        }
        writer.WaitForExit();Verify(writer.ExitCode==0,messages.Result);
        var clip=VideoFile.Probe(path).GetAwaiter().GetResult();Verify(Abs(clip.Duration-7.6)<.04);
        Verify(layer.Lens!.Crop(7.56)==bounds,"Demo must return to the original framing");
        PointerDot[] notes=[new(0,0,0,5),new(0,0,0,8),new(.72,0,0,6),new(2.12,0,0,7),new(4.55,0,0,6),new(6.75,0,0,7)];
        PointerTrack.Write(path,notes.Concat(points.Dots).OrderBy(p=>p.Time).ToArray());
        var reopened=ClipStudio.RecordingPlan(clip,SceneLook.Default);
        Verify(reopened.Regions?.Length==2&&reopened.Clips[0].Moves is not {Length:>0},"Reopening should not zoom twice");
        var track=new PointerTrack(PointerTrack.Read(path));Verify(track.Baked&&track.Zoomed&&track.Clicks.Length==3);
        Pixels.Save(clip.Still(1.5,default).GetAwaiter().GetResult(),At("live-click.png"));
    }
}
