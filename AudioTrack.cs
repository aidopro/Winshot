namespace Winshot;

// Windows Core Audio, shared mode. The user opts into each device for every recording.
// No active device or audio data is accessed until a recording has been started.
sealed unsafe class AudioTrack {
    [DllImport("ole32.dll")] static extern int CoInitializeEx(nint p,uint co);
    [DllImport("ole32.dll")] static extern void CoUninitialize();
    [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid cls,nint outer,uint context,ref Guid iid,out nint obj);
    static nint Fn(nint o,int n)=>o==0?throw new InvalidOperationException(Tr("오디오 장치가 없습니다.")):(*(nint**)o)[n];
    static void OK(int code){if(code<0)Marshal.ThrowExceptionForHR(code);}
    readonly bool system;
    readonly TaskCompletionSource ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly CancellationTokenSource cancel=new();
    public string FilePath {get;}
    public int SampleRate {get;private set;}
    public int Channels {get;private set;}
    public string Format {get;private set;}="";
    public Task Started=>ready.Task;
    public Task Ended {get;}
    public void Stop()=>cancel.Cancel();
    public AudioTrack(string file,bool system){
        this.system=system;FilePath=file;
        Ended=Task.Run(()=>{try{Record();}catch(Exception ex){ready.TrySetException(ex);throw;}});
    }
    // Check the Windows output service without starting a capture or receiving samples.
    internal static Task CheckRenderService()=>Task.Run(()=>new AudioTrack().Record(true));
    AudioTrack(){system=true;FilePath="";Ended=Task.CompletedTask;}
    void Record(bool probe=false){
        nint enumerator=0,device=0,client=0,capture=0,fmt=0;
        OK(CoInitializeEx(0,0));bool started=false;
        try{
            var classid=new Guid("bcde0395-e52f-467c-8e3d-c4579291692e");
            var iid=new Guid("a95664d2-9614-4f35-a746-de8db63617e6");
            OK(CoCreateInstance(ref classid,0,1,ref iid,out enumerator));
            OK(((delegate* unmanaged[Stdcall]<nint,int,int,nint*,int>)Fn(enumerator,4))(enumerator,system?0:1,0,&device));
            var cid=new Guid("1cb9ad4c-dbfa-4c32-b178-c2f568a703b2");
            OK(((delegate* unmanaged[Stdcall]<nint,Guid*,int,nint,nint*,int>)Fn(device,3))(device,&cid,23,0,&client));
            OK(((delegate* unmanaged[Stdcall]<nint,nint*,int>)Fn(client,8))(client,&fmt));
            var tag=(ushort)Marshal.ReadInt16(fmt);Channels=Marshal.ReadInt16(fmt,2);SampleRate=Marshal.ReadInt32(fmt,4);
            int frame=Marshal.ReadInt16(fmt,12);int bits=Marshal.ReadInt16(fmt,14);
            if(tag==0xfffe&&Marshal.ReadInt16(fmt,16)>=22)tag=(ushort)Marshal.ReadInt16(fmt,24);
            if(Channels<1||Channels>16||SampleRate<8000||SampleRate>384000||frame!=Channels*bits/8)throw new InvalidOperationException(Tr("이 오디오 장치의 형식을 지원하지 않습니다."));
            Format=(tag,bits) switch{(3,32)=>"f32le",(1,16)=>"s16le",(1,24)=>"s24le",(1,32)=>"s32le",_=>throw new InvalidOperationException(Tr("지원하는 오디오 형식은 PCM과 Float입니다."))};
            OK(((delegate* unmanaged[Stdcall]<nint,int,uint,long,long,nint,nint,int>)Fn(client,3))(client,0,system?0x20000u:0u,2000000,0,fmt,0));
            var service=new Guid("c8adbd64-e71e-48a0-a4de-185c395cd317");
            // IAudioClient::GetService follows SetEventHandle (slot 13) in audioclient.h.
            OK(((delegate* unmanaged[Stdcall]<nint,Guid*,nint*,int>)Fn(client,14))(client,&service,&capture));
            if(capture==0)throw new InvalidOperationException(Tr("Windows 오디오 서비스를 열 수 없습니다."));
            if(probe)return;
            using var output=new FileStream(FilePath,FileMode.CreateNew,FileAccess.Write,FileShare.Read);
            byte[] zero=new byte[65536];
            void Fill(long target) {
                long bytes=Max(0,target*frame-output.Position);
                while(bytes>0){int n=(int)Min(bytes,zero.Length);output.Write(zero,0,n);bytes-=n;}
            }
            OK(((delegate* unmanaged[Stdcall]<nint,int>)Fn(client,10))(client));started=true;
            var clock=Stopwatch.StartNew();ready.SetResult();
            while(!cancel.IsCancellationRequested){
                uint available=0;
                OK(((delegate* unmanaged[Stdcall]<nint,uint*,int>)Fn(capture,5))(capture,&available));
                if(available==0){Thread.Sleep(8);continue;}
                nint data=0;uint frames=0,flags=0;
                OK(((delegate* unmanaged[Stdcall]<nint,nint*,uint*,uint*,nint,nint,int>)Fn(capture,3))(capture,&data,&frames,&flags,0,0));
                try{
                    long position=(long)(clock.Elapsed.TotalSeconds*SampleRate)-frames;
                    if(position-output.Position/frame>SampleRate/8)Fill(position);
                    if((flags&2)!=0||data==0)Fill(output.Position/frame+frames);
                    else output.Write(new ReadOnlySpan<byte>((void*)data,checked((int)frames*frame)));
                }finally{OK(((delegate* unmanaged[Stdcall]<nint,uint,int>)Fn(capture,4))(capture,frames));}
            }
            Fill((long)(clock.Elapsed.TotalSeconds*SampleRate));
        }finally{
            if(started)((delegate* unmanaged[Stdcall]<nint,int>)Fn(client,11))(client);
            if(fmt!=0)Marshal.FreeCoTaskMem(fmt);
            foreach(var p in new[]{capture,client,device,enumerator})if(p!=0)Marshal.Release(p);
            CoUninitialize();
        }
    }
}
