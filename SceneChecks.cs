namespace Winshot;
internal static partial class Check {
    static void SceneChecks(string? photo){
        if(File.Exists(ClipStudio.DemoPath))Test("Scene bundled demo opens with a matching pointer track and editable zooms",()=>{
            var demo=VideoFile.Probe(ClipStudio.DemoPath).GetAwaiter().GetResult();
            var practice=ClipStudio.PracticePlan(demo);
            practice.Validate();
            Verify(PointerTrack.For(practice.Clips[0]).Clicks.Length==3&&practice.Clips[0].Moves?.Length==2);
        });
        Test("Windows shortcut allowlist, click focus isolation, auto zoom and motion speed",()=>{
            var f=VideoFile.Probe(ClipStudio.DemoPath).GetAwaiter().GetResult();
            var sample=ClipStudio.NewRecording(f,SceneLook.Default);
            Verify(sample.Moves?.Length==2&&sample.Moves.All(d=>d.Auto&&d.Follow),"Automatic recording import");
            var events=PointerTrack.For(sample);
            Verify(!new PointerDot(2,0,0,254).Valid()&&!new PointerDot(2,.5,.5,10).Valid());
            Verify(events.Commands.Select(x=>Shortcut.Name(x.Event)).SequenceEqual(new[]{"Ctrl + C","Ctrl + V","Ctrl + S"}));
            Verify(events.Activity.Length==3&&events.With([new(.55,.5,.5)]).Commands.Length==3,"commands changed focus");
            var slow=new Motion(sample,new SceneLook(MotionSpeed:.5),events);var fast=new Motion(sample,new SceneLook(MotionSpeed:2),events);
            Verify(slow.At(.9).Level<fast.At(.9).Level-.35);
            var original=Pixels.Read(StudioDemo.Sheet(1));
            byte[] Frame(SceneLook l,double t){
                var bytes=new byte[640*360*4];
                using var art=new SceneRaster(sample,l,events,640,360);art.Draw(original,1600,900,t,bytes);return bytes;
            }
            var st=SceneLook.Default;Verify(Frame(st,1.56).SequenceEqual(Frame(st with{Keys=false},1.56)),"Key appeared early");
            Verify(!Frame(st,2).SequenceEqual(Frame(st with{Keys=false},2)),"No key badge");
            Verify(!Frame(st with{Shutter=85,BlurMotion=95},.94).SequenceEqual(Frame(st with{BlurMotion=0},.94)),"motion blur missing");
        });
        Test("Paused MP4 lossless join with audio, separate camera and shortcut timing",()=>{
            Recorded Part(int n){
                string path=At("take-"+n+".mp4"),face=At("take-"+n+".camera.mp4"),doc=At("take-"+n+".winshot");
                File.Copy(ClipStudio.DemoPath,path,true);File.Copy(ClipStudio.DemoPath,face,true);
                File.Copy(PointerTrack.FileAt(ClipStudio.DemoPath),PointerTrack.FileAt(path),true);
                var take=ClipStudio.NewRecording(VideoFile.Probe(path).GetAwaiter().GetResult(),SceneLook.Default);
                new MoviePlan([take with{CameraPath=face}]).Save(doc);
                return new Recorded(path,"",true,doc,face);
            }
            var a=Part(1);var b=Part(2);
            var settings=new RecordPlan(new DRect(20,20,240,180),a.Path,Editable:true,SeparateCamera:true,Camera:new CameraChoice("fixture"));
            var result=Task.Run(()=>RecordingSession.Join(settings,[a,b])).GetAwaiter().GetResult();
            var film=MoviePlan.Load(result.Project!).GetAwaiter().GetResult();
            var first=film.Clips[0];var commands=PointerTrack.For(first).Commands;
            Verify(first.Source.Audio&&Abs(first.Duration-15.2)<.1&&commands.Length==6&&Abs(commands[3].Time-9.34)<.05,"MP4 timing");
            Verify(first.CameraPath==a.Layer&&File.Exists(first.CameraPath)&&!File.Exists(b.Path)&&!File.Exists(b.Layer),"Joined files");
        });
        Test("Timed SRT import, trim, split, retime, persistence and style",()=>{
            var f=VideoFile.Probe(ClipStudio.DemoPath).GetAwaiter().GetResult();
            var text="1\n00:00:00,200 --> 00:00:01,600\n첫 번째\n\n2\n00:00:02,200 --> 00:00:03,040\n두 번째\n";
            var line=SubtitleLine.Parse(text,f.Duration);
            var scene=new MoviePlan([new(f,.6,3,Rate:2,Lines:line,HiddenKeys:[1.74])],Look:new SceneLook(CaptionLight:true,CaptionSize:122,CaptionPlace:0));
            scene=scene.Split(0,2);
            var dest=At("syllables.winshot");scene.Save(dest);scene=MoviePlan.Load(dest).GetAwaiter().GetResult();
            Verify(scene.Subtitles().Contains("00:00:00,800 --> 00:00:01,200")&&scene.Subtitles().Contains("00:00:00,000 --> 00:00:00,500"),scene.Subtitles());
            Verify(scene.Clips[0].HiddenKeys?.Length==1&&scene.Subtitles(true).Contains("두 번째"));
            MovieRender.Export(scene,At("styled-cc.mp4"),false,false,default).GetAwaiter().GetResult();
        });
        var model=Environment.GetEnvironmentVariable("WINSHOT_TEST_GGML");
        if(!string.IsNullOrEmpty(model)&&File.Exists(model))Test("Korean offline transcription using a local GGML model and generated narration",()=>{
            var f=VideoFile.Probe(ClipStudio.DemoPath).GetAwaiter().GetResult();
            var subs=Task.Run(()=>SubtitleLine.Recognize(new EditClip(f,0,f.Duration),model,"ko",default)).GetAwaiter().GetResult();
            Verify(subs.Any(x=>x.Text.Contains("일정"))&&subs.Any(x=>x.Text.Contains("저장")),"Korean transcription");
            Log("Offline Korean subtitle cues  "+subs.Length);
        });
        var schedule=At("practice.png");
        var sample=Example.Make().Output();Pixels.Save(sample,schedule);
        var items=new PointerDot[]{new(0,.14,.32),new(.62,.23,.37),new(1.05,.31,.42),new(1.1,.31,.42,1),new(1.65,.31,.42),
            new(2.05,.42,.49),new(2.35,.56,.54),new(2.7,.64,.54),new(2.85,.64,.54,1),new(3.9,.64,.54),
            new(4.78,.41,.62),new(5.5,.31,.66),new(5.65,.31,.66,1),new(6.25,.31,.66),new(7.2,.43,.69)};
        var look=new SceneLook(Frame:true,Style:25,Padding:7,Radius:26,Shadow:55,Aspect:1,Size:1.8,Accent:"#FF623D",BlurMotion:38);
        var deck=At("practice.mp4");
        Test("Scene manual and automatic zoom, pan, clock, click sidecar, idle, source mismatch",()=>{
            Verify(Scan.Sensitive("대표전화 (02) 234-5678")&&Scan.Sensitive("여권번호 M123A1234")&&Scan.Sensitive("010-0000-0000"),"Korean phone and passport");
            Verify(!Scan.Sensitive("2026-12-29 10:30")&&Scan.Sensitive("2026-12-29  010-0000-0000"),"Dates and times");
            var path=At("fixture-track.data");File.WriteAllText(path,"fixture");
            PointerTrack.Write(path,items);var saved=PointerTrack.Read(path);Verify(saved.Length==items.Length);
            File.AppendAllText(path,"more");Verify(PointerTrack.Read(path).Length==0,"stale pointer file");
            var clip=new EditClip(new VideoFile(deck,1180,720,7.6,false),0,7.6);
            var points=new PointerTrack(items);
            var suggestions=ZoomCue.Suggest(clip,points,look);
            Verify(suggestions.Length==2&&suggestions.All(z=>z.Auto&&z.Follow),"cluster");
            var camera=new Motion(clip with{Moves=suggestions},look,points);
            Verify(camera.At(0).Level==1&&camera.At(1.25).Level>1.8&&camera.At(2.95).X>camera.At(1.25).X+.18);
            Verify(camera.At(4.51).Level>1.3&&camera.At(7.5).Level==1,"Joining");
            Verify(new Motion(clip with{Moves=suggestions},look with{Connect=false},points).At(4.51).Level==1);
            ZoomCue fixedCue=new(.1,2.8,.75,.2,2.5);
            var keep=ZoomCue.Suggest(clip with{Moves=[fixedCue]},points,look);
            Verify(keep.Length==2&&keep[0]==fixedCue&&keep[1].Auto);
            var m=new Motion(clip with{Moves=[fixedCue]},look,points);
            Verify(m.At(.1).Level==1&&m.At(.3).Level>1&&m.At(1).Level==2.5&&m.At(2.8).Level==1);
            var typing=new PointerTrack([new(.5,.3,.3,3),new(.7,.4,.4,3)]);
            Verify(ZoomCue.Suggest(clip,typing,look).Length==1);
            Log($"Auto zoom  {suggestions.Length} cues; focus {camera.At(1.25).X:F2} to {camera.At(2.95).X:F2}");
        });
        Test("Scene combined still privacy masks and custom image padding",()=>{
            var doc=new Document(sample,true);
            var regions=Privacy.Detect(sample,true,true,"ko").GetAwaiter().GetResult();
            Verify(regions.Count(d=>d.Kind==2)>=2&&regions.All(d=>d.Valid()),"OCR contact detection");
            doc.Add(regions.Select(d=>Shield.MarkFor(d,doc.Region,0,28)).ToArray());
            var flat=doc.Extract();Verify(flat.Marks.Length==0&&flat.Original==null,"Flattening");
            Verify(!LocalOcr.Run(flat.Image,"ko").GetAwaiter().GetResult().Lines.Any(l=>Scan.Sensitive(l.Text)));
            Pixels.Save(flat.Image,At("private-lines.png"));
            var backdrop=Pixels.Render(48,48,dc=>dc.DrawRectangle(Brushes.Green,null,new Rect(0,0,48,48)));
            doc.Set(doc.State with{Style=1,Backdrop=backdrop,Margin=142});
            Verify(doc.Output().PixelWidth==sample.PixelWidth+284&&Pixels.Pick(doc.Output(),new(3,3))==Colors.Green);
            if(photo!=null){
                var pic=Pixels.Load(photo);
                var found=Privacy.Detect(pic,true,false).GetAwaiter().GetResult();
                var d=new Document(pic,true);d.Add(found.Select(m=>Shield.MarkFor(m,d.Region,0,28)).ToArray());
                var result=d.Output();
                Verify(found.Length>0&&Pixels.Pick(pic,new(224,114))!=Pixels.Pick(result,new(224,114)));
                Pixels.Save(result,At("mosaic-face.png"));
            }
        });
        Test("Scene camera moves, cropped output, custom pointer, zoom rendering and framing at different ratios",()=>{
            var src=VideoFile.Probe(At("test.mp4")).GetAwaiter().GetResult();
            var points=new PointerTrack([new(.1,.28,.47,1),new(.75,.73,.52,2)]);
            var c=new EditClip(src,0,1.8,Moves:[new(0,1.7,.75,.27,2,.3,.4)],Dots:items);
            byte[] original=Pixels.Read(src.Still(.3,default).GetAwaiter().GetResult());
            byte[] Frame(SceneLook settings,double t,EditClip clip){
                using var raster=new SceneRaster(clip,settings,points,320,192);byte[] result=new byte[original.Length];
                raster.Draw(original,320,192,t,result);return result;
            }
            var still=look with{Frame=false,Aspect=0,Show=false};
            var before=Frame(still,0,c);var peak=Frame(still,.8,c);var after=Frame(still,1.76,c);
            Verify(before.SequenceEqual(after)&&!before.SequenceEqual(peak),"Zoom in and out");
            foreach(int shape in new[]{0,1,2})foreach(int click in new[]{0,1,2,3}){
                var rendered=Frame(still with{Shape=shape,Click=click,Show=true,Trail=50,Sway=22},.8,c);
                Verify(!rendered.SequenceEqual(peak),"pointer effect");
            }
            var idle=Frame(still with{Show=true,Idle=true,Delay=.5},1.76,c);Verify(idle.SequenceEqual(after),"idle");
            foreach(int back in new[]{0,1,2,3}){
                var a=Frame(look with{Back=back,Blur=24,MediaPath=schedule},0,c);
                Verify(!a.SequenceEqual(before));
            }
            var portrait=new MoviePlan([c],Look:look with{Aspect=2});Verify(portrait.Size()==(180,320));
        });
        Test("Range keeps clips, crosses speed/hold, round trips, clips captions and exports MP4 and GIF",()=>{
            var src=VideoFile.Probe(At("test.mp4")).GetAwaiter().GetResult();
            var clip=new EditClip(src,0,1.6,Rate:2,Hold:.4,Caption:"첫 장면",Fade:true);
            var second=new EditClip(src,.2,1.7,Caption:"다음 장면",Cover:new(.06,.05,.23,.29));
            var range=new WorkRange(.55,1.75,"발표",true);
            var project=new MoviePlan([clip,second],Soundtrack:src.Path,Region:range,Regions:[range,new(1.8,2.1,"검토")]);
            var name=At("range.winshot");project.Save(name);
            var saved=MoviePlan.Load(name).GetAwaiter().GetResult();
            Verify(saved.Clips.Length==2&&saved.Region==range&&saved.Regions!.Length==2&&Abs(saved.Duration-2.7)<.001);
            var srt=saved.Subtitles(false,range);
            Verify(srt.Contains("00:00:00,000 --> 00:00:00,650")&&srt.Contains("00:00:00,650 --> 00:00:01,200"),srt);
            var shorter=WorkRange.Fit(saved with{Clips=[clip]});
            Verify(shorter.Regions!.Length==1&&shorter.Region!.To<=1.201);
            var mp4=At("range.mp4");
            MovieRender.Export(saved,mp4,false,false,default,range:range).GetAwaiter().GetResult();
            var result=VideoFile.Probe(mp4).GetAwaiter().GetResult();
            Verify(result.Audio&&Abs(result.Duration-1.2)<.05,"Excerpt audio/duration "+result.Duration);
            var frame=result.Still(1,default).GetAwaiter().GetResult();
            var sample=Pixels.Pick(frame,new(frame.PixelWidth*.15,frame.PixelHeight*.18));
            Verify(sample.R+sample.G+sample.B<65,"Excerpt frame missing privacy cover: "+sample);
            var gif=At("range.gif");
            MovieRender.Export(saved,gif,true,false,default,range:new(.86,1.56)).GetAwaiter().GetResult();
            var anim=VideoFile.Probe(gif).GetAwaiter().GetResult();
            Verify(!anim.Audio&&Abs(anim.Duration-.7)<.11,"Held frame seek "+anim.Duration);
            Log($"Range export duration: {result.Duration:F3}s MP4 with audio, {anim.Duration:F3}s GIF from held frame, mask and SRT OK");
        });
        if(Environment.GetCommandLineArgs().Contains("--window-check"))Test("Windows 48 kHz preview audio queue with a silent timed track",()=>{
            var src=VideoFile.Probe(At("test.mp4")).GetAwaiter().GetResult();
            using var timeout=new CancellationTokenSource(9000);
            int count=Task.Run(()=>StudioAudio.Stream(new EditClip(src,.2,1.7,Rate:2,Volume:0),.384,Task.CompletedTask,timeout.Token)).GetAwaiter().GetResult();
            Verify(count is >=11 and <=13,"Silent audio buffer count "+count);
            Log($"Preview audio 48000 Hz, stereo, {count} blocks played, 384 ms requested");
        });
        Test("Live click metadata survives joining, command edits and suppresses duplicate cursor",()=>{
            var src=VideoFile.Probe(At("test.mp4")).GetAwaiter().GetResult();
            var c=new EditClip(src,0,1.7);
            var t=new PointerTrack([new(0,0,0,5),new(.12,.4,.5),new(.22,.41,.56,1),new(.5,0,0,4),new(.5,0,0,5),new(.6,.6,.45,2)]).With([new(.7,0,0,10)]);
            Verify(t.Baked&&t.Clicks.Length==2&&t.Dots.Length==4&&t.Commands.Length==1&&t.Focus(.6)!=null);
            byte[] input=Pixels.Read(src.Still(.22,default).GetAwaiter().GetResult());
            byte[] a=new byte[input.Length],b=new byte[input.Length];
            using var one=new SceneRaster(c,SceneLook.Default with{Show=true},t,src.Width,src.Height);
            using var two=new SceneRaster(c,SceneLook.Default with{Show=false},t,src.Width,src.Height);
            one.Draw(input,src.Width,src.Height,.22,a,null,null);two.Draw(input,src.Width,src.Height,.22,b,null,null);
            Verify(a.SequenceEqual(b),"Live cursor was drawn twice");
        });
        Test("Scene continuous video background, 2x speed and hold, subtitle, audio and GIF",()=>{
            var src=VideoFile.Probe(At("test.mp4")).GetAwaiter().GetResult();
            var bg=At("clip.mp4");
            var clip=new EditClip(src,0,1.6,Rate:2,Hold:.3,Caption:"함께 떠나요",Fade:true,Moves:[new(.1,1.5,.44,.5,1.8)],Dots:items);
            var output=At("scene-video.mp4");
            var scene=new MoviePlan([clip,clip with{Fade=false,Rate=1,Start=.6,End=1.6,Hold=0,Caption="두 번째"}],Soundtrack:src.Path,Look:look with{Back=4,MediaPath=bg,Aspect=3,Padding=16,Blur=10});
            var project=At("scene.winshot");scene.Save(project);
            scene=MoviePlan.Load(project).GetAwaiter().GetResult();
            Verify(scene.Scene.Back==4&&scene.Clips[0].Moves?.Length==1&&scene.Clips[1].Dots?.Length==items.Length);
            MovieRender.Export(scene,output,false,false,default).GetAwaiter().GetResult();
            var done=VideoFile.Probe(output).GetAwaiter().GetResult();
            Verify(done.Audio&&Abs(done.Duration-2.1)<.06&&done.Width==320&&done.Height==320);
            var first=done.Still(.23,default).GetAwaiter().GetResult();
            var second=done.Still(1.98,default).GetAwaiter().GetResult();
            Verify(!Pixels.Read(first,new Int32Rect(1,1,200,22)).SequenceEqual(Pixels.Read(second,new Int32Rect(1,1,200,22))),"moving backdrop");
            Pixels.Save(first,At("scene-video.png"));
            var gif=At("scene-video.gif");
            MovieRender.Export(scene with{Look=look with{Back=3,MediaPath=schedule,Aspect=2}},gif,true,false,default).GetAwaiter().GetResult();
            var parsed=VideoFile.Probe(gif).GetAwaiter().GetResult();Verify(parsed.Width==180&&parsed.Height==320&&!parsed.Audio);
        });
        Test("Scene automatic contact detection across a real MP4 and exported pixel masking",()=>{
            Media.Remove(deck);
            Media.ConvertAsync(["-loop","1","-framerate","15","-i",schedule,"-t","7.6","-c:v","libx264","-preset","ultrafast","-pix_fmt","yuv420p",deck]).GetAwaiter().GetResult();
            var source=VideoFile.Probe(deck).GetAwaiter().GetResult();
            var clip=new EditClip(source,0,.65);
            var scans=Privacy.Inspect(clip,false,true,2,_=>{},default).GetAwaiter().GetResult();
            Verify(scans.Length>=2&&scans.All(m=>m.Valid()),"no contact mask");
            var plan=new MoviePlan([clip with{Masks=scans,MaskMode=1}]);
            var path=At("private-movie.mp4");
            MovieRender.Export(plan,path,false,false,default).GetAwaiter().GetResult();
            var done=VideoFile.Probe(path).GetAwaiter().GetResult();
            foreach(var time in new[]{.02,.29,.5}){
                var frame=done.Still(time,default).GetAwaiter().GetResult();var color=Pixels.Pick(frame,new(412,589));
                Verify(color.R+color.G+color.B<20,"contact uncovered "+color);
            }
        });
        if(photo!=null)Test("Scene moving face tracking with padded, time-varying mosaic",()=>{
            var path=At("moving-face.mp4");Media.Remove(path);
            Media.ConvertAsync(["-f","lavfi","-i","color=c=0x333333:s=800x512:r=15:d=1.2","-loop","1","-i",photo,"-filter_complex","[0:v][1:v]overlay=x='200*t':y=0:shortest=1","-t","1.2","-pix_fmt","yuv420p",path]).GetAwaiter().GetResult();
            var source=VideoFile.Probe(path).GetAwaiter().GetResult();var clip=new EditClip(source,0,source.Duration);
            var detected=Privacy.Inspect(clip,true,false,5,_=>{},default).GetAwaiter().GetResult();
            Verify(detected.Length>=4&&detected.Max(m=>m.Area.X)-detected.Min(m=>m.Area.X)>.12,"movement");
            var plan=new MoviePlan([clip with{Masks=detected,Block=32}]);
            var target=At("moving-hidden.mp4");
            MovieRender.Export(plan,target,false,false,default).GetAwaiter().GetResult();
            var done=VideoFile.Probe(target).GetAwaiter().GetResult();
            foreach(double t in new[]{.04,.32,.68,1.04}){
                int x=(int)(225+200*t);var frame=done.Still(t,default).GetAwaiter().GetResult();
                var center=new Int32Rect(x-29,77,58,58);
                double Detail(byte[] data)=>Enumerable.Range(4,data.Length-4).Average(i=>(double)Abs(data[i]-data[i-4]));
                double a=Detail(Pixels.Read(source.Still(t,default).GetAwaiter().GetResult(),center)),b=Detail(Pixels.Read(frame,center));
                Log($"Face mask  {t:F2}s   detail {a:F2} -> {b:F2}");Verify(b<a*.65,"Mosaic not applied");
            }
        });
        Test("Scene practice export, automatic pointer follow and studio tabs",()=>{
            var f=VideoFile.Probe(deck).GetAwaiter().GetResult();
            PointerTrack.Write(deck,items);
            var clip=new EditClip(f,0,7.6);
            var zones=ZoomCue.Suggest(clip,PointerTrack.For(clip),look);
            var contacts=Privacy.Detect(sample,false,true,"ko").GetAwaiter().GetResult();
            clip=clip with{Moves=zones,Masks=contacts.Select(hit=>hit with{To=7.6}).ToArray()};
            var scene=new MoviePlan([clip],Look:look);
            var target=At("practice-render.mp4");
            MovieRender.Export(scene,target,false,false,default).GetAwaiter().GetResult();
            var rendered=VideoFile.Probe(target).GetAwaiter().GetResult();
            Verify(Abs(rendered.Duration-7.6)<.07&&!rendered.Audio);
            BitmapSource Shot(double t)=>rendered.Still(t,default).GetAwaiter().GetResult();
            var first=Shot(0);var zoom=Shot(1.22);var end=Shot(7.42);
            Pixels.Save(zoom,At("motion.png"));
            double Delta(BitmapSource a,BitmapSource b)=>Pixels.Read(a).Zip(Pixels.Read(b),(x,y)=>(double)Abs(x-y)).Average();
            Verify(Delta(first,zoom)>18&&Delta(first,end)<3,"Camera motion output");
            ClipStudio.TestPanels(scene,sample,folder);
        });
        Test("Windows studio demo MP4, actual audio waveform and composited shortcut readback",()=>{
            var f=VideoFile.Probe(ClipStudio.DemoPath).GetAwaiter().GetResult();
            var scene=ClipStudio.PracticePlan(f);
            var path=At("Winshot-Zoom-1.4.mp4");
            MovieRender.Export(scene,path,false,false,default).GetAwaiter().GetResult();
            var movie=VideoFile.Probe(path).GetAwaiter().GetResult();
            Verify(movie.Width==1600&&movie.Height==900&&movie.Audio&&Abs(movie.Duration-7.6)<.07);
            double Ink(double t){
                var img=movie.Still(t,default).GetAwaiter().GetResult();
                var area=Pixels.Read(img,new Int32Rect(594,630,93,43));
                return area.Average(b=>(double)b);
            }
            Log($"Badge readback bright to dark  {Ink(1.54):F2} to {Ink(2.02):F2}");
            Verify(Ink(1.54)>Ink(2.02)+30,"Missing encoded shortcut");
            ClipStudio.TestPanels(scene,f.Still(0,default).GetAwaiter().GetResult(),folder,true);
        });
    }
}

