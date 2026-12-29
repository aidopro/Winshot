namespace Winshot;

// The Windows SDK Windows.AI.MachineLearning.h ABI. The model and the image remain local.
// Feature names are read from ONNX via the WinML model descriptors.
internal static unsafe partial class LocalOcr {
    static float[] EvaluateCutout(float[] input){
        string modelPath=Path.Combine(AppContext.BaseDirectory,"u2netp.onnx");
        if(!File.Exists(modelPath))throw new IOException(Tr("AI 모델을 찾지 못했습니다. 압축을 모두 풀고 u2netp.onnx가 실행 파일 옆에 있는지 확인하세요."));
        using var file=File.OpenRead(modelPath);
        if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file))!="309C8469258DDA742793DCE0EBEA8E6DD393174F89934733ECC8B14C76F4DDD8")
            throw new IOException(Tr("AI 모델 파일이 손상되었습니다. 원래 패키지에서 복원하세요."));
        OK(RoInitialize(1));
        nint path=0,key=0,outKey=0;
        try{
            const string root="Windows.AI.MachineLearning.";
            using var models=Factory(root+"LearningModel","e3b977e8-6952-4e47-8ef4-1f7f07897c6d");
            path=H(modelPath);using var model=models.Call(8,path);
            using var inputs=model.Get(12);using var outputs=model.Get(13);
            using var x=inputs.Get(6,0);using var y=outputs.Get(6,0);
            key=H(x.String(6));outKey=H(y.String(6));
            using var sessions=Factory(root+"LearningModelSession","0f6b881d-1c9b-47b6-bfe0-f1cf62a67579");
            using var session=sessions.Call(6,model.P);
            using var bindings=Factory(root+"LearningModelBinding","c95f7a7a-e788-475e-8917-23aa381faf0b");
            using var binding=bindings.Call(6,session.P);
            using var floats=Factory(root+"TensorFloat","24610bc1-5e44-5713-b281-8f4ad4d555e8");
            long* dimensions=stackalloc long[4]{1,3,320,320};nint source=0;
            fixed(float* pixels=input)
                OK(((delegate* unmanaged[Stdcall]<nint,uint,long*,uint,float*,nint*,int>)At(floats.P,6))(floats.P,4,dimensions,(uint)input.Length,pixels,&source));
            using var tensor=new Ref(source);
            OK(((delegate* unmanaged[Stdcall]<nint,nint,nint,int>)At(binding.P,6))(binding.P,key,tensor.P));
            nint raw=0;
            OK(((delegate* unmanaged[Stdcall]<nint,nint,nint,nint*,int>)At(session.P,11))(session.P,binding.P,0,&raw));
            using var result=new Ref(raw);
            OK(result.Int(7));
            using var map=result.Get(9);using var value=map.Call(6,outKey);
            using var output=value.Query("f2282d82-aa02-42c8-a0c8-df1efc9676e1");
            using var view=output.Get(6);
            if(view.Int(7)!=320*320)throw new InvalidOperationException(Tr("AI 모델의 출력 크기가 다릅니다."));
            float[] scores=new float[320*320];uint count=0;
            fixed(float* p=scores)
                OK(((delegate* unmanaged[Stdcall]<nint,uint,uint,float*,uint*,int>)At(view.P,9))(view.P,0,(uint)scores.Length,p,&count));
            if(count!=scores.Length)throw new InvalidOperationException(Tr("피사체 데이터를 다 읽지 못했습니다."));
            return scores;
        }finally{
            WindowsDeleteString(path);WindowsDeleteString(key);WindowsDeleteString(outKey);RoUninitialize();
        }
    }
    internal static Task<BitmapSource> Segment(BitmapSource image){
        const int side=320;
        var resized=Pixels.Render(side,side,dc=>dc.DrawImage(image,new Rect(0,0,side,side)));
        var bytes=Pixels.Read(resized);
        return Task.Run(()=>{
            float[] input=new float[side*side*3];
            float[] mean=[.485f,.456f,.406f],sd=[.229f,.224f,.225f];
            int peak=1;
            for(int i=0;i<bytes.Length;i+=4)peak=Max(peak,Max(bytes[i],Max(bytes[i+1],bytes[i+2])));
            for(int i=0;i<side*side;i++)for(int c=0;c<3;c++)
                input[i+c*side*side]=(bytes[i*4+2-c]/(float)peak-mean[c])/sd[c];
            var values=EvaluateCutout(input);
            var lo=values.Min();var hi=values.Max();
            if(!float.IsFinite(lo+hi)||hi-lo<.01)throw new InvalidOperationException(Tr("피사체를 구분하기 어렵습니다. 대상을 더 크게 선택해 주세요."));
            var gray=values.Select(v=>(byte)Clamp(Round(255*(v-lo)/(hi-lo)),0,255)).ToArray();
            var mask=BitmapSource.Create(side,side,96,96,PixelFormats.Gray8,null,gray,side);
            mask.Freeze();return mask;
        });
    }
    internal static BitmapSource ApplyMask(BitmapSource image,BitmapSource mask,double boundary,double feather,byte[]? brush=null){
        int w=image.PixelWidth,h=image.PixelHeight;
        var a=new byte[w*h];
        var full=new TransformedBitmap(mask,new ScaleTransform((double)w/mask.PixelWidth,(double)h/mask.PixelHeight));
        full.CopyPixels(a,w,0);
        var pixels=Pixels.Read(image);
        double lower=boundary-feather*.5;
        var lut=new float[256];
        for(int j=0;j<256;j++){
            var n=Clamp((j/255d-lower)/Max(.001,feather),0,1);
            lut[j]=(float)(n*n*(3-2*n));
        }
        for(int i=0;i<a.Length;i++){
            float opacity=lut[a[i]];
            if(brush!=null){
                var code=brush[(int)((long)(i/w)*512/h)*512+(int)((long)(i%w)*512/w)];
                if(code==1)opacity=0;else if(code==2)opacity=1;
            }
            int k=i*4;
            pixels[k+3]=(byte)Round(pixels[k+3]*opacity);
            if(pixels[k+3]==0)pixels[k]=pixels[k+1]=pixels[k+2]=0;
        }
        return Pixels.From(pixels,w,h);
    }
}
