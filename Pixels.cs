namespace Winshot;
static class Pixels {
    internal static Rect Extent(BitmapSource b)=>new(0,0,b.PixelWidth,b.PixelHeight);
    internal static Rect Outer(Rect r)=>new(new Point(Floor(r.Left),Floor(r.Top)),new Point(Ceiling(r.Right),Ceiling(r.Bottom)));
    internal static Int32Rect CropRect(BitmapSource b,Rect rect) {
        if(rect.IsEmpty)throw new InvalidOperationException(Tr("영역을 먼저 선택하세요."));
        int x=Clamp((int)Floor(rect.X),0,b.PixelWidth-1),y=Clamp((int)Floor(rect.Y),0,b.PixelHeight-1);
        return new(x,y,Clamp((int)Ceiling(rect.Right)-x,1,b.PixelWidth-x),Clamp((int)Ceiling(rect.Bottom)-y,1,b.PixelHeight-y));
    }
    public static BitmapSource Crop(BitmapSource b,Int32Rect rect){var src=new CroppedBitmap(b,rect);src.Freeze();return src;}
    public static BitmapSource Detach(BitmapSource b,Int32Rect rect){
        if(rect.Width==b.PixelWidth&&rect.Height==b.PixelHeight)return b;
        // Preserve the original pixel format, including premultiplied alpha at antialiased edges.
        int stride=(rect.Width*b.Format.BitsPerPixel+7)/8;
        var data=new byte[checked(stride*rect.Height)];
        b.CopyPixels(rect,data,stride,0);
        var copy=BitmapSource.Create(rect.Width,rect.Height,96,96,b.Format,b.Palette,data,stride);
        copy.Freeze();return copy;
    }
    public static void Check(int w,int h){
        if(w<1||h<1||w>32000||h>32000||(long)w*h>56000000)throw new InvalidOperationException(Tr("이미지 크기는 한 변 32,000픽셀, 전체 5,600만 픽셀까지 지원합니다."));
    }
    public static BitmapSource Render(int width,int height,Action<DrawingContext> render){
        Check(width,height);
        var dv=new DrawingVisual();
        using(var dc=dv.RenderOpen())render(dc);
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bmp.Render(dv);bmp.Freeze();return bmp;
    }
    public static byte[] Read(BitmapSource b,Int32Rect? area=null){
        if(b.Format!=PixelFormats.Bgra32)b=new FormatConvertedBitmap(b,PixelFormats.Bgra32,null,0);
        var r=area??new Int32Rect(0,0,b.PixelWidth,b.PixelHeight);
        var bytes=new byte[checked(r.Width*r.Height*4)];b.CopyPixels(r,bytes,r.Width*4,0);return bytes;
    }
    public static BitmapSource From(byte[] bytes,int w,int h){
        Check(w,h);var bm=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,bytes,w*4);bm.Freeze();return bm;
    }
    public static Color Pick(BitmapSource b,Point p){
        var ar=Read(b,new(Clamp((int)p.X,0,b.PixelWidth-1),Clamp((int)p.Y,0,b.PixelHeight-1),1,1));
        return Color.FromRgb(ar[2],ar[1],ar[0]);
    }
    public static BitmapSource Filter(BitmapSource b,Int32Rect area,int block,bool blur){
        int w=area.Width,h=area.Height;
        var d=Read(b,area);
        if(blur) {
            var t=new byte[d.Length];
            void BoxBlur(byte[] s,byte[] dest,int x,int y,int dx,int dy){
                int k=Clamp(block,3,48);
                for(int row=0;row<y;row++)for(int ch=0;ch<4;ch++){
                    int p=row*dy+ch,sum=0;
                    for(int j=-k;j<=k;j++)sum+=s[p+Clamp(j,0,x-1)*dx];
                    for(int i=0;i<x;i++){
                        dest[p+i*dx]=(byte)(sum/(2*k+1));
                        sum+=s[p+Min(x-1,i+k+1)*dx]-s[p+Max(0,i-k)*dx];
                    }
                }
            }
            for(int pass=0;pass<2;pass++){BoxBlur(d,t,w,h,4,w*4);BoxBlur(t,d,h,w,w*4,4);}
        } else{
            for(int y=0;y<h;y+=block)for(int x=0;x<w;x+=block){
                int ey=Min(h,y+block),ex=Min(w,x+block),n=(ey-y)*(ex-x),r=0,g=0,blue=0;
                for(int j=y;j<ey;j++)for(int i=x;i<ex;i++){int o=4*(w*j+i);blue+=d[o];g+=d[o+1];r+=d[o+2];}
                for(int j=y;j<ey;j++)for(int i=x;i<ex;i++){int o=4*(w*j+i);d[o]=(byte)(blue/n);d[o+1]=(byte)(g/n);d[o+2]=(byte)(r/n);d[o+3]=255;}
            }
        }
        return From(d,w,h);
    }
    public static BitmapSource Adjust(BitmapSource b,int mode) {
        var d=Read(b);for(int i=0;i<d.Length;i+=4){
            var v=(byte)(.114*d[i]+.587*d[i+1]+.299*d[i+2]);
            for(int j=0;j<3;j++)d[i+j]=(byte)(mode==0?255-d[i+j]:mode==1?v:Clamp(d[i+j]+(mode==2?24:-24),0,255));
        }return From(d,b.PixelWidth,b.PixelHeight);
    }
    public static readonly (string name,string a,string b,string c)[] Styles=[
        ("원본","","",""),("새벽 바다","#185DF5","#46C4E9","#98E4C3"),("노을","#FFBD65","#FA7088","#9158F2"),("라일락","#719BFE","#B6AEFF","#FBD0F6"),
        ("여수 밤바다","#05152E","#234279","#287B9B"),("숲","#174744","#289982","#B6EACB"),("종이","#FAFAFA","#EFF1F4","#E3E7ED"),("흑연","#17191C","#343539","#191C22"),
        ("산호","#F25356","#FE9975","#FFCEA6"),("유채","#FFE36E","#FFBC38","#F17A29"),("수평선","#AFEDFD","#FEEAD7","#FE9983"),
        ("구름","#D1EAF8","#ECF1FD","#E5D8FA"),("박하","#C2FFDC","#95EBD9","#81D2F1"),("방울꽃","#BCB5EF","#F5D4ED","#FFECB7"),
        ("새싹","#E7F8AD","#B8F2A3","#54C1A9"),("은빛","#929EAE","#E4E9EF","#B9C9D5"),("모래","#FEF0CF","#F3D9B2","#DBAB83"),
        ("균일한 흰색","#FFFFFF","#FFFFFF","#FFFFFF"),("균일한 검정","#000000","#000000","#000000"),("감청","#002974","#3761CA","#9DCDFF"),
        ("청록","#0B5363","#009894","#37E7BA"),("파도","#163EBA","#0BBCE1","#EDD5AB"),("석류","#421733","#A72853","#F65A6E"),
        ("오로라","#12284A","#0C8268","#7FC87C"),("자수정","#250B4C","#753EE0","#DF84FC"),("달빛","#192040","#5C648E","#C39BCD"),
        ("정원","#143A36","#507C5A","#D6C984"),("커피","#442D29","#826358","#E8C7AA"),("별빛","#090F29","#1E3050","#816B86"),
        ("잉크","#0E0D15","#202635","#514875"),("벚꽃","#FADAD7","#F7B0C4","#DE87AE")];
    public static Brush Background(int idx) {
        var s=Styles[idx];return new LinearGradientBrush(new GradientStopCollection{new(C(s.a),0),new(C(s.b),.54),new(C(s.c),1)},36);
    }
    public static BitmapSource Frame(BitmapSource b,int style,int pad,int corner=18,bool shadow=true,bool title=false,double k=1,BitmapSource? backdrop=null){
        if(style==0)return b;
        int bar=title?Max(1,(int)Round(34*k)):0;
        return Render(b.PixelWidth+2*pad,b.PixelHeight+2*pad+bar,dc=>{
            var box=new Rect(pad,pad,b.PixelWidth,b.PixelHeight+bar);double radius=Min(corner*k,Min(box.Width,box.Height)*.4);
            Brush paper=backdrop==null?Background(style):new ImageBrush(backdrop){Stretch=Stretch.UniformToFill};
            dc.DrawRectangle(paper,null,new Rect(0,0,b.PixelWidth+2*pad,b.PixelHeight+2*pad+bar));
            if(shadow)for(int i=24;i>=1;i--){var s=box;s.Offset(0,Min(10*k,pad*.32));s.Inflate(i*.85*k,i*.85*k);dc.DrawRoundedRectangle(B(Color.FromArgb((byte)(7-i/5),5,12,30)),null,s,radius+i*.6*k,radius+i*.6*k);}
            dc.PushClip(new RectangleGeometry(box,radius,radius));
            if(title){
                dc.DrawRectangle(B("#EBECF0"),null,new Rect(pad,pad,b.PixelWidth,bar));
                var colors=new[]{"#FF605C","#FFBD44","#00CA4E"};
                if(b.PixelWidth>70*k)for(int j=0;j<3;j++)dc.DrawEllipse(B(colors[j]),null,new(pad+(18+j*18)*k,pad+bar*.5),5.6*k,5.6*k);
            }
            dc.DrawImage(b,new Rect(pad,pad+bar,b.PixelWidth,b.PixelHeight));dc.Pop();
        });
    }
    public static BitmapSource Load(string path){
        using var fs=File.OpenRead(path);var b=BitmapFrame.Create(fs,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
        Check(b.PixelWidth,b.PixelHeight);return From(Read(b),b.PixelWidth,b.PixelHeight);
    }
    public static void Save(BitmapSource b,string path){
        string ext=Path.GetExtension(path).ToLowerInvariant();
        var tmp=path+".winshot."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            if(ext is ".webp" or ".avif") {
                var args=new List<string>{"-f","rawvideo","-pixel_format","bgra","-video_size",$"{b.PixelWidth}x{b.PixelHeight}","-i","pipe:0","-frames:v","1","-an"};
                if(ext==".webp")args.AddRange(["-c:v","libwebp","-lossless","1","-f","webp"]);
                else args.AddRange(["-c:v","libaom-av1","-cpu-used","7","-crf","24","-still-picture","1","-pix_fmt","yuv444p","-f","avif"]);
                args.Add(tmp);
                using var proc=Media.Run(args);var error=proc.StandardError.ReadToEndAsync();
                var stream=proc.StandardInput.BaseStream;
                try{stream.Write(Read(b));}finally{stream.Dispose();}
                if(!proc.WaitForExit(60000)){proc.Kill();throw new TimeoutException(Tr("인코딩 시간이 초과됐습니다."));}
                if(proc.ExitCode!=0)throw new IOException(Tr("이 형식으로 변환할 수 없습니다. ")+error.GetAwaiter().GetResult());
            }else{
                BitmapEncoder encoder=ext switch{
                    ".jpg" or ".jpeg"=>new JpegBitmapEncoder{QualityLevel=94},".bmp"=>new BmpBitmapEncoder(),".tif" or ".tiff"=>new TiffBitmapEncoder(),
                    ".png"=>new PngBitmapEncoder(),_=>throw new IOException(Tr("저장 창의 파일 형식에 맞는 확장자를 선택해 주세요."))};
                encoder.Frames.Add(BitmapFrame.Create(b));
                using var stream=File.Open(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None);encoder.Save(stream);
            }
            File.Move(tmp,path,true);
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public static bool SaveAs(Window owner,BitmapSource bitmap){
        var dlg=new Microsoft.Win32.SaveFileDialog{FileName="Winshot_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"),DefaultExt=".png",Filter=Tr("PNG 이미지|*.png|JPEG 이미지|*.jpg|BMP 이미지|*.bmp|TIFF 이미지|*.tif")};
        if(Media.Available)dlg.Filter+=Tr("|WebP 이미지|*.webp|AVIF 이미지|*.avif");
        if(dlg.ShowDialog(owner)!=true)return false;
        Save(bitmap,dlg.FileName);return true;
    }
    public static void Copy(BitmapSource bitmap){
        var data=new DataObject();data.SetImage(bitmap);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream=new MemoryStream();png.Save(stream);stream.Position=0;data.SetData("PNG",stream);
        Clipboard.SetDataObject(data,true);
    }
}