sealed partial class ClipStudio {
    internal static void TestPanels(MoviePlan scene,BitmapSource sample,string folder,bool tour=false){
        var win=new ClipStudio(null){plan=scene,clean=scene};
        win.poster.Source=sample;win.Bind(0,null,true);win.title.Text="여수 여행 안내.mp4";
        var path=win.points;var c=win.Active;var style=win.look;
        if(tour){
            win.peaks[c.Source.Path]=ReadPeaks(c.Source,default);
            if(!win.peaks[c.Source.Path].Any(v=>v>.06))throw new Exception("No waveform");
            win.strips[c.Source.Path]=new[]{.1,2.4,4.2,6.25}.Select(t=>c.Source.Still(t,default).GetAwaiter().GetResult()).ToArray();
        }
        foreach(var (slot,at,name) in tour?new[]{(5,.64,"studio-zoom"),(5,1.96,"studio-range"),(4,3.54,"studio-pointer"),(3,.1,"studio-background"),
            (6,2.02,"studio-keys"),(7,.02,"studio-camera"),(1,.1,"studio-captions")} :new[]{(2,7.45,"studio-mosaic")}){
            if(tour)sample=c.Source.Still(at,default).GetAwaiter().GetResult();
            win.plan=name=="studio-range"?scene with{Region=new WorkRange(1.15,3.86,"클릭 구간",true)}:scene;
            win.binding=true;win.seek.Value=at;win.binding=false;win.ClockLabel();
            win.ShowPanel(slot);win.Ruler();win.QueuePreview();win.refresh.Stop();
            win.styled.Source=PreviewFrame(c,style,path,1280,720,sample,at,at,default);
            win.styled.Visibility=Visibility.Visible;
            Check.RenderView(win.surface,Path.Combine(folder,name+".png"),1440,965);
        }
        win.refresh.Stop();win.waiting.Stop();
    }
}
