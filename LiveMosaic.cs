using SD=System.Drawing;
using Imaging=System.Drawing.Imaging;
namespace Winshot;

internal sealed record LiveMaskOptions(PrivateField Fields,string Language="",int Block=14,bool Faces=false,Action<int>? Report=null);

// Only the capture thread publishes frames. OCR receives a private, bounded
// snapshot, never the HDC in use. No frame, text or template is logged or saved.
internal sealed class MosaicGate(int width,int height,LiveMaskOptions options) {
    readonly int stride=width*4;
    readonly byte[] shown=new byte[checked(width*height*4)];
    byte[] checkedFrame=new byte[checked(width*height*4)],pending=new byte[checked(width*height*4)];
    DRect[] areas=[];
    Task<DRect[]>? work;
    bool valid,projected,discard;
    int lastCount=int.MinValue;
    double next;
    internal int Analyses{get;private set;}
    internal int Translations{get;private set;}
    internal bool Ready=>valid;
    internal byte[] Output=>shown;
    internal int Revision{get;private set;}
    internal int Count=>areas.Length;
    internal void Reset(){
        valid=projected=false;discard=work!=null;areas=[];next=0;
        Array.Clear(shown);Array.Clear(checkedFrame);Report(-1);
    }
    void Report(int n){if(lastCount!=n){lastCount=n;options.Report?.Invoke(n);}}
    async Task<DRect[]> Inspect(byte[] data){
        // GDI reserves the fourth byte. Treat it as opaque, including on machines
        // that return zero alpha on every screen pixel.
        var b=BitmapSource.Create(width,height,96,96,PixelFormats.Bgr32,null,data,stride);b.Freeze();
        var hits=await Privacy.Detect(b,options.Faces,options.Fields,options.Language,fast:true).ConfigureAwait(false);
        return hits.Select(d=>d.Area.Pixels(width,height)).ToArray();
    }
    void Publish(byte[] data,IReadOnlyList<DRect> hits){
        data.CopyTo(shown,0);
        foreach(var area in hits)MosaicPaint.Fill(shown,stride,area,options.Block);
        Revision++;Report(hits.Count);
    }
    static bool Textured(ReadOnlySpan<byte> pixels){
        var colors=MemoryMarshal.Cast<byte,int>(pixels);
        return colors.Length>2&&colors.IndexOfAnyExcept(colors[0])>=0;
    }
    // Find a vertical match using an informative scanline, then verify the
    // entire visible patch. No estimator based on scroll wheel units or DPI.
    int? Shift(byte[] current,DRect box){
        if(box.Width<5||box.Height<3)return null;
        int start=box.X*4,n=box.Width*4;
        bool Match(int dy){
            int first=Max(box.Top,-dy),end=Min(box.Bottom,height-dy);
            if(end-first<3)return false;
            for(int y=first;y<end;y++)
                if(!current.AsSpan((y+dy)*stride+start,n).SequenceEqual(checkedFrame.AsSpan(y*stride+start,n)))return false;
            return true;
        }
        if(Match(0))return 0;
        for(int sample=0;sample<5;sample++){
            int y=box.Top+(int)((sample switch{0=>.5,1=>.22,2=>.78,3=>.1,_=>.9})*(box.Height-1));
            var row=checkedFrame.AsSpan(y*stride+start,n);
            if(!Textured(row))continue;
            // Compare the first contrasting pixel before testing a whole row.
            var colors=MemoryMarshal.Cast<byte,int>(row);int key=colors.IndexOfAnyExcept(colors[0]);
            var pixels=MemoryMarshal.Cast<byte,int>(current.AsSpan());
            for(int d=1;d<height;d++){
                int a=y-d,z=y+d;
                if(a>=0&&pixels[a*width+box.Left+key]==colors[key]&&row.SequenceEqual(current.AsSpan(a*stride+start,n))&&Match(-d))return -d;
                if(z<height&&pixels[z*width+box.Left+key]==colors[key]&&row.SequenceEqual(current.AsSpan(z*stride+start,n))&&Match(d))return d;
            }
        }
        return null;
    }
    DRect Move(DRect b,int dy){
        b.Offset(0,dy);b.Intersect(new DRect(0,0,width,height));return b;
    }
    // Reuse a checked frame at capture speed if it only scrolled. Every row must
    // match a source row byte for byte or be a single flat color. New text,
    // changed columns and animated content always wait for their own OCR result.
    bool TryScroll(byte[] current){
        if(areas.Length==0||areas.Length>80)return false;
        int offset=0;
        foreach(var b in areas.Take(10)){
            if(Shift(current,b) is int dy&&dy!=0){offset=dy;break;}
        }
        if(offset==0)return false;
        var from=new int[height];
        for(int y=0;y<height;y++){
            var row=current.AsSpan(y*stride,stride);
            int src=y-offset;
            if(src>=0&&src<height&&row.SequenceEqual(checkedFrame.AsSpan(src*stride,stride)))from[y]=src;
            else if(row.SequenceEqual(checkedFrame.AsSpan(y*stride,stride)))from[y]=y;
            else if(!Textured(row))from[y]=-1;
            else return false;
        }
        var moved=new List<DRect>();
        foreach(var b in areas){
            void Transfer(int dy){
                var q=Move(b,dy);
                if(q.IsEmpty)return;
                int first=q.Bottom,last=q.Top;
                for(int y=q.Top;y<q.Bottom;y++)if(from[y]>=0&&from[y]==y-dy){first=Min(first,y);last=Max(last,y+1);}
                if(last>first)moved.Add(DRect.FromLTRB(q.Left,first,q.Right,last));
            }
            Transfer(offset);Transfer(0);
        }
        Publish(current,moved);Translations++;projected=true;return true;
    }
    internal void Tick(byte[] current,double now,Func<byte[],Task<DRect[]>>? reader=null){
        if(work is {IsCompleted:true} done){
            work=null;
            if(discard){discard=false;}
            else if(done.IsCompletedSuccessfully){
                var found=done.Result.ToList();
                // Carry forward a previously detected number only if every pixel
                // of it is still present. Avoid a one-frame miss at a viewport edge.
                if(valid)foreach(var b in areas.Take(80)){
                    if(Shift(pending,b) is not int dy)continue;
                    var moved=Move(b,dy);
                    if(!moved.IsEmpty&&!found.Any(x=>x.Contains(moved)||x.IntersectsWith(moved)&&SD.Rectangle.Intersect(x,moved).Width>=moved.Width*.8&&SD.Rectangle.Intersect(x,moved).Height>=moved.Height*.8))
                        found.Add(moved);
                }
                areas=found.ToArray();(checkedFrame,pending)=(pending,checkedFrame);
                Publish(checkedFrame,areas);valid=true;projected=false;Analyses++;
            }else{
                _=done.Exception;valid=false;areas=[];next=now+900;Revision++;Report(-2);
            }
        }
        if(valid&&current.AsSpan().SequenceEqual(checkedFrame)){
            if(work!=null)discard=true;
            if(projected){Publish(checkedFrame,areas);projected=false;}
            return;
        }
        if(valid&&TryScroll(current)){if(work!=null)discard=true;return;}
        if(work!=null||now<next)return;
        if(!valid)Report(-1);
        current.CopyTo(pending,0);
        byte[] snapshot=pending;
        work=Task.Run(()=>reader==null?Inspect(snapshot):reader(snapshot));
        // Observe a late failure even when the recording ends during OCR.
        _=work.ContinueWith(t=>{_=t.Exception;},TaskContinuationOptions.OnlyOnFaulted|TaskContinuationOptions.ExecuteSynchronously);
        next=now+85;
    }
}

