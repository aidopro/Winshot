using System.Net;
using System.Net.Sockets;
namespace Winshot;

internal static partial class Check {
    // A colored registration mark beside a fictional number gives an independent
    // measurement of the row's real position in the encoded frames.
    static BitmapSource ScrollingDocument(int y,bool alternate=false)=>Pixels.Render(960,540,dc=>{
        dc.DrawRectangle(B("#F2F5FA"),null,new Rect(0,0,960,540));
        dc.DrawRectangle(Brushes.White,null,new Rect(0,0,960,83));
        dc.DrawText(Letters("Winshot",23,B("#2263D5"),true),new(36,24));
        dc.DrawText(Letters("예약 내역     /     번호 추적 테스트",20,B("#354562"),true),new(173,26));
        dc.DrawRoundedRectangle(B("#E4F0FF"),null,new Rect(746,20,176,38),18,18);
        dc.DrawText(Letters("가상 데이터",16,B("#1255A7"),true),new(790,28));
        dc.DrawRoundedRectangle(Brushes.White,null,new Rect(34,y-55,890,147),13,13);
        dc.DrawRoundedRectangle(B("#00B083"),null,new Rect(57,y,19,42),6,6);
        dc.DrawText(Letters("전화번호",30,B("#243754"),true),new(108,y));
        dc.DrawText(Letters(alternate?"010-0000-0001":"010-0000-0000",32,B("#172538"),true),new(318,y-1));
        dc.DrawText(Letters("2026.12.29",25,B("#354562")),new(721,y+4));
    });
    static int DarkAt(byte[] data,int y,int left,int right,int limit=115){
        int n=0;
        for(int j=y-3;j<y+45;j++)for(int i=left;i<right;i++){
            int p=(j*960+i)*4;
            if(data[p+1]<limit&&data[p+2]<limit)n++;
        }
        return n;
    }
    static void MosaicTests(bool live){
        Test("Mosaic value boundaries and private number presets",()=>{
            const string phone="010-0000-0000";
            var row=new OcrLine("전화번호 "+phone+" 날짜",new Rect(10,25,610,30),
                [new("전화번호",new Rect(10,25,117,30)),new(phone,new Rect(182,25,235,30)),new("날짜",new Rect(514,25,86,30))]);
            var separate=PrivateData.Locate(new("ko",[row]),PrivateField.Numbers);
            Verify(separate.Count==1&&separate[0].Bounds==row.Words![1].Box,"Label selected");
            var joined=new OcrLine("전화번호:"+phone,new Rect(0,0,360,31),[new("전화번호:"+phone,new Rect(0,0,360,31))]);
            var match=PrivateData.Locate(new("ko",[joined]),PrivateField.Numbers).Single();
            Verify(match.Bounds.Left is >110 and <154&&match.Bounds.Right>=359,"Joined label not trimmed");
            Verify(!PrivateData.Has("생년월일 2000.01.01",PrivateField.Numbers)&&!PrivateData.Has("신청일 2026-12-29",PrivateField.Numbers));
            var f=ScrollingDocument(309);var gate=new MosaicGate(960,540,new(PrivateField.Numbers,"ko"));
            var data=Pixels.Read(f);var clock=Stopwatch.StartNew();
            gate.Tick(data,0);
            Verify(!gate.Ready,"First unscanned frame published");
            while(!gate.Ready&&clock.ElapsedMilliseconds<6000){Thread.Sleep(8);gate.Tick(data,clock.Elapsed.TotalMilliseconds);}
            Verify(gate.Ready&&gate.Count==1,"Expected a single number");
            Log("Track test · first Windows OCR result "+clock.ElapsedMilliseconds+" ms");
            foreach(int y in new[]{309,287,266,241,199,154,145,189,215,274,355,398,310,309}){
                var next=Pixels.Read(ScrollingDocument(y));gate.Tick(next,clock.Elapsed.TotalMilliseconds);
                Verify(DarkAt(gate.Output,y,309,583)==0,"Uncovered phone pixels at "+y);
                Verify(DarkAt(gate.Output,y,100,265)==DarkAt(next,y,100,265)&&DarkAt(gate.Output,y,100,265)>200,"Label changed");
                Verify(DarkAt(gate.Output,y,711,904)==DarkAt(next,y,711,904),"Date changed");
                if(y==199)Pixels.Save(Pixels.From(gate.Output,960,540),At("tracked-phone.png"));
            }
            Verify(gate.Translations>=12,"Scroll path did not use previous verified frame");
            Log("Track test · exact vertical shifts "+gate.Translations+" with "+gate.Analyses+" complete OCR pass");
        });
        Test("Scroll tracking holds the last inspected frame until new text is checked and fails closed",()=>{
            var source=Pixels.Read(ScrollingDocument(278));
            var gate=new MosaicGate(960,540,new(PrivateField.Phone,"ko"));
            var initial=new TaskCompletionSource<DRect[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var replacement=new TaskCompletionSource<DRect[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            gate.Tick(source,0,_=>initial.Task);
            initial.SetResult([new DRect(315,275,262,48)]);
            for(int i=0;i<120&&!gate.Ready;i++){Thread.Sleep(4);gate.Tick(source,50,_=>initial.Task);}
            Verify(gate.Ready,"Initial gate");
            var prior=gate.Output.ToArray();var next=Pixels.Read(ScrollingDocument(188,true));
            for(int i=0;i<5;i++)gate.Tick(next,170+i*40,_=>replacement.Task);
            Verify(gate.Output.SequenceEqual(prior)&&gate.Ready,"Unverified change was released");
            replacement.SetException(new IOException("Test OCR failure"));
            for(int i=0;i<120&&gate.Ready;i++){Thread.Sleep(3);gate.Tick(next,410,_=>replacement.Task);}
            Verify(!gate.Ready,"OCR failure did not close gate");
            for(int i=0;i<120&&!gate.Ready;i++){Thread.Sleep(3);gate.Tick(next,1450,_=>Task.FromResult(new[]{new DRect(315,185,262,48)}));}
            Verify(gate.Ready&&gate.Analyses==2&&gate.Count==1&&!next.SequenceEqual(gate.Output),"No recovery");
            // Two complete dark mosaic tiles may be darker than gray text.
            // Verify each rendered channel against the mean of the original
            // pixels, including the narrower tiles at the right edge.
            int verified=0;
            for(int by=185;by<233;by+=16)for(int u=0;u<19;u++){
                int l=315+262*u/19,r=315+262*(u+1)/19;
                for(int c=0;c<3;c++){
                    int sum=0;
                    for(int y=by;y<by+16;y++)for(int x=l;x<r;x++)sum+=next[(y*960+x)*4+c];
                    int avg=sum/((r-l)*16);
                    for(int y=by;y<by+16;y++)for(int x=l;x<r;x++)Verify(gate.Output[(y*960+x)*4+c]==avg,"Incorrect mosaic after recovery");
                }
                verified++;
            }
            Log($"Track test · retry after OCR failure verified {verified} complete tiles");
            gate.Reset();
            Verify(!gate.Ready,"Old frame available after emergency cover");
        });
        if(!live)return;
        Test("Scroll tracking in an MP4 and a local broadcast using the same live mosaic",()=>{
            var pump=new DispatcherFrame();Exception? failure=null;
            async void Start(){
                try{await CheckScrollingStream();}catch(Exception e){failure=e;}finally{pump.Continue=false;}
            }
            Dispatcher.CurrentDispatcher.BeginInvoke(Start);Dispatcher.PushFrame(pump);
            if(failure!=null)throw failure;
        });
    }
    static async Task CheckScrollingStream(){
        var image=new Image{Source=ScrollingDocument(372),Stretch=Stretch.Fill};
        var window=new Window{Title="Winshot scroll check",Width=960,Height=540,Content=image,WindowStyle=WindowStyle.None,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Topmost=true};
        try{
            window.Show();await Task.Delay(360);
            var origin=window.PointToScreen(new Point(0,0));var far=window.PointToScreen(new Point(960,540));
            var area=DRect.FromLTRB((int)origin.X,(int)origin.Y,(int)far.X,(int)far.Y);
            Verify(Desktop.Screens.Contains(area),"Test surface outside display");
            var reference=Desktop.Capture(area);
            Verify(DarkAt(Pixels.Read(new TransformedBitmap(reference,new ScaleTransform(960d/area.Width,540d/area.Height))),372,309,583)>450,"Generated screen chart unavailable");
            int port;using(var socket=new UdpClient(new IPEndPoint(IPAddress.Loopback,0)))port=((IPEndPoint)socket.Client.LocalEndPoint!).Port;
            var copy=At("scroll-received.ts");var file=At("scroll-mosaic.mp4");
            Media.Remove(copy);Media.Remove(file);
            using var receiver=Media.Run(["-nostdin","-probesize","300000","-analyzeduration","340000","-f","mpegts","-i",LiveRelay.Input(port),
                "-map","0:v:0","-an","-c:v","copy","-t","4.5","-f","mpegts",copy]);
            using var limit=new CancellationTokenSource(22000);
            using var close=limit.Token.Register(()=>{try{if(!receiver.HasExited)receiver.Kill();}catch{}});
            var errors=receiver.StandardError.ReadToEndAsync();int count=0,previews=0;
            using var stop=new CancellationTokenSource(5800);
            Task<Recorded>? recording=null;
            try{
                await Task.Delay(345);
                var plan=new RecordPlan(area,file,24,false,false,Obs:1,Port:port,AutoMasks:new(PrivateField.Numbers,"ko",14,false,n=>Volatile.Write(ref count,n)),
                    Monitor:b=>Interlocked.Increment(ref previews));
                recording=VideoCapture.Run(plan,_=>{},stop.Token);
                for(int i=0;i<35&&Volatile.Read(ref count)!=1;i++)await Task.Delay(50);
                Verify(Volatile.Read(ref count)==1,"Live OCR missed first phone");
                await Task.Delay(250);
                var up=Enumerable.Range(1,22).Select(i=>372-i*10);
                foreach(int y in up.Concat(up.Reverse())){image.Source=ScrollingDocument(y);await Task.Delay(53);}
                image.Source=ScrollingDocument(304,true);await Task.Delay(810);
                await recording;await receiver.WaitForExitAsync(limit.Token);
                Verify(receiver.ExitCode==0&&previews>12,"Receiver or preview failed");
                _=await errors;
                foreach(var path in new[]{file,copy}){
                    using var stream=RawMovie.DecodeAll(path,960,540,limit.Token);
                    var buffer=new byte[960*540*4];var rows=new List<int>();
                    int artifacts=0,labels=0,waiting=0,frames=0;
                    while(stream.Next(buffer)){
                        frames++;int first=-1,last=0;
                        for(int j=110;j<502;j++){
                            int p=(960*j+65)*4;
                            if(buffer[p+1]>120&&buffer[p+2]<72&&buffer[p]<175){if(first<0)first=j;last=j;}
                        }
                        if(first<0){
                            if(buffer[1]<65&&buffer[2]<65)waiting++;
                            else throw new Exception("Lost marker in checked frame");
                            continue;
                        }
                        int y=(first+last+1)/2-21;rows.Add(y);
                        if(DarkAt(buffer,y,309,583,106)>4)artifacts++;
                        if(DarkAt(buffer,y,100,265)>250&&DarkAt(buffer,y,711,904)>140)labels++;
                    }
                    Log($"Scroll {Path.GetExtension(path)}: decoded {frames}, waiting {waiting}, tracked {rows.Count}, positions {rows.Distinct().Count()}, exposed {artifacts}, labels and dates readable {labels}");
                    Verify(rows.Count>=43&&rows.Max()-rows.Min()>160&&rows.Distinct().Count()>=10,"Scrolling stalled");
                    Verify(artifacts==0&&labels==rows.Count,"Number or surroundings not protected");
                }
            }finally{
                stop.Cancel();if(!receiver.HasExited)receiver.Kill();
                if(recording!=null&&!recording.IsCompleted)try{await recording;}catch{}
            }
        }finally{window.Close();}
    }
}
