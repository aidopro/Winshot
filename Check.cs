namespace Winshot;

sealed partial class Editor {
    internal void InspectDialogs(string folder){
        void VerifyView(string id,Action action){
            Exception? problem=null;bool rendered=false;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                var dialog=OwnedWindows.OfType<Window>().SingleOrDefault(w=>w.IsVisible);
                try{
                    if(dialog?.Content is not FrameworkElement content)throw new Exception("Missing test window");
                    content.UpdateLayout();int w=(int)Ceiling(content.ActualWidth),h=(int)Ceiling(content.ActualHeight);
                    if(w<=300||h<=200||h>SystemParameters.WorkArea.Height)throw new Exception($"Unexpected {id} dimensions {w} x {h}");
                    var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bitmap.Render(content);
                    Pixels.Save(bitmap,Path.Combine(folder,id+".png"));rendered=true;
                }catch(Exception e){problem=e;}
                finally{dialog?.Close();}
            }));
            action();
            if(problem!=null)throw problem;
            if(!rendered)throw new Exception("Dialog was not displayed: "+id);
        }
        VerifyView("frame-dialog",Decorate);
        VerifyView("tone-dialog",AdjustImage);
        VerifyView("auto-mosaic",AutoMosaic);
    }
    internal BitmapSource TestScene(int w,int h){
        timeout.Stop();tipBox.Visibility=Visibility.Collapsed;
        root.Width=w;root.Height=h;root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));Layout();
        root.UpdateLayout();root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));
        var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bitmap.Render(root);bitmap.Freeze();return bitmap;
    }
    internal void Exercise(){
        var r=Doc.Region;
        from=new Point(60,60);initial=r;gesture=Gesture.NewArea;DragTo(Surface(new(350,180)));
        if(Doc.Region!=new Rect(60,60,290,120))throw new Exception("Selection");
        CancelDrag();if(Doc.Region!=r)throw new Exception("Cancel");
        initial=r;gesture=Gesture.ResizeArea;handleIndex=3;DragTo(Surface(new(400,200)));
        if(Doc.Region.Width!=400)throw new Exception("Resize");
        CancelDrag();preview=null;
        Choose(Tool.Arrow);BeginText(new Mark(Tool.Text,new(34,44),new(34,44),Colors.Red,6),-1);
        input!.Text="윈샷 테스트";Commit();
        if(Doc.Marks[^1].Label!="윈샷 테스트")throw new Exception("Text input");
        Undo(false);
        if(Doc.Marks.Length!=4)throw new Exception("Undo");
        Undo(true);Undo(false);ResetZoom();
    }
}
internal static partial class Check {
    static string folder="";
    static string At(string name)=>Path.Combine(folder,name);
    static int passes,failures;
    static void Log(string text)=>File.AppendAllText(At("test.log"),text+Environment.NewLine,Encoding.UTF8);
    static void Test(string name,Action test){
        try{test();passes++;Log("PASS  "+name);}
        catch(Exception e){failures++;Log("FAIL  "+name+"  "+e);}
    }
    static void Verify(bool truth,string message="Unexpected value"){if(!truth)throw new InvalidOperationException(message);}
    public static int Run(string[] args){
        folder=args.Length>0?Path.GetFullPath(args[0]):Path.Combine(Path.GetTempPath(),"Winshot-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);File.WriteAllText(At("test.log"),".NET "+Environment.Version+" WPF · "+DateTime.Now.ToString("s")+"\n");
        if(args.Length>=3&&args[1]=="--make-demo"){StudioDemo.Generate(folder,args[2]);return 0;}
        if(args.Length==3&&args[1]=="--playback-only"){LivePlayback(args[2]);return failures>0?1:0;}
        if(args.Contains("--languages-only")){Languages(args.Contains("--studio-preview"));Test("Language popup and tray",LanguagePopup);return failures>0?1:0;}
        if(args.Contains("--panels-only")){Test("Live controls",PanelCheck);return failures>0?1:0;}
        if(args.Contains("--zoom-only")){ZoomChecks();return failures>0?1:0;}
        if(args.Contains("--privacy-only")){PrivacyChecks();return failures>0?1:0;}
        if(args.Contains("--tracking-only")){MosaicTests(true);return failures>0?1:0;}
        if(args.Contains("--live-demo")){Test("Live pointer sample",LiveDemo);return failures>0?1:0;}
        if(args.Contains("--studio-only")){
            Test("Studio sample",()=>{
                var f=VideoFile.Probe(ClipStudio.DemoPath).GetAwaiter().GetResult();
                ClipStudio.TestPanels(ClipStudio.PracticePlan(f),f.Still(0,default).GetAwaiter().GetResult(),folder,true);
            });return failures>0?1:0;
        }
        if(args.Contains("--window-only")){Test("Recording session with generated surface",RealWindows);return failures>0?1:0;}
        Languages(false);
        if(args.Contains("--window-check"))Test("Language popup and tray",LanguagePopup);
        PrivacyChecks();Test("Live controls",PanelCheck);
        MosaicTests(args.Contains("--window-check"));
        Test("Windows icon set",()=>{
            var icon=Path.Combine(AppContext.BaseDirectory,"Winshot.ico");
            using var stream=File.OpenRead(icon);
            var decoded=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            var sizes=decoded.Frames.Where(b=>b.PixelHeight==b.PixelWidth).Select(b=>b.PixelWidth).OrderBy(n=>n).ToArray();
            Verify(sizes.SequenceEqual(new[]{16,20,24,32,40,48,64,96,128,256}),"ICO frames "+string.Join(",",sizes));
            using var trayIcon=new System.Drawing.Icon(icon,32,32);Verify(trayIcon.Width==32);
        });
        Test("WPF launcher and editor at 1320 and 800 pixels",()=>{
            var hub=new Hub();var f=(FrameworkElement)hub.Content;f.Measure(new Size(442,double.PositiveInfinity));int h=(int)Ceiling(f.DesiredSize.Height);f.Arrange(new Rect(0,0,442,h));f.UpdateLayout();
            var home=new RenderTargetBitmap(442,h,96,96,PixelFormats.Pbgra32);home.Render(f);Pixels.Save(home,At("launcher.png"));
            var win=new Editor(hub,Example.Make(),default,[],CaptureKind.Area);
            var scene=win.TestScene(1320,850);Pixels.Save(scene,At("editor.png"));win.Exercise();
            Pixels.Save(win.TestScene(800,560),At("compact.png"));
            _=new Pin(hub,scene);var rec=new Recorder(hub,new DRect(0,0,1280,720));RenderView((FrameworkElement)rec.Content,At("recorder.png"));rec.TestBroadcast(folder);_=new ScrollWindow(hub,new DRect(0,0,320,200));
        });
        Test("Edits, move, dimensions, copy without toolbars",()=>{
            var d=Example.Make();var a=d.Marks[0];d.Replace(0,a.Shift(new(25,20)));
            Verify(d.Marks[0].A==a.A+new Vector(25,20));d.Undo();Verify(a==d.Marks[0]);d.Redo();
            d.Region=new Rect(105,180,710,230);var b=d.Output();Verify(b.PixelWidth==710&&b.PixelHeight==230);
            var copy=new Document(d.Extract());var before=Pixels.Read(b);var after=Pixels.Read(copy.Output());
            if(!before.SequenceEqual(after)){
                var changes=Enumerable.Range(0,before.Length).Where(i=>before[i]!=after[i]).ToArray();int f=changes[0];
                throw new Exception($"Crop changes {changes.Length} bytes. Start {f/4%710}, {f/4/710}  {before[f]} vs {after[f]}");
            }
            Verify(d.Next==2);d.Replace(0,null);Verify(d.Next==1);
        });
        Test("Raster tools, opaque cover and history privacy",()=>{
            var d=Example.Make();d.Add(new Mark(Tool.Mask,new(320,565),new(1020,620),Colors.Black,4));
            var o=d.Output();Verify(Pixels.Pick(o,new(405,599))==Colors.Black);
            var restored=d.Extract();Verify(restored.Marks.Length==0);Verify(Pixels.Pick(restored.Image,new(405,599))==Colors.Black);
            var q=new Int32Rect(300,290,300,80);
            foreach(bool blur in new[]{true,false}){var z=Pixels.Filter(d.Image,q,12,blur);Verify(!Pixels.Read(z).SequenceEqual(Pixels.Read(d.Image,q)));}
        });
        Test("Render all annotation types",()=>{
            var d=Example.Make();
            foreach(var t in Enum.GetValues<Tool>().Except([Tool.Select,Tool.Pick])){
                var style=new Mark(t,new(350,220),new(512,317),Colors.Red,4,t==Tool.Number?"3":"여행",PathPoints:t is Tool.Pen or Tool.Marker?[new(350,220),new(512,317)]:null,Picture:t==Tool.Picture?d.Image:null);
                var p=new Document(d.Image,true);p.Add(style);
                Verify(p.Output().PixelHeight==720);Verify(!style.Bounds.IsEmpty);
            }
            d.Set(d.State with{Style=2,Margin=50});var b=d.Output();Verify(b.PixelWidth==1280&&b.PixelHeight==820);
            Pixels.Save(b,At("frame.png"));
        });
        Test("5 arrow variants, 4 numbering styles, multiline formatted Korean text",()=>{
            var d=Example.Make();
            var expected=new[]{"27","XXVII","AA","aa"};
            for(int i=0;i<5;i++){
                d.Add(new Mark(Tool.Arrow,new(150,100+i*50),new(310,100+i*50),Colors.DarkOrange,6,Mode:i));
                if(i<4){
                    var number=new Mark(Tool.Number,new(365,100+i*50),new(366,101+i*50),Colors.DarkCyan,5,"27",Mode:i);
                    Verify(number.Counter()==expected[i]);d.Add(number);
                }
            }
            for(int a=0;a<3;a++)d.Add(new Mark(Tool.Text,new(400,90+100*a),new(400,90+100*a),Colors.Navy,4,"여수\n방문 일정",Lettering:15,Align:a));
            Verify(d.Output().PixelWidth==1180);
        });
        Test("30 backgrounds, titlebar, all photo presets and source restoration",()=>{
            var d=Example.Make();var src=d.Image;
            var patch=Pixels.Crop(src,new Int32Rect(240,220,240,200));
            Verify(Pixels.Styles.Length==31);
            for(int i=1;i<=30;i++){
                var pic=Pixels.Frame(patch,i,10,8,i%2==0,true);
                Verify(pic.PixelWidth==260&&pic.PixelHeight==254);
            }
            foreach(var look in Tone.Looks)Verify(look.Value.Apply(patch).PixelWidth==240);
            var tone=new Tone(12,-20,-100,22);
            var adjusted=Task.Run(()=>tone.Apply(src)).GetAwaiter().GetResult();
            d.Set(d.State with{Image=adjusted,Original=src,Tone=tone,Region=new Rect(100,100,300,240)});
            var cropped=d.Extract();
            Verify(cropped.Original!=null&&cropped.Original.PixelWidth==300);
            Verify(Pixels.Read(cropped.Original!).SequenceEqual(Pixels.Read(src,new Int32Rect(100,100,300,240))));
            Verify(!Pixels.Read(cropped.Image).SequenceEqual(Pixels.Read(cropped.Original!)));
            d.Undo();Verify(d.Image==src&&d.Marks.Length==4);
        });
        Test("PNG, JPEG, BMP and TIFF output and reload",()=>{
            var d=Example.Make();var b=d.Output();
            foreach(string ext in new[]{"png","jpg","bmp","tif"}){
                var name=At("image."+ext);Pixels.Save(b,name);var saved=Pixels.Load(name);Verify(saved.PixelWidth==1180&&saved.PixelHeight==720);
            }
        });
        Test("Korean OCR with coordinates, detection and line mask",()=>{
            var d=Example.Make();var scan=LocalOcr.Run(d.Image,"ko").GetAwaiter().GetResult();
            Log("Korean sample · "+scan.Text.Replace("\n"," / ").Replace("\r",""));
            Verify(scan.Text.Contains("여수"));
            var matches=scan.Lines.Where(l=>Scan.Sensitive(l.Text)).ToArray();Verify(matches.Length>0,"No sample contact detected");
            foreach(var l in matches){var box=l.Box;box.Inflate(6,5);d.Add(new Mark(Tool.Mask,box.TopLeft,box.BottomRight,Colors.Black,4));}
            Pixels.Save(d.Output(),At("masked.png"));Verify(!LocalOcr.Run(d.Output(),"ko").GetAwaiter().GetResult().Lines.Any(l=>Scan.Sensitive(l.Text)),"Detected unmasked contact");
        });
        Test("Offline Windows face detector on a document and padded mask geometry",()=>{
            var d=Example.Make();
            var boxes=LocalOcr.Faces(d.Image).GetAwaiter().GetResult();
            Verify(boxes.Count==0,"Unexpected detection on the synthetic schedule");
            var region=new Rect(100,150,200,180);
            var mask=Editor.CoverFaces([new(0,0,80,60),new(120,100,70,80)],region);
            Verify(mask.Length==2&&mask.All(m=>region.Contains(m.Bounds)));
            Verify(mask[0].A==region.TopLeft&&mask[0].Bounds.Width>80&&mask[1].Z==region.BottomRight);
        });
        if(Media.Available)Test("Local QR reading, safe URL allowlist and blank image",()=>{
            var target=At("qr.png");Media.Remove(target);
            Media.ConvertAsync(["-f","lavfi","-i","qrencodesrc=text=WINSHOT_2026:q=340:Q=450:r=1","-frames:v","1",target]).GetAwaiter().GetResult();
            var codes=QrCodes.Decode(Pixels.Load(target)).GetAwaiter().GetResult();
            Verify(codes.Length==1&&codes[0]=="WINSHOT_2026","QR decode");
            Verify(QrCodes.Decode(Example.Make().Image).GetAwaiter().GetResult().Length==0);
            Verify(QrCodes.Link("https://example.com/")!=null&&QrCodes.Link("file:///C:/temp") is null&&QrCodes.Link("https://a@example.org") is null);
        });
        int samples=Array.IndexOf(args,"--fixtures");
        if(samples>=0 && samples+2<args.Length){
            Test("Local WinML U2NetP cutout to PNG with alpha and brush adjustments",()=>{
                var photo=Pixels.Load(args[samples+1]);var mask=LocalOcr.Segment(photo).GetAwaiter().GetResult();
                var result=LocalOcr.ApplyMask(photo,mask,.5,1);
                var panel=new CutoutPanel(new Window{Width=800},photo,mask);
                RenderView(panel,At("cutout-panel.png"));
                var data=Pixels.Read(result);
                Pixels.Save(result,At("cutout.png"));
                int opaque=0,clear=0;
                for(int i=3;i<data.Length;i+=4){if(data[i]>240)opaque++;if(data[i]<15)clear++;}
                Log($"WinML masked {clear} clear, {opaque} opaque, face alpha {data[(110*512+225)*4+3]}");
                Verify(clear>12000&&opaque>15000&&data[(110*512+225)*4+3]>185);
                var brush=new byte[512*512];brush[110*512+225]=1;brush[2]=2;
                var painted=LocalOcr.ApplyMask(photo,mask,.5,.7,brush);
                Verify(Pixels.Read(painted)[(110*512+225)*4+3]==0&&Pixels.Read(painted)[11]==255);
                var small=new TransformedBitmap(photo,new ScaleTransform(.43,.35));small.Freeze();
                Verify(LocalOcr.ApplyMask(small,mask,.5,.7).PixelWidth==small.PixelWidth);
            });
            Test("Face found on the public scikit-image astronaut sample and hidden in output",()=>{
                var photo=Pixels.Load(args[samples+1]);var doc=new Document(photo,true);
                var faces=LocalOcr.Faces(photo).GetAwaiter().GetResult();
                Log("Face bounds on sample  "+string.Join(" | ",faces));
                Verify(faces.Any(f=>f.Contains(new Point(225,110))));
                doc.Add(Editor.CoverFaces(faces,doc.Region));
                Verify(Pixels.Pick(doc.Output(),new Point(225,110))==Colors.Black);
            });
            if(Media.Available)Test("Read the upstream QR preview without opening the link",()=>{
                var qr=Pixels.Load(args[samples+2]);
                var codes=QrCodes.Decode(qr).GetAwaiter().GetResult();
                Verify(codes.Any(v=>QrCodes.Link(v)?.Host=="en.m.wikipedia.org"));
            });
        }
        Test("Translation deep link construction, no HTTP requests",()=>{
            const string sample="여수 & 제주? #1\n東京 + 大阪";
            var url=Editor.TranslationPage(sample,"ja");
            Verify(url.Scheme=="https"&&url.Host=="translate.google.com"&&url.Fragment.Length==0);
            Verify(url.Query.Split('&').Length==4&&Uri.UnescapeDataString(url.Query).Contains(sample));
        });
        Test("Contact classifiers",()=>{
            Verify(Scan.Sensitive("TEL 010 - 0000 - 0000"));Verify(Scan.Sensitive("travel @ example.com"));Verify(!Scan.Sensitive("14:30 여수 6명"));
        });
        Test("Vertical and horizontal scroll match including repeated frames",()=>{
            foreach(bool horizontal in new[]{false,true}){
                const int W=620,H=640;var bytes=new byte[W*H*4];new Random(321).NextBytes(bytes);
                for(int i=3;i<bytes.Length;i+=4)bytes[i]=255;var original=Pixels.From(bytes,W,H);
                var join=new ScrollJoin(horizontal);
                for(int i=0;i<4;i++){
                    var cur=Pixels.Crop(original,horizontal?new(i*100,0,W-300,H):new(0,i*100,W,H-300));
                    var r=join.Add(cur);Verify(r==(i==0?ScrollJoin.Result.First:ScrollJoin.Result.More),r.ToString());
                    Verify(join.Add(cur)==ScrollJoin.Result.Same);
                }
                Verify(Pixels.Read(join.ResultImage()).SequenceEqual(bytes),"Scroll image bytes");
            }
        });
        Test("Automatic scroll axis detection for down and right movement",()=>{
            var hub=new Hub();
            var src=Example.Make().Image;
            foreach(bool side in new[]{true,false}){
                var scroller=new ScrollWindow(hub,new DRect(0,0,670,380));
                Verify(scroller.Append(Pixels.Crop(src,new(120,120,670,380)))==ScrollJoin.Result.First);
                Verify(scroller.Append(Pixels.Crop(src,side?new(211,120,670,380):new(120,205,670,380)))==ScrollJoin.Result.More);
                Verify(scroller.Horizontal==side);
            }
        });
        Test("Fixed header and footer only once",()=>{
            var join=new ScrollJoin();var b=Example.Make().Image;
            for(int i=0;i<3;i++){
                var cur=Pixels.Render(1000,330,dc=>{
                    dc.DrawImage(b,new Rect(-100,-i*90-100,1180,720));dc.DrawRectangle(Brushes.Blue,null,new(0,0,1000,30));
                    dc.DrawRectangle(Brushes.Red,null,new(0,306,1000,24));});
                var status=join.Add(cur);Verify(status==(i==0?ScrollJoin.Result.First:ScrollJoin.Result.More),status.ToString());
            }
            var result=join.ResultImage();Verify(result.PixelHeight==510,"Height "+result.PixelHeight);
            Verify(Pixels.Pick(result,new(34,20))==Colors.Blue&&Pixels.Pick(result,new(34,490))==Colors.Red);
            Pixels.Save(result,At("scroll.png"));
        });
        if(args.Contains("--window-check")&&Media.Available)Test("Enumerate camera choices without opening video",()=>{
            var cameras=WebcamFeed.Devices().GetAwaiter().GetResult();
            Log("Camera devices discovered  "+cameras.Length);
            Verify(cameras.Length>0);
            foreach(bool round in new[]{false,true})foreach(var pos in new[]{0,1,2,3}){
                var choice=new CameraChoice("test",pos,32,round);
                var rect=choice.Bounds(480,270);Verify(new DRect(0,0,480,270).Contains(rect));
            }
        });
        if(args.Contains("--window-check"))Test("Windows default render device and audio capture service without starting audio",()=>AudioTrack.CheckRenderService().GetAwaiter().GetResult());
        if(args.Contains("--window-check"))Test("Live WPF host, synthetic screen patch, overlay, topmost pin and command bindings",RealWindows);
        if(args.Contains("--window-check"))Test("Display and dismiss WPF background and image adjustment dialogs",()=>{
            var hub=new Hub();var editor=new Editor(hub,Example.Make(),default,[],CaptureKind.Area);
            try{editor.Show();editor.InspectDialogs(folder);}finally{editor.Close();}
        });
        if(Media.Available)Test("Synthetic MP4 + audio mux + muted trim + animated GIF",()=>{
            var a=At("test.mp4");var b=At("clip.mp4");var c=At("output.gif");
            foreach(var file in new[]{a,b,c})Media.Remove(file);
            var args=new List<string>{"-f","lavfi","-i","testsrc2=duration=1.8:size=320x192:rate=15","-f","lavfi","-i","anullsrc=duration=1.8","-c:a","aac"};
            args.AddRange(Media.VideoOptions(false,15));args.Add(a);Media.ConvertAsync(args).GetAwaiter().GetResult();
            Media.ConvertAsync(ClipStudio.Args(a,b,.15,1.2,false,true)).GetAwaiter().GetResult();
            Media.ConvertAsync(ClipStudio.Args(a,c,.25,1.25,true,true)).GetAwaiter().GetResult();
            Verify(new FileInfo(b).Length>2048&&new FileInfo(c).Length>2048);
        });else Log("SKIP  FFmpeg not installed");
        if(Media.Available)Test("Double speed MP4 with audio and half speed silent GIF export",()=>{
            var fast=At("fast.mp4");var slow=At("slow.gif");Media.Remove(fast);Media.Remove(slow);
            Media.ConvertAsync(ClipStudio.Args(At("test.mp4"),fast,0,1.6,false,false,2)).GetAwaiter().GetResult();
            Media.ConvertAsync(ClipStudio.Args(At("clip.mp4"),slow,0,1,true,true,.5)).GetAwaiter().GetResult();
            Media.ConvertAsync(["-i",fast,"-map","0:v","-map","0:a","-f","null","-"]).GetAwaiter().GetResult();
            using var stream=File.OpenRead(slow);var frames=new GifBitmapDecoder(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            Verify(frames.Frames.Count is >=20 and <=26);
        });
        if(Media.Available)Test("Timeline trim, split, move, subtitle sync, overlay, crop, speed, freeze and audio mix",()=>{
            var src=VideoFile.Probe(At("test.mp4")).GetAwaiter().GetResult();
            var demo=new VideoFile("여수 여행 안내.mp4",1180,720,28.2,true);
            ClipStudio.TestUi(new MoviePlan([new(demo,0,7.4,Caption:"여수엑스포역에서 출발합니다."),new(demo,7.4,13.2,Zoom:new(.24,.28,.48,.46)),new(demo,13.2,24,Rate:1.5,Fade:true),new(demo,24,28.2,Hold:1.2)]),Example.Make().Output(),At("studio.png"));
            var second=VideoFile.Probe(At("clip.mp4")).GetAwaiter().GetResult();
            Verify(src.Audio&&!second.Audio&&src.Width==320);
            var plan=new MoviePlan([new(src,0,1.6)]).Split(0,.8).Move(1,0);
            Verify(plan.Clips[0].Start==.8);
            plan=plan with{Clips=[plan.Clips[0] with{Caption="여수로 떠나요",Cover=new(.2,.2,.5,.5)},plan.Clips[1] with{Rate=2,Hold=.4,Zoom=new(.24,.2,.5,.5),Fade=true},new(second,0,.8,Caption:"오동도")],Soundtrack=src.Path};
            Verify(Abs(plan.Duration-2.4)<.001);
            var path=At("테스트 편집.winshot");plan.Save(path);
            var restored=MoviePlan.Load(path).GetAwaiter().GetResult();Verify(restored.Clips.SequenceEqual(plan.Clips));
            var subs=restored.Subtitles();Verify(subs.Contains("00:00:01,600 --> 00:00:02,400"));
            MoviePlan.WriteText(At("subtitles.srt"),subs);
            MovieRender.Export(restored,At("edited.mp4"),false,false,default).GetAwaiter().GetResult();
            var file=VideoFile.Probe(At("edited.mp4")).GetAwaiter().GetResult();
            Log("Timeline seconds "+file.Duration+" audio "+file.Audio);
            Verify(Abs(file.Duration-2.4)<.08&&file.Audio);
            var still=file.Still(.32,default).GetAwaiter().GetResult();Pixels.Save(still,At("edited.png"));
            var c=Pixels.Pick(still,new(120,79));Verify(c.R+c.G+c.B<18,"Censor mismatch "+c);
            MovieRender.Export(restored with{Scale=50},At("edited.gif"),true,false,default).GetAwaiter().GetResult();
            var gif=VideoFile.Probe(At("edited.gif")).GetAwaiter().GetResult();
            Verify(!gif.Audio&&gif.Width==160);
            var stillOne=Pixels.Read(file.Still(1.25,default).GetAwaiter().GetResult());
            var stillTwo=Pixels.Read(file.Still(1.34,default).GetAwaiter().GetResult());
            Verify(stillOne.Zip(stillTwo,(p,q)=>Abs(p-q)).Average()<3,"Freeze segment was not held");
            var quick=At("preview.mp4");
            MovieRender.Export(restored with{Mute=true},quick,false,true,default).GetAwaiter().GetResult();
            Verify(!VideoFile.Probe(quick).GetAwaiter().GetResult().Audio);
            var originalBytes=File.ReadAllBytes(src.Path);
            try{restored.CheckDestination(src.Path);throw new Exception("original would be overwritten");}catch(IOException){}
            Verify(originalBytes.SequenceEqual(File.ReadAllBytes(src.Path)));
        });
        if(args.Contains("--window-check")&&Media.Available)ZoomChecks();
        if(args.Contains("--window-check")&&Media.Available)LivePlayback(At("test.mp4"));
        if(Media.Available)Test("WebP and AVIF file signatures",()=>{
            var bitmap=Example.Make().Image;
            Pixels.Save(bitmap,At("shot.webp"));Pixels.Save(bitmap,At("shot.avif"));
            Verify(Encoding.ASCII.GetString(File.ReadAllBytes(At("shot.webp")),8,4)=="WEBP");
            Verify(Encoding.ASCII.GetString(File.ReadAllBytes(At("shot.avif")),4,8)=="ftypavif");
        });
        if(Media.Available)Test("Dual-track audio mixing on generated silence",()=>{
            var a=At("microphone-test.pcm");var b=At("speaker-test.pcm");var mixed=At("mix.mp4");
            File.WriteAllBytes(a,new byte[44100*2]);File.WriteAllBytes(b,new byte[48000*2*4]);Media.Remove(mixed);
            Media.Mix(At("clip.mp4"),[new(a,44100,1,"s16le",.65),new(b,48000,2,"f32le",1.3)],mixed).GetAwaiter().GetResult();
            Verify(new FileInfo(mixed).Length>2048);
            Media.ConvertAsync(["-i",mixed,"-map","0:a:0","-f","null","-"]).GetAwaiter().GetResult();
        });
        if(Media.Available)SceneChecks(samples>=0&&samples+2<args.Length?args[samples+1]:null);
        Log($"Tests passed {passes}, failed {failures}");return failures>0?1:0;
    }
    internal static void RenderView(FrameworkElement view,string path,int w=0,int h=0){
        view.Measure(new Size(w==0?double.PositiveInfinity:w,h==0?double.PositiveInfinity:h));
        if(w==0)w=(int)Ceiling(view.DesiredSize.Width);if(h==0)h=(int)Ceiling(view.DesiredSize.Height);
        view.Arrange(new Rect(0,0,w,h));view.UpdateLayout();
        var b=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);b.Render(view);Pixels.Save(b,path);
    }
    static void LivePlayback(string path)=>Test("Live studio source loading, playback, inspector edits, undo and redo",()=>{
            var pump=new DispatcherFrame();Exception? error=null;
            async void RunStudio(){
                try{Log(await ClipStudio.TestLive(path,At("studio-live.png")));}
                catch(Exception e){error=e;}finally{pump.Continue=false;}
            }
            Dispatcher.CurrentDispatcher.BeginInvoke(RunStudio);Dispatcher.PushFrame(pump);if(error!=null)throw error;
        });
    // Only a generated test window is sampled during the recording tests.
    static void RealWindows(){
        var pump=new DispatcherFrame();
        var hub=new Hub();
        var fixture=new Window{Width=320,Height=200,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,
            ShowInTaskbar=false,Title="Winshot-Test-"+Guid.NewGuid().ToString("N"),WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=B("#4898B9")};
        Exception? caught=null;
        async void Start(){
            try{
                hub.Show();await Task.Delay(220);
                Log("Registered hotkeys  "+hub.ShortcutCount+"  "+string.Join(", ",hub.ShortcutErrors));
                hub.Hide();
                fixture.Show();await Task.Delay(350);
                var center=fixture.PointToScreen(new Point(160,100));
                var box=new DRect((int)center.X-42,(int)center.Y-23,84,46);
                bool sampled=false;
                try{
                    // A loaded WPF window can still be waiting for its first desktop composition.
                    // Do not record until the controlled patch is visible in two consecutive samples.
                    int ready=0;
                    for(int tries=0;tries<20&&!sampled;tries++){
                        var native=Desktop.Capture(box);var actual=Pixels.Pick(native,new(30,20));
                        ready=Abs(actual.R-72)+Abs(actual.G-152)+Abs(actual.B-185)<18?ready+1:0;
                        sampled=ready==2;
                        if(!sampled)await Task.Delay(120);
                    }
                    Log("GDI color match  "+sampled);
                }catch(Exception ex){Log("CopyFromScreen  "+ex.Message);}
                if(Media.Available&&sampled){
                    foreach(var mode in new[]{"area","compat","webcam","separate","gif"}){
                        var path=At("녹화 확인 "+mode+(mode=="gif"?".gif":".mp4"));Media.Remove(path);
                        var area=new DRect((int)center.X-130,(int)center.Y-80,259,159);
                        Verify(Desktop.Screens.Contains(area));
                        var reference=Pixels.Pick(Desktop.Capture(area),new(36,52));
                        Log($"Reference patch before {mode}  {reference}");
                        Verify(Abs(reference.R-72)+Abs(reference.G-152)+Abs(reference.B-185)<24,"Synthetic window obscured before "+mode);
                        var plan=new RecordPlan(area,path,mode=="gif"?10:24,mode=="gif",false,Camera:mode is "webcam" or "separate"?new("fixture",0,36):null,Compatible:mode=="compat",SeparateCamera:mode=="separate");
                        using var stop=new CancellationTokenSource(1550);
                        var saved=await VideoCapture.Run(plan,status=>Log(mode+" "+status),stop.Token,mode is "webcam" or "separate");
                        Log($"Actual recording {mode} {new FileInfo(path).Length} bytes, fallback={saved.Compatible}");
                        Verify(new FileInfo(path).Length>200&&saved.Notice=="",saved.Notice);
                        if(mode=="gif"){
                            var duration=(await VideoFile.Probe(path)).Duration;
                            Log($"GIF duration after 1.55s stop request  {duration:F2}s");
                            Verify(duration is >1 and <=1.8,"GIF time mismatch");
                        }
                        var img=At(mode+"-read.png");Media.Remove(img);
                        await Media.ConvertAsync(["-i",path,"-frames:v","1",img]);
                        var sample=Pixels.Load(img);var c=Pixels.Pick(sample,new(36,52));
                        Verify(Abs(c.R-72)+Abs(c.G-152)+Abs(c.B-185)<36,"recorded pixel "+c);
                        if(mode=="separate"){
                            Verify(saved.Project!=null,"Missing webcam project");
                            var project=await MoviePlan.Load(saved.Project!);
                            Verify(File.Exists(project.Clips[0].CameraPath)&&project.Scene.CamCorner==8,"Camera link");
                            var composed=At("webcam-move.mp4");
                            await MovieRender.Export(project with{Look=project.Scene with{CamCorner=0,Mirror=true}},composed,false,false,default);
                            var compositeFrame=await (await VideoFile.Probe(composed)).Still(.28,default);
                            var pixel=Pixels.Pick(compositeFrame,new(48,49));
                            Verify(pixel.R>200&&pixel.B<80,"Webcam move "+pixel);
                            Log("Separate webcam layer saved, loaded, mirrored and moved to upper left");
                        }
                        if(mode=="webcam"){
                            var inset=Pixels.Pick(sample,new(208,107));
                            Verify(inset.R>212&&inset.B<70,"webcam insert "+inset);
                        }
                    }
                    await MeasurePointer(new DRect((int)center.X-128,(int)center.Y-76,256,152));
                    var main=Forms.Screen.PrimaryScreen!.Bounds;
                    Desktop.SetWindowPos(new WindowInteropHelper(fixture).Handle,-1,main.X+180,main.Y+190,350,240,0x0040);
                    await Task.Delay(280);
                    var middle=fixture.PointToScreen(new Point(fixture.ActualWidth/2,fixture.ActualHeight/2));
                    var scope=new DRect((int)middle.X-105,(int)middle.Y-80,210,160);
                    var testColor=Pixels.Pick(Desktop.Capture(scope),new(96,45));
                    Verify(Abs(testColor.R-72)+Abs(testColor.G-152)+Abs(testColor.B-185)<16,"Missing main monitor fixture");
                    var rec=new Recorder(hub,scope);hub.Recorder=rec;rec.Show();
                    int cameraCount=await rec.InspectCameras();
                    Log("Camera selector UI entries  "+cameraCount);Verify(cameraCount>0,"No camera UI entries");
                    RenderView((FrameworkElement)rec.Content,At("camera-panel.png"));rec.DisableCamera();
                    string target=At("기본 모니터 UI.mp4");Media.Remove(target);
                    var task=rec.Capture(new RecordPlan(scope,target,30,false,true,Editable:true,Live:new LiveStyle(Zoom:2)),false,true);
                    await Task.Delay(840);bool started=rec.MarkSection();
                    RenderView((FrameworkElement)rec.Content,At("recorder-mark.png"));
                    await Task.Delay(680);rec.PauseOrResume();
                    for(int i=0;i<60&&!rec.IsPaused&&!task.IsCompleted;i++)await Task.Delay(100);
                    if(!rec.IsPaused){rec.Stop();await task;throw new Exception("Pause failed");}
                    fixture.Background=B("#14E546");await Task.Delay(850);
                    fixture.Background=B("#F28D42");await Task.Delay(135);
                    rec.PauseOrResume();await Task.Delay(840);bool ended=rec.MarkSection();
                    await Task.Delay(265);bool openAtEnd=rec.MarkSection();await Task.Delay(425);rec.Stop();
                    var done=await task.WaitAsync(TimeSpan.FromSeconds(20));hub.Hide();
                    Verify(done!=null&&File.Exists(target)&&hub.Recorder==null);
                    Verify(File.Exists(PointerTrack.FileAt(target)),"Missing pointer file");
                    Verify(PointerTrack.Read(target).All(p=>p.Valid()),"Invalid pointer samples");
                    Verify(new PointerTrack(PointerTrack.Read(target)).Zoomed,"Joined file lost the live zoom flag");
                    var probe=await VideoFile.Probe(target);Verify(probe.Duration>.25&&probe.Width==210&&probe.Height==160);
                    var marked=ClipStudio.RecordingPlan(probe,SceneLook.Default);
                    Verify(started&&ended&&openAtEnd&&marked.Regions?.Length==2&&marked.Region!.Length is >.65 and <2.2&&
                        Abs(marked.Regions![1].To-probe.Duration)<.01,"Recorded marks, pause and auto-close");
                    Log($"Range marks across pause: {marked.Region!.Length:F3}s, open section closed at {marked.Regions![1].To:F3}s");
                    var resultColor=Pixels.Pick(await probe.Still(.2,default),new(96,45));
                    Verify(Abs(resultColor.R-72)+Abs(resultColor.G-152)+Abs(resultColor.B-185)<38,"Wrong UI recording pixels");
                    var nextColor=Pixels.Pick(await probe.Still(probe.Duration-.24,default),new(96,45));
                    Verify(Abs(nextColor.R-242)+Abs(nextColor.G-141)+Abs(nextColor.B-66)<38,"UI recorded a still, not the screen change");
                    for(double t=.1;t<probe.Duration-.08;t+=.19){
                        var sampleColor=Pixels.Pick(await probe.Still(t,default),new(96,45));
                        Verify(sampleColor.G<200,"Paused green patch leaked");
                    }
                    Verify(PointerTrack.Read(target).Any(p=>p.Event==4&&p.Time>.05),"Missing pause boundary");
                    Log("Live area changed from "+resultColor+" to "+nextColor+" · pause omitted and edit track joined");
                    Log("Recorder UI start-stop and readback on primary  "+scope+"  "+probe.Duration+"s");
                    // Preserve the title-capture regression on the same controlled window.
                    var video=At("window-test.mp4");Media.Remove(video);
                    var opts=new List<string>{"-f","gdigrab","-framerate","10","-draw_mouse","0","-i","title="+fixture.Title,"-t","0.65"};
                    opts.AddRange(Media.VideoOptions(false,10));opts.Add(video);
                    using var timeout=new CancellationTokenSource(10000);
                    try{await Media.ConvertAsync(opts,timeout.Token);Verify(new FileInfo(video).Length>512);Log("Captured the generated test window with gdigrab");}
                    catch(Exception ex){Log("Live target encoder check failed · "+ex.Message);throw;}
                }
                fixture.Close();
                var full=Desktop.Screens;
                var frame=Pixels.Render(full.Width,full.Height,dc=>dc.DrawRectangle(B("#4898B9"),null,new(0,0,full.Width,full.Height)));
                var doc=new Document(frame);doc.Region=new Rect(125,118,290,150);
                hub.ShowEditor(doc,full,[],CaptureKind.Area,false);await Task.Delay(210);
                var ed=hub.Active!;var surface=ed.PointToScreen(new Point(ed.ActualWidth,ed.ActualHeight));
                Log("Monitor layout  "+full+"    WPF bottom right  "+surface);
                Verify(Abs(surface.X-full.Right)<4&&Abs(surface.Y-full.Bottom)<4,"Overlay extent mismatch");
                ed.Export(2);await Task.Delay(150);
                var pin=Application.Current.Windows.OfType<Pin>().Single(p=>p.IsVisible);
                Verify(pin.Topmost&&pin.IsVisible,"Pin");Log("Topmost pin visible");pin.Close();
                Verify(sampled,"The synthetic surface was not available to CopyFromScreen");
                Verify(hub.ShortcutCount+hub.FallbackCount==7,"Incomplete action bindings");
                if(hub.FallbackCount>0)Log("BLOCKED  Global hotkeys excluded from test pass count. Local bindings installed for "+hub.FallbackCount+" commands.");
            }catch(Exception e){caught=e;}
            finally{
                if(fixture.IsVisible)fixture.Close();
                foreach(var w in Application.Current.Windows.Cast<Window>().Where(x=>x!=hub&&x.IsVisible).ToList())w.Close();
                hub.CloseFixture();pump.Continue=false;
            }
        }
        Dispatcher.CurrentDispatcher.BeginInvoke(Start);Dispatcher.PushFrame(pump);
        if(caught!=null)throw caught;
    }
}
