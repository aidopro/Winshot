namespace Winshot;

// The preview decodes just the visible part of the clip. Keep a bounded queue
// (four 32 ms PCM buffers) so pause, loop and source changes cut audio quickly.
internal static class StudioAudio {
    [StructLayout(LayoutKind.Sequential,Pack=2)]struct Format {
        public ushort audio,channels;public uint rate,bytes;public ushort align,bits,extra;
    }
    [StructLayout(LayoutKind.Sequential)]struct Header {
        public nint data;public uint length,recorded;public nuint user;public uint flags,loops;public nint next;public nuint reserved;
    }
    [DllImport("winmm.dll")]static extern int waveOutOpen(out nint handle,uint device,ref Format format,nint callback,nint state,uint flags);
    [DllImport("winmm.dll")]static extern int waveOutReset(nint handle);
    [DllImport("winmm.dll")]static extern int waveOutClose(nint handle);
    [DllImport("winmm.dll")]static extern int waveOutPrepareHeader(nint handle,nint hdr,int size);
    [DllImport("winmm.dll")]static extern int waveOutWrite(nint handle,nint hdr,int size);
    [DllImport("winmm.dll")]static extern int waveOutUnprepareHeader(nint handle,nint hdr,int size);
    const int Chunk=48*4*32;
    static readonly int H=Marshal.SizeOf<Header>();
    static readonly int Flags=(int)Marshal.OffsetOf<Header>(nameof(Header.flags));
    static bool Pending(nint hdr)=>(Marshal.ReadInt32(hdr,Flags)&16)!=0;
    static void Ensure(int code){if(code!=0)throw new IOException(Trf("소리 출력 장치를 사용할 수 없습니다. ({0})",code));}
    internal static async Task<int> Stream(EditClip clip,double seconds,Task firstFrame,CancellationToken ct){
        var format=new Format{audio=1,channels=2,rate=48000,bytes=192000,align=4,bits=16};
        using var audio=Media.Run(["-nostdin","-ss",Media.Num(clip.Start),"-t",Media.Num(clip.End-clip.Start),
            "-protocol_whitelist","file,pipe","-i",clip.Source.Path,"-map","0:a:0","-vn","-sn","-af",
            $"atempo={Media.Num(clip.Rate)},volume={Media.Num(clip.Volume)},atrim=duration={Media.Num(seconds)}",
            "-ar","48000","-ac","2","-f","s16le","pipe:1"],true);
        void Stop(){try{if(!audio.HasExited)audio.Kill();}catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}}
        using var reg=ct.Register(Stop);
        var task=audio.StandardError.ReadToEndAsync();
        nint output=0;
        nint[] queue=new nint[4];
        int count=0;
        try{
            ct.ThrowIfCancellationRequested();
            Ensure(waveOutOpen(out output,uint.MaxValue,ref format,0,0,0));
            var bytes=new byte[Chunk];
            var input=audio.StandardOutput.BaseStream;
            for(int i=0;i<queue.Length;i++){
                nint ptr=queue[i]=Marshal.AllocHGlobal(H+Chunk);
                Marshal.StructureToPtr(new Header{data=ptr+H,length=Chunk},ptr,false);
                Ensure(waveOutPrepareHeader(output,ptr,H));
            }
            while(true){
                int n=await input.ReadAtLeastAsync(bytes,Chunk,false,ct).ConfigureAwait(false);
                if(n<4)break;
                if(count==0)await firstFrame.WaitAsync(ct).ConfigureAwait(false);
                nint hdr=queue[count%queue.Length];
                while(Pending(hdr))await Task.Delay(5,ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                Marshal.Copy(bytes,0,hdr+H,n);
                Marshal.WriteInt32(hdr,IntPtr.Size,n-n%4);
                Ensure(waveOutWrite(output,hdr,H));count++;
            }
            await audio.WaitForExitAsync(ct).ConfigureAwait(false);
            if(audio.ExitCode!=0)throw new IOException(Tr("미리보기 소리를 읽지 못했습니다. ")+await task.ConfigureAwait(false));
            while(queue.Any(Pending))await Task.Delay(6,ct).ConfigureAwait(false);
            return count;
        }finally{
            Stop();
            if(output!=0){
                waveOutReset(output);
                foreach(nint p in queue)if(p!=0){
                    int state=waveOutUnprepareHeader(output,p,H);
                    // Do not release memory if a nonconforming device still owns the header.
                    if(state!=33)Marshal.FreeHGlobal(p);
                }
                waveOutClose(output);
            }
        }
    }
}