static class Desktop {
    [StructLayout(LayoutKind.Sequential)]internal struct NativeRect{public int L,T,R,B;}
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint h,nint insert,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool RegisterHotKey(nint h,int id,uint mods,uint code);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint h,int id);
    [DllImport("user32.dll")] internal static extern bool SetWindowDisplayAffinity(nint h,uint affinity);
    [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(nint context);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb,nint arg);
    delegate bool EnumProc(nint h,nint arg);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint h,int attr,out NativeRect r,int size);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int DwmCloaked(nint h,int attr,out int state,int size);
    public static DRect Screens=>new(GetSystemMetrics(76),GetSystemMetrics(77),GetSystemMetrics(78),GetSystemMetrics(79));
    public static List<Rect> Windows(DRect desktop){
        var list=new List<Rect>(); EnumWindows((h,_)=>{
            if(!IsWindowVisible(h)||IsIconic(h)||(DwmCloaked(h,14,out int cloak,4)==0&&cloak!=0))return true;
            if(DwmGetWindowAttribute(h,9,out var r,16)!=0||r.R-r.L<50||r.B-r.T<36)return true;
            var a=Rect.Intersect(new Rect(0,0,desktop.Width,desktop.Height),new Rect(r.L-desktop.X,r.T-desktop.Y,r.R-r.L,r.B-r.T));
            if(!a.IsEmpty&&a.Width>20&&a.Height>20)list.Add(a);return true;
        },0);return list;
    }
    public static BitmapSource Capture(DRect area){
        Pixels.Check(area.Width,area.Height);
        using var bitmap=new System.Drawing.Bitmap(area.Width,area.Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using(var g=System.Drawing.Graphics.FromImage(bitmap))g.CopyFromScreen(area.X,area.Y,0,0,area.Size,System.Drawing.CopyPixelOperation.SourceCopy);
        var data=bitmap.LockBits(new DRect(0,0,area.Width,area.Height),System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        try {
            var frame=BitmapSource.Create(area.Width,area.Height,96,96,PixelFormats.Bgr32,null,data.Scan0,checked(data.Stride*area.Height),data.Stride);
            frame.Freeze();return frame;
        }finally{bitmap.UnlockBits(data);}
    }
}
