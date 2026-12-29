using SD=System.Drawing;
using System.Net;
using System.Net.Sockets;
namespace Winshot;

internal static partial class Check {
    static void ZoomChecks(){
        Test("Click zoom easing, follow-on click continuity, screen edges and return",()=>{
            var area=new DRect(-1920,-130,1920,1080);var lens=new LiveZoom(area,new LiveStyle(Zoom:2,Hold:1,Ramp:.3));
            lens.Hit(50,150,0);Verify(lens.Crop(.41)==area,"outside should not magnify");
            lens.Hit(-1918,-129,1);
            Verify(lens.Crop(1)==area&&lens.Crop(1.15).Width is >1200 and <1350);
            Verify(lens.Crop(1.35)==new DRect(-1920,-130,960,540),"edge clamp");
            var old=lens.Crop(1.82);lens.Hit(-4,949,1.82);
            Verify(lens.Crop(1.82)==old&&lens.Crop(2.2)==new DRect(-960,410,960,540),"pan jumped");
            Verify(lens.Crop(3.8)==area,"did not return");
            var marker=new PointerTrack([new(0,0,0,5),new(0,0,0,8),new(.4,.35,.15,1)]).With([new(1,0,0,10)]);
            Verify(marker.Zoomed&&marker.Baked&&marker.Clicks.Length==1&&marker.Commands.Length==1);
        });
        Test("Relay output with actual zoom, return to wide shot and locked mask in MP4 and received MPEG-TS",()=>{
            var ui=new DispatcherFrame();Exception? failure=null;
            async void Run(){
                try{await CheckZoomOutput();}catch(Exception ex){failure=ex;}finally{ui.Continue=false;}
            }
            Dispatcher.CurrentDispatcher.BeginInvoke(Run);Dispatcher.PushFrame(ui);if(failure!=null)throw failure;
        });
    }
    static async Task CheckZoomOutput(){
        // The only captured input is the interior of this generated, opaque test chart.
        var chart=Pixels.Render(960,540,g=>{
            g.DrawRectangle(B("#125475"),null,new Rect(0,0,960,540));
            g.DrawRectangle(B("#FFFAF3"),null,new Rect(212,80,55,345));
            g.DrawRectangle(B("#E22D54"),null,new Rect(355,213,52,53));
        });
        var panel=new Window{Title="Winshot zoom check",Width=960,Height=540,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,ShowInTaskbar=false,Topmost=true,Content=new Image{Source=chart,Stretch=Stretch.Fill}};
        try{
            panel.Show();await Task.Delay(335);
            var origin=panel.PointToScreen(new Point(0,0));var far=panel.PointToScreen(new Point(960,540));
            var area=DRect.FromLTRB((int)origin.X,(int)origin.Y,(int)far.X,(int)far.Y);
            Verify(Desktop.Screens.Contains(area),"Chart outside desktop");
            static int White(BitmapSource picture){
                byte[] px=Pixels.Read(picture);int offset=picture.PixelWidth*4*picture.PixelHeight/4;
                int count=0;for(int i=0;i<picture.PixelWidth;i++){
                    int j=offset+i*4;if(px[j+2]>190&&px[j+1]>193&&px[j]>178)count++;
                }
                return count;
            }
            int wide=White(Desktop.Capture(area));Verify(wide>area.Width*.04&&wide<area.Width*.08,"Test screen obscured");
            foreach(bool only in new[]{false,true}){
                int port;
                using(var socket=new UdpClient(new IPEndPoint(IPAddress.Loopback,0)))port=((IPEndPoint)socket.Client.LocalEndPoint!).Port;
                var copy=At(only?"relay-only.ts":"relay-both.ts");Media.Remove(copy);
                string path=At(only?"no-file.mp4":"zoom-out.mp4");Media.Remove(path);
                using var receiver=Media.Run(["-nostdin","-probesize","400000","-analyzeduration","340000","-f","mpegts","-i",LiveRelay.Input(port),
                    "-map","0:v:0","-an","-c:v","copy","-t",only?"2.2":"3.25","-f","mpegts",copy]);
                using var limit=new CancellationTokenSource(14500);
                using var close=limit.Token.Register(()=>{try{if(!receiver.HasExited)receiver.Kill();}catch{}});
                var errors=receiver.StandardError.ReadToEndAsync();
                try{
                    await Task.Delay(330);
                    var style=new LiveStyle(1,0,30,2,.86,.22);
                    using var effect=new LivePointer(style,area,true);
                    int x=area.Left+area.Width/4,y=area.Top+area.Height/2;
                    effect.Step(x,y,0,0);
                    int previews=0,hide=0;
                    var plan=new RecordPlan(area,path,30,false,true,Live:style,Obs:only?2:1,Port:port,
                        FixedMasks:[new(.36,.38,.08,.14)],Monitor:img=>{Interlocked.Increment(ref previews);},Blank:()=>Volatile.Read(ref hide)==1);
                    using var end=new CancellationTokenSource(only?3400:4650);
                    var recording=VideoCapture.Run(plan,s=>Log("Relay "+s),end.Token,false,effect);
                    await Task.Delay(710);
                    effect.RecordedClick(new SD.Point(x,y),1);
                    if(only)Volatile.Write(ref hide,1);
                    for(int i=0;i<37;i++){await Task.Delay(17);effect.Step(x,y,0,.74+i*.017);}
                    Volatile.Write(ref hide,0);
                    var result=await recording;
                    await receiver.WaitForExitAsync(limit.Token);
                    var message=await errors;
                    Verify(receiver.ExitCode==0&&File.Exists(copy)&&new FileInfo(copy).Length>1000,"Receiver "+message[..Min(280,message.Length)]);
                    Verify(previews>5&&only==!File.Exists(path),"Wrong output mode or preview");
                    if(only){
                        Verify(result.Path.Length==0);
                        var source=await VideoFile.Probe(copy);
                        using var stream=RawMovie.Source(new EditClip(source,0,source.Duration),320,180,10,limit.Token);
                        var data=new byte[320*180*4];int phase=0,black=0;
                        while(stream.Next(data)){
                            bool hidden=true;
                            for(int j=0;j<data.Length;j+=4)if(data[j]+data[j+1]+data[j+2]>50){hidden=false;break;}
                            if(!hidden&&phase==0)phase=1;
                            if(hidden&&phase>0){phase=2;black++;}
                            if(!hidden&&phase==2)phase=3;
                        }
                        Verify(phase==3&&black>=3,"Missing full blackout or return");
                        Log($"OBS only, no file, {previews} preview frames, full blackout on {black} samples and restored");
                        continue;
                    }
                    foreach(var file in new[]{path,copy}){
                        var read=await VideoFile.Probe(file);
                        // Decode the received transport stream linearly, including its initial timestamp.
                        using var movie=RawMovie.Source(new EditClip(read,0,read.Duration),960,540,10,limit.Token);
                        var bytes=new byte[960*540*4];var widths=new List<int>();int red=0,blacked=0;
                        while(widths.Count<30&&movie.Next(bytes)){
                            var pic=Pixels.From(bytes,960,540);widths.Add(White(pic));
                            for(int xx=50;xx<946;xx+=2){
                                int off=(245*960+xx)*4;
                                if(bytes[off+2]>150&&bytes[off+1]<82&&bytes[off]<123)red++;
                                if(bytes[off]+bytes[off+1]+bytes[off+2]<50)blacked++;
                            }
                        }
                        Log($"Click zoom {Path.GetExtension(file)}: {widths.Count} samples, {widths.FirstOrDefault()} -> {widths.Max()} -> {widths.LastOrDefault()} px, red leaks={red}, black pixels={blacked}, previews={previews}");
                        Verify(widths.Count>=23&&widths[0]<69&&widths.Max()>96&&widths[^1]<69&&widths.Distinct().Count()>=4,"No zoom in/out");
                        Verify(red<10&&blacked>600,"Hidden zone leaked during movement");
                    }
                }finally{if(!receiver.HasExited)receiver.Kill();}
            }
        }finally{panel.Close();}
    }
}