internal static class MosaicPaint {
    internal static void Fill(Span<byte> data,int stride,DRect rect,int block){
        if(rect.Width<1||rect.Height<1)return;
        int nx=Max(1,(int)Round(rect.Width/(double)block)),ny=Max(1,(int)Round(rect.Height/(double)block));
        for(int v=0;v<ny;v++)for(int u=0;u<nx;u++){
            int l=rect.X+u*rect.Width/nx,r=rect.X+(u+1)*rect.Width/nx;
            int top=rect.Y+v*rect.Height/ny,bottom=rect.Y+(v+1)*rect.Height/ny;
            int blue=0,green=0,red=0,count=(bottom-top)*(r-l);
            for(int y=top;y<bottom;y++)for(int i=y*stride+l*4;i<y*stride+r*4;i+=4){
                blue+=data[i];green+=data[i+1];red+=data[i+2];
            }
            int color=unchecked((int)0xFF000000)|(red/count<<16)|(green/count<<8)|blue/count;
            for(int y=top;y<bottom;y++)MemoryMarshal.Cast<byte,int>(data.Slice(y*stride+l*4,(r-l)*4)).Fill(color);
        }
    }
    internal static unsafe void Fixed(SD.Bitmap screen,DRect area,DRect crop,FrameBox[] masks,int block){
        var bounds=new DRect(0,0,area.Width,area.Height);
        var bits=screen.LockBits(bounds,Imaging.ImageLockMode.ReadWrite,screen.PixelFormat);
        try{
            var span=new Span<byte>((void*)bits.Scan0,checked(bits.Stride*area.Height));
            foreach(var box in masks){
                var p=LiveZoom.Project(area,crop,box,0);p.Intersect(bounds);
                Fill(span,bits.Stride,p,block);
            }
        }finally{screen.UnlockBits(bits);}
    }
}

internal sealed class ScreenMosaic:IDisposable {
    readonly SD.Bitmap source,safe;
    readonly byte[] pixels;
    readonly MosaicGate gate;
    readonly DRect bounds;
    int revision;
    internal void Reset()=>gate.Reset();
    internal readonly SD.Graphics Input;
    internal ScreenMosaic(DRect area,LiveMaskOptions options){
        bounds=new DRect(0,0,area.Width,area.Height);
        pixels=new byte[checked(area.Width*area.Height*4)];
        gate=new(area.Width,area.Height,options);
        source=new(area.Width,area.Height,Imaging.PixelFormat.Format32bppRgb);
        safe=new(area.Width,area.Height,Imaging.PixelFormat.Format32bppRgb);
        Input=SD.Graphics.FromImage(source);
    }
    internal void Paint(SD.Graphics dest,DRect area,DRect crop,double now){
        Input.Flush();
        var read=source.LockBits(bounds,Imaging.ImageLockMode.ReadOnly,source.PixelFormat);
        try{Marshal.Copy(read.Scan0,pixels,0,pixels.Length);}finally{source.UnlockBits(read);}
        gate.Tick(pixels,now);
        if(!gate.Ready){dest.Clear(SD.Color.FromArgb(32,40,57));return;}
        if(revision!=gate.Revision){
            var write=safe.LockBits(bounds,Imaging.ImageLockMode.WriteOnly,safe.PixelFormat);
            try{Marshal.Copy(gate.Output,0,write.Scan0,pixels.Length);}finally{safe.UnlockBits(write);}
            revision=gate.Revision;
        }
        if(crop==area)dest.DrawImageUnscaled(safe,0,0);
        else{
            crop.Offset(-area.X,-area.Y);
            dest.DrawImage(safe,bounds,crop,SD.GraphicsUnit.Pixel);
        }
    }
    public void Dispose(){Input.Dispose();source.Dispose();safe.Dispose();}
}
