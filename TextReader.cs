namespace Winshot;

internal record OcrLine(string Text, Rect Box,OcrWord[]? Words=null);
internal record Scan(string Language,List<OcrLine> Lines) {
    internal string Text => string.Join(Environment.NewLine,Lines.Select(l=>l.Text));
    internal static bool Sensitive(string text)=>PrivateData.Has(text,PrivateField.All);
}

// Stable, public Windows Runtime ABI. See windows.media.ocr.h, windows.graphics.imaging.h,
// windows.storage.streams.h, asyncinfo.h and robuffer.h in the Windows 10 SDK.
// Keep COM pointers on the same MTA thread, including every Release.
internal static unsafe partial class LocalOcr {
    [DllImport("combase.dll")] static extern int RoInitialize(int type);
    [DllImport("combase.dll")] static extern void RoUninitialize();
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(nint name,ref Guid iid,out nint instance);
    [DllImport("combase.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int WindowsCreateString(string data,int length,out nint h);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(nint h);
    [DllImport("combase.dll")] static extern nint WindowsGetStringRawBuffer(nint h,out int length);
    struct R {public float X,Y,W,H;}
    static void OK(int n) { if(n<0) Marshal.ThrowExceptionForHR(n); }
    static nint H(string s) { OK(WindowsCreateString(s,s.Length,out var p));return p; }
    static nint At(nint p,int slot) {
        if(p==0) throw new InvalidOperationException(Tr("Windows의 문자 인식 기능을 확인해 주세요."));
        return (*(nint**)p)[slot];
    }
    sealed class Ref(nint p) : IDisposable {
        public nint P {get;private set;}=p;
        public void Dispose(){if(P!=0){Marshal.Release(P);P=0;}}
        public Ref Query(string guid){ Guid id=new(guid); OK(Marshal.QueryInterface(P,ref id,out var q));return new(q);}
        public Ref Get(int slot,int? arg=null){
            nint v=0;
            if(arg==null)OK(((delegate* unmanaged[Stdcall]<nint,nint*,int>)At(P,slot))(P,&v));
            else OK(((delegate* unmanaged[Stdcall]<nint,int,nint*,int>)At(P,slot))(P,arg.Value,&v));
            return new(v);
        }
        public Ref Call(int slot,nint arg){nint v=0;OK(((delegate* unmanaged[Stdcall]<nint,nint,nint*,int>)At(P,slot))(P,arg,&v));return new(v);}
        public int Int(int slot){int i=0;OK(((delegate* unmanaged[Stdcall]<nint,int*,int>)At(P,slot))(P,&i));return i;}
        public string String(int slot){
            nint v=0;OK(((delegate* unmanaged[Stdcall]<nint,nint*,int>)At(P,slot))(P,&v));
            try { var ptr=WindowsGetStringRawBuffer(v,out var n);return Marshal.PtrToStringUni(ptr,n)??"";}
            finally{WindowsDeleteString(v);}
        }
    }
    static Ref Factory(string type,string guid){
        nint p=H(type);Guid id=new(guid);
        try{ OK(RoGetActivationFactory(p,ref id,out var v));return new(v);}
        finally{WindowsDeleteString(p);}
    }
    public static Task<Scan> Run(BitmapSource src,string lang=""){
        double ratio=Min(1,3960.0/Max(src.PixelWidth,src.PixelHeight));
        if(ratio<1)src=new TransformedBitmap(src,new ScaleTransform(ratio,ratio));
        int w=src.PixelWidth,h=src.PixelHeight;
        byte[] pixels=new byte[checked(w*h*4)];
        new FormatConvertedBitmap(src,PixelFormats.Bgra32,null,0).CopyPixels(pixels,w*4,0);
        return Task.Run(()=>Read(pixels,w,h,ratio,lang));
    }
    static Ref Engine(Ref api,string name){
        if(name=="")return api.Get(10);
        using var lf=Factory("Windows.Globalization.Language","9b0252ac-0c27-44f8-b792-9793fb66c63e");
        nint hn=H(name);
        try{using var lang=lf.Call(6,hn);return api.Call(9,lang.P);}
        finally{WindowsDeleteString(hn);}
    }
    static Ref SoftwareBitmap(byte[] pixels,int w,int h,int format){
            using var bf=Factory("Windows.Storage.Streams.Buffer","71af914d-c10f-484b-bc50-14bc623b3a27");
            using var buf=bf.Get(6,pixels.Length);
            using var access=buf.Query("905a0fef-bc53-11df-8c49-001e4fc686da");
            nint address=0;
            OK(((delegate* unmanaged[Stdcall]<nint,nint*,int>)At(access.P,3))(access.P,&address));
            Marshal.Copy(pixels,0,address,pixels.Length);
            OK(((delegate* unmanaged[Stdcall]<nint,int,int>)At(buf.P,8))(buf.P,pixels.Length));
            using var sf=Factory("Windows.Graphics.Imaging.SoftwareBitmap","df0385db-672f-4a9d-806e-c2442f343e86");
            nint output=0;
            OK(((delegate* unmanaged[Stdcall]<nint,nint,int,int,int,int,nint*,int>)At(sf.P,10))(sf.P,buf.P,format,w,h,2,&output));
            return new Ref(output);
    }
    static Ref Result(Ref task){
            using var info=task.Query("00000036-0000-0000-C000-000000000046");
            long start=Environment.TickCount64;
            while(info.Int(7)==0) {
                if(Environment.TickCount64-start>25000) {
                    ((delegate* unmanaged[Stdcall]<nint,int>)At(info.P,9))(info.P);
                    throw new TimeoutException(Tr("인식 시간이 초과됐습니다. 더 작은 영역을 선택하세요."));
                }
                Thread.Sleep(18);
            }
            return task.Get(8);
    }
    // ID Windows.Media.FaceAnalysis.IFaceDetectorStatics and BitmapBounds in the Windows SDK.
    // Only rectangular bounds leave this function. No biometric identity or photo is retained.
    struct Bounds {public uint X,Y,Width,Height;}
    internal static Task<List<Rect>> Faces(BitmapSource source){
        var scale=Min(1,2560.0/Max(source.PixelWidth,source.PixelHeight));
        if(scale<1)source=new TransformedBitmap(source,new ScaleTransform(scale,scale));
        int w=source.PixelWidth,h=source.PixelHeight;
        var gray=new byte[w*h];
        new FormatConvertedBitmap(source,PixelFormats.Gray8,null,0).CopyPixels(gray,w,0);
        return Task.Run(()=>{
            OK(RoInitialize(1));
            try{
                using var api=Factory("Windows.Media.FaceAnalysis.FaceDetector","bc042d67-9047-33f6-881b-6746c1b218b8");
                byte supported=0;
                OK(((delegate* unmanaged[Stdcall]<nint,byte*,int>)At(api.P,9))(api.P,&supported));
                if(supported==0)throw new NotSupportedException(Tr("이 컴퓨터에서 Windows 얼굴 감지를 사용할 수 없습니다."));
                using var create=api.Get(6);
                using var detector=Result(create);
                using var bmp=SoftwareBitmap(gray,w,h,62);
                using var detect=detector.Call(6,bmp.P);
                using var faces=Result(detect);
                var found=new List<Rect>();
                for(int i=0,n=faces.Int(7);i<n;i++){
                    using var face=faces.Get(6,i);
                    Bounds box=default;
                    OK(((delegate* unmanaged[Stdcall]<nint,Bounds*,int>)At(face.P,6))(face.P,&box));
                    found.Add(new(box.X/scale,box.Y/scale,box.Width/scale,box.Height/scale));
                }
                return found;
            }finally{RoUninitialize();}
        });
    }
    static Scan Read(byte[] pixels,int w,int h,double ratio,string lang){
        OK(RoInitialize(1));
        try {
            using var api=Factory("Windows.Media.Ocr.OcrEngine","5bffa85a-3384-3540-9940-699120d428a8");
            using var engine=Engine(api,lang);
            if(engine.P==0) throw new InvalidOperationException(Tr("이 언어의 문자 인식 팩이 없습니다. 다른 언어를 선택하거나 Windows 설정에서 언어 팩을 설치하세요."));
            using var language=engine.Get(7);
            using var bmp=SoftwareBitmap(pixels,w,h,87);
            using var task=engine.Call(6,bmp.P);
            using var result=Result(task);
            using var lines=result.Get(6);
            var scan = new Scan(language.String(6),new());
            for(int i=0,n=lines.Int(7);i<n;i++){
                using var line=lines.Get(6,i);
                using var words=line.Get(6);
                Rect union=Rect.Empty;var pieces=new List<OcrWord>();
                for(int j=0,m=words.Int(7);j<m;j++){
                    using var word=words.Get(6,j);
                    R r=default;
                    OK(((delegate* unmanaged[Stdcall]<nint,R*,int>)At(word.P,6))(word.P,&r));
                    var bounds=new Rect(r.X/ratio,r.Y/ratio,r.W/ratio,r.H/ratio);
                    union.Union(bounds);pieces.Add(new(word.String(7),bounds));
                }
                if(!union.IsEmpty)scan.Lines.Add(new(line.String(7),union,pieces.ToArray()));
            }
            return scan;
        } finally { RoUninitialize(); }
    }
}
