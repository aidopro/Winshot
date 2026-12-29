namespace Winshot;
internal record AudioSource(string FilePath,int SampleRate,int Channels,string Format,double Gain=1);
static class Media {
    internal static string Missing=>Tr("녹화와 동영상 내보내기에는 FFmpeg가 필요합니다. FFmpeg를 설치한 뒤 Winshot을 다시 실행하세요.");
    internal static string? Encoder {
        get{
            string[] locations=[Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WinGet","Links"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"ffmpeg","bin"),@"C:\ffmpeg\bin",
                ..(Environment.GetEnvironmentVariable("PATH")??"").Split(';',StringSplitOptions.RemoveEmptyEntries)];
            foreach(string value in locations){
                string dir=value.Trim().Trim('"');
                if(!Path.IsPathFullyQualified(dir)||dir.StartsWith(@"\"))continue;
                var file=Path.Combine(dir,"ffmpeg.exe");if(File.Exists(file))return file;
            }
            return null;
        }
    }
    internal static bool Available=>Encoder!=null;
    internal static string Num(double v)=>v.ToString("0.###",CultureInfo.InvariantCulture);
    internal static Process Run(IEnumerable<string> args,bool output=false,string? cwd=null){
        var s=new ProcessStartInfo(Encoder??throw new InvalidOperationException(Missing)){CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=output,RedirectStandardError=true,StandardErrorEncoding=Encoding.UTF8};
        if(cwd!=null)s.WorkingDirectory=cwd;
        foreach(var arg in new[]{"-hide_banner","-loglevel","error","-n"}.Concat(args))s.ArgumentList.Add(arg);
        return Process.Start(s)??throw new InvalidOperationException(Tr("FFmpeg를 시작할 수 없습니다."));
    }
    public static async Task ConvertAsync(List<string> args,CancellationToken ct=default){
        using var p=Run(args);var errors=p.StandardError.ReadToEndAsync();
        using var abort=ct.Register(()=>{try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}});
        await p.WaitForExitAsync();ct.ThrowIfCancellationRequested();
        string err=await errors;if(p.ExitCode!=0)throw new InvalidOperationException(Tr("영상 변환에 실패했습니다.\n")+err[..Min(500,err.Length)]);
    }
    public static async Task Mix(string raw,List<AudioSource> tracks,string tmp){
        var args=new List<string>{"-i",raw};foreach(var t in tracks)args.AddRange(["-f",t.Format,"-ar",t.SampleRate.ToString(),"-ac",t.Channels.ToString(),"-i",t.FilePath]);
        var filters=string.Concat(tracks.Select((t,i)=>$"[{i+1}:a]aresample=48000,aformat=channel_layouts=stereo,volume={Num(Clamp(t.Gain,0,2))}[a{i}];"));
        filters+=string.Concat(tracks.Select((_,i)=>$"[a{i}]"))+$"amix=inputs={tracks.Count}:duration=longest:normalize=1,apad[a]";
        args.AddRange(["-filter_complex",filters,"-map","0:v","-map","[a]","-c:v","copy","-c:a","aac","-b:a","192k","-shortest","-movflags","+faststart",tmp]);
        await ConvertAsync(args);
    }
    internal static List<string> VideoOptions(bool gif,int fps){
        if(gif)return ["-an","-vf",$"fps={fps},split[x][y];[x]palettegen=stats_mode=single[p];[y][p]paletteuse=new=1","-loop","0"];
        return ["-vf","pad=ceil(iw/2)*2:ceil(ih/2)*2","-c:v","libx264","-preset","ultrafast","-crf","18","-pix_fmt","yuv420p","-movflags","+faststart"];
    }
    internal static string Temporary(string path,string ext)=>Path.Combine(Path.GetDirectoryName(path)!,".winshot-"+Guid.NewGuid().ToString("N")+ext);
    internal static void Remove(string? file){if(file!=null&&File.Exists(file))try{File.Delete(file);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}}
}

internal record RecordPlan(DRect Area,string Target,int Fps=30,bool Gif=false,bool Pointer=true,
                           double? Speaker=null,double? Microphone=null,CameraChoice? Camera=null,bool Compatible=false,bool Editable=false,bool ShowKeys=false,bool SeparateCamera=false,LiveStyle? Live=null,
                           int Obs=0,int Port=LiveRelay.Port,FrameBox[]? FixedMasks=null,Action<BitmapSource>? Monitor=null,Func<bool>? Blank=null,
                           LiveMaskOptions? AutoMasks=null,bool MosaicFixed=false);
internal record Recorded(string Path,string Notice,bool Compatible,string? Project=null,string? Layer=null);
internal static class VideoCapture {
    static List<string> Arguments(RecordPlan plan,string path,bool pipe){
        var r=plan.Area;
        var args=new List<string>{"-nostats","-stats_period","0.25","-progress","pipe:1"};
        if(pipe)args.AddRange(["-f","rawvideo","-pixel_format","bgra","-use_wallclock_as_timestamps","1"]);
        else args.AddRange(["-f","gdigrab","-draw_mouse",plan.Pointer?"1":"0","-offset_x",r.X.ToString(),"-offset_y",r.Y.ToString()]);
        args.AddRange(["-framerate",plan.Fps.ToString(),"-video_size",$"{r.Width}x{r.Height}","-i",pipe?"pipe:0":"desktop"]);
        args.AddRange(Media.VideoOptions(plan.Gif,plan.Fps));
        if(!plan.Gif)args.AddRange(["-fps_mode","cfr","-r",plan.Fps.ToString()]);
        if(plan.Obs!=0&&args.IndexOf("-movflags") is int k&&k>=0)args.RemoveRange(k,2);
        LiveRelay.Output(args,plan,path);return args;
    }
    static async Task Encode(RecordPlan plan,string path,bool pipe,WebcamFeed? camera,Action<string> status,CancellationToken stop,LivePointer? overlay){
        using var proc=Media.Run(Arguments(plan,path,pipe),true,plan.Obs==1?Path.GetDirectoryName(path):null);
        using var cts=CancellationTokenSource.CreateLinkedTokenSource(stop);
        var errors=proc.StandardError.ReadToEndAsync();
        bool began=false;
        async Task ReadProgress(){
            while(await proc.StandardOutput.ReadLineAsync() is string line){
                if(!began&&line.StartsWith("frame=")&&int.TryParse(line.AsSpan(6),out int num)&&num>0){
                    began=true;status("START|"+(plan.Obs==2?Tr("OBS 송출 중"):plan.Obs==1?Tr("녹화 중 · OBS"):plan.Live?.Zoom>1?Tr("녹화 중 · 클릭 줌"):pipe?Tr("호환 녹화 중"):Tr("녹화 중")));
                }
            }
        }
        var progress=ReadProgress();
        var sending=pipe?Task.Run(()=>DesktopFrames.Send(proc.StandardInput.BaseStream,plan,camera,cts.Token,overlay)):Task.CompletedTask;
        var exit=proc.WaitForExitAsync();
        var stopped=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var token=cts.Token.Register(()=>stopped.TrySetResult());
        try{
            var startup=Task.Delay(12000);
            var ended=await Task.WhenAny(exit,stopped.Task,pipe?sending:exit,startup);
            if(ended==startup&&began)ended=await Task.WhenAny(exit,stopped.Task,pipe?sending:exit);
            bool timeout=ended==startup&&!began;
            cts.Cancel();
            if(!pipe&&!proc.HasExited){
                try{proc.StandardInput.WriteLine("q");proc.StandardInput.Flush();}catch(IOException){}
            }
            if(await Task.WhenAny(exit,Task.Delay(10000))!=exit){
                proc.Kill();await exit;throw new IOException(Tr("녹화 파일을 닫는 시간이 초과됐습니다."));
            }
            await progress;
            string message=(await errors).Trim();
            try{await sending;}catch(IOException)when(message.Length>0){}
            if(timeout||proc.ExitCode!=0||(plan.Obs==2?!began:!File.Exists(path)||new FileInfo(path).Length<100))
                throw new IOException(timeout?Tr("녹화 입력이 12초간 응답하지 않았습니다."):
                    message.Length>0?message[..Min(550,message.Length)]:Tr("영상 프레임이 저장되지 않았습니다. 저장 폴더와 사용 가능한 용량을 확인하세요."));
            if(!stop.IsCancellationRequested&&!pipe)throw new IOException(Tr("녹화 프로그램이 예기치 않게 종료되었습니다. ")+message[..Min(400,message.Length)]);
        }finally{
            cts.Cancel();
            if(!proc.HasExited){proc.Kill();await proc.WaitForExitAsync();}
            try{await sending;}catch{}
        }
    }
    internal static async Task<Recorded> Run(RecordPlan plan,Action<string> update,CancellationToken stop,bool testCamera=false,LivePointer? overlay=null,nint bar=0,Action<PointerRecorder?>? recordTrack=null){
        if(!Media.Available)throw new InvalidOperationException(Media.Missing);
        if(plan.Area.Width<32||plan.Area.Height<32||!Desktop.Screens.Contains(plan.Area))
            throw new InvalidOperationException(Tr("화면 배치가 변경됐습니다. 녹화할 영역을 다시 선택하세요."));
        if(plan.Live?.Zoom>1&&overlay?.Lens==null)throw new InvalidOperationException(Tr("실시간 줌을 시작할 수 없습니다."));
        if(plan.FixedMasks?.Any(b=>!b.Valid())==true)throw new InvalidOperationException(Tr("방송 가림 영역을 확인하세요."));
        if(plan.AutoMasks is {} liveMask&&(liveMask.Fields==0&&!liveMask.Faces||liveMask.Block is <6 or >64))
            throw new InvalidOperationException(Tr("얼굴이나 개인정보 항목을 하나 이상 선택하세요."));
        if(plan.Obs==2){
            using var source=plan.Camera==null?null:await WebcamFeed.Open(plan.Camera,stop,testCamera);
            await Encode(plan,"",true,source,update,stop,overlay);
            return new Recorded("","",true);
        }
        string ext=plan.Gif?".gif":".mp4";
        var raw=Media.Temporary(plan.Target,ext);var mix=Media.Temporary(plan.Target,ext);
        var notes=new List<string>();
        var tracks=new List<(AudioTrack Track,double Gain,string Name)>();
        // At low GIF rates gdigrab can continue probing after a stop request.
        // Feed only frames obtained before Stop, then signal EOF immediately.
        bool keep=false,pipe=plan.Compatible||plan.Camera!=null||plan.Gif||plan.Live?.Zoom>1||plan.Obs!=0||plan.FixedMasks?.Length>0||plan.AutoMasks!=null;
        WebcamFeed? camera=null;
        PointerRecorder? pointer=null;
        bool separate=plan.SeparateCamera&&plan.Camera!=null&&!plan.Gif;
        using var cameraStop=CancellationTokenSource.CreateLinkedTokenSource(stop);
        string layer=Media.Temporary(plan.Target,".mp4");
        Task? savingCamera=null;
        bool editable=plan.Pointer&&plan.Editable&&!plan.Gif;
        void StartPointer(){
            if(!editable)return;
            pointer?.Dispose();pointer=new(plan.Area,plan.ShowKeys?name=>update("KEY|"+name):null,plan.Live!=null,
                (p,button)=>{overlay?.RecordedClick(p,button);update("CLICK|");},bar,plan.Live?.Zoom>1);
            recordTrack?.Invoke(pointer);
        }
        if(editable&&plan.Live==null)plan=plan with{Pointer=false};
        async Task StartAudio(bool pc,double? level){
            if(level==null||plan.Gif)return;
            string name=pc?Tr("PC 소리"):Tr("마이크");
            var t=new AudioTrack(Media.Temporary(plan.Target,".pcm"),pc);
            try{await t.Started.WaitAsync(TimeSpan.FromSeconds(6),stop);tracks.Add((t,level.Value,name));}
            catch(Exception e){
                t.Stop();try{await t.Ended;}catch{}Media.Remove(t.FilePath);
                stop.ThrowIfCancellationRequested();
                notes.Add(name+Tr(" 장치를 열 수 없어 이 소리는 제외했습니다. ")+e.Message);
                update(name+Tr(" 연결 실패 · 화면 녹화 계속"));
            }
        }
        try{
            using(var stream=new FileStream(raw,FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){}
            if(plan.Camera!=null){
                update(Tr("카메라 연결 중"));
                camera=await WebcamFeed.Open(plan.Camera,stop,testCamera);
            }
            await StartAudio(true,plan.Speaker);await StartAudio(false,plan.Microphone);
            stop.ThrowIfCancellationRequested();
            var start=Stopwatch.StartNew();
            using var stopPointer=stop.Register(()=>pointer?.Dispose());
            StartPointer();
            if(separate)savingCamera=camera!.SaveLayer(layer,cameraStop.Token);
            try{await Encode(plan,raw,pipe,separate?null:camera,update,stop,overlay);}
            catch(IOException)when(!pipe&&!stop.IsCancellationRequested&&start.Elapsed.TotalSeconds<14&&(!File.Exists(raw)||new FileInfo(raw).Length<500)){
                update(Tr("호환 방식으로 다시 시작 중"));pipe=true;Media.Remove(raw);
                StartPointer();await Encode(plan,raw,true,null,update,stop,overlay);
            }
            pointer?.Dispose();recordTrack?.Invoke(null);keep=true;
            foreach(var item in tracks)item.Track.Stop();
            if(camera is {Lost:true})notes.Add(Tr("녹화 도중 웹캠 연결이 끊어졌습니다."));
            cameraStop.Cancel();
            if(savingCamera!=null){
                try{await savingCamera;}
                catch(Exception e){separate=false;notes.Add(Tr("웹캠 분리 저장 실패  ")+e.Message);}
            }
            camera?.Dispose();camera=null;
            var valid=new List<AudioSource>();
            foreach(var item in tracks){
                var t=item.Track;
                try{
                    await t.Ended;
                    if(new FileInfo(t.FilePath).Length>0)valid.Add(new(t.FilePath,t.SampleRate,t.Channels,t.Format,item.Gain));
                }catch(Exception e){notes.Add(item.Name+Tr(" 녹음을 완료하지 못했습니다. ")+e.Message);}
            }
            string selected=raw;
            if(valid.Count>0){
                update(Tr("소리 합치는 중"));
                try{await Media.Mix(raw,valid,mix);selected=mix;}
                catch(Exception e){notes.Add(Tr("소리를 합칠 수 없어 영상을 무음으로 저장했습니다. ")+e.Message);}
            }
            update(Tr("저장 중"));
            try{File.Move(selected,plan.Target,true);}
            catch(Exception e)when(e is UnauthorizedAccessException or IOException){
                if(selected==mix){keep=false;mix="";}
                throw new IOException(Tr("선택한 파일로 저장할 수 없어 복구용 영상을 보존했습니다.\n")+selected+"\n"+e.Message);
            }
            keep=false;
            if(pointer!=null){
                try{pointer.Save(plan.Target,(await VideoFile.Probe(plan.Target)).Duration);}
                catch(Exception e){notes.Add(Tr("화면은 저장했지만 포인터 파일을 저장하지 못했습니다. ")+e.Message);}
            }
            string? project=null,ownedLayer=null;
            if(separate){
                string prefix=Path.Combine(Path.GetDirectoryName(plan.Target)!,Path.GetFileNameWithoutExtension(plan.Target));
                if(File.Exists(prefix+".camera.mp4")||File.Exists(prefix+".winshot"))prefix+="-"+Guid.NewGuid().ToString("N")[..8];
                var file=prefix+".camera.mp4";
                try{
                    File.Move(layer,file,false);ownedLayer=file;
                    var setup=plan.Camera!;
                    var style=new SceneLook(CamSize:setup.Size,CamCircle:setup.Circle,CamCorner:new[]{8,6,2,0}[setup.Position]);
                    var movie=ClipStudio.RecordingPlan(await VideoFile.Probe(plan.Target),style,file);
                    movie.Save(prefix+".winshot");project=prefix+".winshot";
                }catch(Exception e){notes.Add(Tr("카메라 프로젝트를 연결하지 못했습니다. ")+e.Message+(File.Exists(file)?Tr("\n웹캠 영상  ")+file:""));}
            }
            return new(plan.Target,string.Join("\n",notes),pipe,project,ownedLayer);
        }finally{
            pointer?.Dispose();recordTrack?.Invoke(null);
            cameraStop.Cancel();if(savingCamera!=null)try{await savingCamera;}catch{}
            Media.Remove(layer);camera?.Dispose();
            foreach(var item in tracks){item.Track.Stop();try{await item.Track.Ended;}catch{}Media.Remove(item.Track.FilePath);}
            if(!keep)Media.Remove(raw);Media.Remove(mix);
        }
    }
}

sealed partial class Recorder : Window {
    readonly Hub hub;
    readonly DRect region;
    readonly TextBlock timer=Txt("00:00",17,"#FFFFFF",true);
    readonly TextBlock state=Txt(Tr("녹화 준비"),13,"#BFD9FF",true);
    readonly TextBlock help=Txt("",12,"#C2CCDD");
    static ComboBox Choice(string[] labels,int initial,int width)=>new(){ItemsSource=labels,SelectedIndex=initial,Height=31,Width=width,VerticalContentAlignment=VerticalAlignment.Center,FontFamily=Korean};
    static CheckBox Option(string name,bool initial=false)=>new(){Content=name,IsChecked=initial,Foreground=Brushes.White,FontFamily=Korean,VerticalContentAlignment=VerticalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    readonly ComboBox codec=Choice(["MP4","GIF"],0,88),fps=Choice(["15 fps","30 fps","60 fps","120 fps"],1,91);
    readonly ComboBox devices=Choice([], -1,222),corner=Choice([Tr("오른쪽 아래"),Tr("왼쪽 아래"),Tr("오른쪽 위"),Tr("왼쪽 위")],0,122),size=Choice(["16%","24%","32%","40%"],1,74);
    readonly CheckBox mic=Option(Tr("마이크")),system=Option(Tr("PC 소리")),cursor=Option(Tr("마우스 포인터"),true),compat=Option(Tr("호환 모드"));
    readonly CheckBox camera=Option(Tr("웹캠")),mirror=Option(Tr("좌우 반전"),true),circle=Option(Tr("원형"),true);
    readonly CheckBox editable=Option(Tr("포인터 분리 · 자동 줌"),true),showKeys=Option(Tr("키스트로크")),separate=Option(Tr("웹캠 분리 저장  ·  편집 중 위치와 크기 변경"));
    readonly CheckBox live=Option(Tr("라이브 포인터"));
    readonly ComboBox motion=Choice(LiveStyle.Styles,1,133),tone=Choice(LiveStyle.Colors,0,85);
    readonly TextBlock counter=Txt("",12,"#7CD3FF",true);
    readonly TextBlock badge=Txt(Tr("키 표시 켜짐"),13,"#FFD690",true);
    readonly DispatcherTimer keyTimer=new(){Interval=TimeSpan.FromSeconds(1.4)};
    readonly StackPanel setup,cameraPanel;
    readonly Button primary,checkCam,cancel;
    static Slider Level()=>new(){Minimum=0,Maximum=150,Value=100,TickFrequency=5,IsSnapToTickEnabled=true,Width=195,IsEnabled=false};
    readonly Slider voiceLevel=Level(),systemLevel=Level();
    readonly DispatcherTimer ticker=new(){Interval=TimeSpan.FromMilliseconds(200)};
    readonly Stopwatch clock=new();
    CancellationTokenSource? stop;
    bool loading;
    static Border Rule()=>Gap(new Border{Height=1,Background=B("#393D45")},0,13,0,13);
    internal Recorder(Hub owner,DRect area){
        this.hub=owner;region=area;Title=Tr("Winshot  ·  화면 녹화");WindowStyle=WindowStyle.None;
        ClipStudio.NativeStyle(this);
        DarkChoices(codec,fps,devices,corner,size,motion,tone);
        live.IsChecked=owner.Presenting;motion.SelectedIndex=owner.Presentation.Mode;tone.SelectedIndex=owner.Presentation.Hue;
        ResizeMode=ResizeMode.NoResize;SizeToContent=SizeToContent.WidthAndHeight;Topmost=true;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=B(Dark);FontFamily=Korean;
        primary=Btn(Tr("녹화 시작"),()=>{if(stop!=null)Stop();else Start();},"Ctrl + Alt + R","#DE4051","#FFFFFF",110,37);
        pause=Btn(Tr("일시 정지"),PauseOrResume,Tr("MP4 녹화 잠시 멈추기 · 계속 녹화"),Slate,"#FFFFFF",93,37);
        mark=Btn(Tr("구간 시작"),()=>MarkSection(),Tr("녹화 도중 중요한 구간 표시"),Slate,"#FFFFFF",91,37);
        mark.IsEnabled=false;
        pause.Visibility=mark.Visibility=Visibility.Collapsed;
        cancel=Btn(Tr("닫기"),Close,"",Slate,"#FFFFFF",68,37);
        checkCam=Btn(Tr("미리보기"),Preview,Tr("선택한 카메라 영상 확인"),Slate,"#FFFFFF",87,32);
        var title=Row(Glyph("Video","#FF7583",22),Gap(state,8),Gap(timer,20),Gap(counter,12));
        Drag(this,title);
        StackPanel SoundRow(CheckBox item,Slider vol){
            item.Width=105;var number=Txt("100%",12,"#D1DDFA");
            vol.ValueChanged+=(_,_)=>number.Text=vol.Value+"%";
            item.Checked+=(_,_)=>vol.IsEnabled=true;item.Unchecked+=(_,_)=>vol.IsEnabled=false;
            return Row(item,vol,Gap(number,12));
        }
        cameraPanel=Col(Gap(Row(devices,Gap(checkCam,9),Gap(Btn("↻",ListDevices,Tr("카메라 다시 찾기"),Slate,"#FFFFFF",35,32),6)),0,12),
            Gap(Row(corner,Gap(size,9),Gap(circle,12),Gap(mirror,12)),0,10),Gap(separate,0,12));
        cameraPanel.Visibility=Visibility.Collapsed;
        camera.Checked+=(_,_)=>{cameraPanel.Visibility=Visibility.Visible;ListDevices();};
        camera.Unchecked+=(_,_)=>{cameraPanel.Visibility=Visibility.Collapsed;help.Text=Tr("웹캠과 오디오는 선택할 때만 녹화됩니다.");};
        var trackHint=Txt("",12,"#B4C9EC");trackHint.Width=358;
        codec.SelectionChanged+=(_,_)=>{
            bool gif=codec.SelectedIndex==1;fps.ItemsSource=gif?new[]{"5 fps","10 fps","15 fps"}:new[]{"15 fps","30 fps","60 fps","120 fps"};
            fps.SelectedIndex=1;mic.IsEnabled=system.IsEnabled=!gif;
            if(gif)mic.IsChecked=system.IsChecked=false;
            editable.IsEnabled=!gif&&cursor.IsChecked==true;separate.IsEnabled=!gif;Hint();
        };
        var controls=LiveSettings(Hint);
        void Hint(){
            UpdateLiveSettings();
            live.IsEnabled=cursor.IsChecked==true;
            if(!live.IsEnabled)live.IsChecked=false;
            bool on=live.IsChecked==true;
            tone.IsEnabled=motion.IsEnabled=on;
            editable.Content=liveZoom.IsChecked==true?Tr("클릭 기록 · 구간 표시"):on?Tr("클릭 기록 · 자동 줌"):Tr("포인터 분리 · 자동 줌");
            showKeys.IsEnabled=editable.IsEnabled&&editable.IsChecked==true;
            if(!showKeys.IsEnabled)showKeys.IsChecked=false;
            trackHint.Text=OnlyLive?Tr("방송 전용입니다. 파일을 저장하지 않습니다. OBS에는 설정한 효과가 적용된 영상만 전달됩니다."):
                liveZoom.IsChecked==true?Tr("줌은 녹화본과 OBS 출력에 바로 적용됩니다. 원본 배율로 되돌릴 수 없습니다. 클릭 기록을 켜면 구간 표시가 가능합니다."):on?Tr("실시간 효과와 마우스가 영상에 찍혀 나중에 지울 수 없습니다. ")+
                (showKeys.IsEnabled?Tr("클릭과 표시한 구간을 .winptr에 저장합니다. 키 표시는 지정 단축키만 기록합니다."):Tr("클릭 위치를 별도로 저장하지 않습니다.")):
                showKeys.IsEnabled?
                Tr("마우스·글자 커서 위치를 .winptr에 저장합니다. 키 표시를 켜면 Ctrl+C 등 지정 단축키와 이동 키만 추가됩니다. 녹화 도중 ‘구간 시작’과 ‘구간 끝’을 누르면 선택한 시간을 따로 저장합니다."):
                cursor.IsChecked==true?Tr("마우스가 영상에 바로 찍힙니다. 추후 변경이나 자동 줌은 지원하지 않습니다."):Tr("포인터와 이동 정보를 저장하지 않습니다.");
        }
        live.Click+=(_,_)=>Hint();editable.Click+=(_,_)=>Hint();editable.IsEnabledChanged+=(_,_)=>Hint();
        cursor.Click+=(_,_)=>{editable.IsEnabled=codec.SelectedIndex==0&&cursor.IsChecked==true;Hint();};Hint();
        if(owner.OpenLiveSetup){owner.OpenLiveSetup=false;live.IsChecked=liveZoom.IsChecked=true;Hint();}
        help.Width=360;help.Text=Tr("웹캠과 오디오는 선택할 때만 녹화됩니다.");
        compat.ToolTip=Tr("녹화가 시작되지 않거나 화면이 검게 나올 때 켜세요.");
        setup=Col(Gap(Txt(Trf("선택 영역   {0} × {1} px",area.Width,area.Height),13,"#C5D4EB"),0,10),Rule(),
            Row(codec,Gap(fps,8),Gap(cursor,16)),Gap(Row(live,Gap(motion,17),Gap(tone,7)),0,11),controls,Gap(Row(editable,Gap(showKeys,27)),0,12),Gap(trackHint,0,6),Rule(),SoundRow(system,systemLevel),Gap(SoundRow(mic,voiceLevel),0,11),Rule(),
            Row(camera,Gap(compat,70)),cameraPanel,Gap(help,0,13),Rule());
        var buttons=Row(cancel,Gap(mark,0,0,8),pause,Gap(primary,9));buttons.HorizontalAlignment=HorizontalAlignment.Right;
        badge.Visibility=Visibility.Collapsed;
        keyTimer.Tick+=(_,_)=>{keyTimer.Stop();badge.Text=Tr("키 표시 켜짐");};
        var options=new ScrollViewer{Content=setup,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=Max(210,SystemParameters.WorkArea.Height-180)};
        Content=Box(Col(title,Gap(badge,0,7),Gap(LiveMonitor(),0,3),Gap(options,0,2),Gap(buttons,0,11)),17,"#191A20");
        SizeChanged+=(_,_)=>{
            if(stop!=null||!IsVisible||PresentationSource.FromVisual(this)?.CompositionTarget is not {} target)return;
            var screen=Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle).WorkingArea;
            var work=Rect.Transform(new Rect(screen.Left,screen.Top,screen.Width,screen.Height),target.TransformFromDevice);
            options.MaxHeight=Max(210,work.Height-160);
            if(double.IsFinite(Top))Top=Clamp(Top,work.Top,Max(work.Top,work.Bottom-ActualHeight-4));
        };
        ClipStudio.Theme((FrameworkElement)Content);
        SourceInitialized+=(_,_)=>allowPreview=Desktop.SetWindowDisplayAffinity(new WindowInteropHelper(this).Handle,0x11);
        ticker.Tick+=(_,_)=>timer.Text=clock.Elapsed.ToString(clock.Elapsed.TotalHours>=1?@"hh\:mm\:ss":@"mm\:ss");
        Closing+=(_,e)=>{if(stop!=null){e.Cancel=true;Stop();}};
        Closed+=(_,_)=>{ticker.Stop();hub.Recorder=null;hub.Bring();};
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){if(stop!=null)Stop();else Close();e.Handled=true;}};
    }
    internal async Task<int> InspectCameras(){
        camera.IsChecked=true;
        for(int i=0;loading&&i<100;i++)await Task.Delay(100);
        UpdateLayout();
        return devices.Items.Count;
    }
    internal void DisableCamera()=>camera.IsChecked=false;
    async void ListDevices(){
        if(loading)return;
        loading=true;checkCam.IsEnabled=false;help.Text=Tr("Windows의 카메라 목록을 읽고 있습니다.");
        try{
            var list=await WebcamFeed.Devices();
            devices.ItemsSource=list;devices.SelectedIndex=list.Length>0?0:-1;checkCam.IsEnabled=list.Length>0;
            help.Text=list.Length==0?Tr("웹캠이 없습니다. 연결한 다음 ↻를 누르세요."):Tr("미리보기 또는 녹화 시작을 눌러야 카메라가 켜집니다.");
        }catch(Exception e){help.Text=e.Message;}
        finally{loading=false;}
    }
    CameraChoice? SelectedCamera()=>!camera.IsChecked.GetValueOrDefault()||devices.SelectedItem is not string name?null:
        new(name,corner.SelectedIndex,16+8*size.SelectedIndex,circle.IsChecked==true,mirror.IsChecked==true);
    async void Preview(){
        var choice=SelectedCamera();if(choice==null||stop!=null)return;
        using var ct=new CancellationTokenSource();
        var picture=new Image{Width=384,Height=216,Stretch=Stretch.UniformToFill};
        var note=Txt(Tr("카메라 연결 중…"),13,"#E1E7EF");note.MaxWidth=370;
        var dlg=new Window{Owner=this,Title=Tr("Winshot  ·  웹캠 미리보기"),Background=B(Dark),WindowStartupLocation=WindowStartupLocation.CenterOwner,
            SizeToContent=SizeToContent.WidthAndHeight,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false};
        var tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(70)};
        WebcamFeed? feed=null;
        dlg.Content=Box(Col(Box(picture,0,"#090A0D"),Gap(note,0,12,0,12),Btn(Tr("미리보기 종료"),dlg.Close,"",Accent,"#FFFFFF")),14,Dark);
        dlg.Loaded+=async(_,_)=>{
            try{
                var opened=await WebcamFeed.Open(choice,ct.Token);
                if(!dlg.IsVisible){opened.Dispose();return;}
                feed=opened;note.Text=choice.Device+Tr("  ·  영상은 저장되지 않습니다.");
                tick.Tick+=(_,_)=>{if(feed.Lost){tick.Stop();picture.Source=null;note.Text=Tr("카메라 연결이 끊겼습니다.");}else picture.Source=feed.Preview();};
                tick.Start();
            }catch(Exception e){if(dlg.IsVisible)note.Text=e.Message;}
        };
        dlg.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)dlg.Close();};
        dlg.Closed+=(_,_)=>{ct.Cancel();tick.Stop();feed?.Dispose();picture.Source=null;};
        dlg.ShowDialog();
    }
    internal void Stop(){
        if(stop==null||stop.IsCancellationRequested)return;
        state.Text=Tr("마무리 중");primary.IsEnabled=pause.IsEnabled=mark.IsEnabled=false;stop.Cancel();
    }
    async void Start(){
        bool gif=codec.SelectedIndex==1;
        var choice=SelectedCamera();
        if(camera.IsChecked==true&&choice==null){help.Text=Tr("카메라를 선택하거나 웹캠을 꺼 주세요.");return;}
        var ext=gif?".gif":".mp4";
        var dlg=new Microsoft.Win32.SaveFileDialog{FileName="Winshot_"+DateTime.Now.ToString("yyyyMMdd_HHmmss"),DefaultExt=ext,Filter=gif?Tr("GIF 파일|*.gif"):Tr("MP4 동영상|*.mp4")};
        if(outputMode.SelectedIndex>0&&Port==0){help.Text=Tr("1024부터 65535 사이의 포트 번호를 입력하세요.");return;}
        if(!OnlyLive&&dlg.ShowDialog(this)!=true)return;
        var plan=new RecordPlan(region,OnlyLive?"":dlg.FileName,(gif?new[]{5,10,15}:new[]{15,30,60,120})[Max(0,fps.SelectedIndex)],gif,cursor.IsChecked==true,
            system.IsChecked==true?systemLevel.Value*.01:null,mic.IsChecked==true?voiceLevel.Value*.01:null,choice,compat.IsChecked==true,editable.IsEnabled&&editable.IsChecked==true,showKeys.IsEnabled&&showKeys.IsChecked==true,separate.IsEnabled&&separate.IsChecked==true&&choice!=null,
            SelectedLive(),outputMode.SelectedIndex,Port,fixedMasks,AutoMasks:SelectedMasks(),MosaicFixed:true);
        await Capture(plan,true);
    }
    internal async Task<Recorded?> Capture(RecordPlan plan,bool notify,bool fixture=false){
        if(stop!=null)return null;
        var left=Left;var top=Top;bool saved=false;
        plan=BeginMonitor(plan);
        int clicks=0;counter.Text=plan.Editable?Tr("클릭 0"):"";
        stop=new();setup.Visibility=cancel.Visibility=Visibility.Collapsed;primary.Content=plan.Obs==2?Tr("송출 정지"):Tr("녹화 정지");state.Text=Tr("시작 중");
        pause.Content=Tr("일시 정지");pause.Visibility=plan.Gif||plan.Obs==2?Visibility.Collapsed:Visibility.Visible;pause.IsEnabled=false;
        inRange=false;regionCount=0;mark.Content=Tr("구간 시작");mark.Background=B(Slate);mark.IsEnabled=false;
        mark.Visibility=plan.Editable&&!plan.Gif?Visibility.Visible:Visibility.Collapsed;
        badge.Visibility=plan.ShowKeys?Visibility.Visible:Visibility.Collapsed;
        TaskbarItemInfo.ProgressState=System.Windows.Shell.TaskbarItemProgressState.Indeterminate;
        Left=SystemParameters.WorkArea.Right-(plan.Editable||broadcastPreview.IsVisible?390:304);Top=SystemParameters.WorkArea.Top+16;
        void Status(string message){
            if(!Dispatcher.CheckAccess()){Dispatcher.BeginInvoke(()=>Status(message));return;}
            if(stop==null)return;
            if(message=="CLICK|"){counter.Text=Tr("클릭 ")+(++clicks);return;}
            if(message.StartsWith("KEY|")){badge.Text=Tr("키 표시   ")+message[4..];keyTimer.Stop();keyTimer.Start();return;}
            bool began=message.StartsWith("START|",StringComparison.Ordinal);
            state.Text=began?message[6..]:message;
            if(began&&resuming==null&&!stop.IsCancellationRequested){clock.Start();ticker.Start();pause.IsEnabled=!plan.Gif&&plan.Obs!=2;}
        }
        bool resumeLive=hub.SuspendLive();
        try{
            Recorded result;
            try{await Task.Delay(350,stop.Token);result=await RunSession(plan,Status,stop.Token,fixture);}
            finally{hub.ResumeLive(resumeLive);}
            ticker.Stop();keyTimer.Stop();clock.Stop();saved=true;
            TaskbarItemInfo.ProgressState=System.Windows.Shell.TaskbarItemProgressState.None;
            EndMonitor();
            if(!notify||plan.Obs==2)return result;
            primary.IsEnabled=false;state.Text=Tr("저장 완료");
            var notice=string.IsNullOrEmpty(result.Notice)?"":result.Notice+"\n\n";
            if(!plan.Gif&&(plan.Editable||result.Project!=null)){
                if(notice.Length>0)Msg(notice,this);
                Hide();ClipStudio.Open(hub,result.Project??result.Path);
            }
            else if(plan.Gif)Msg(notice+Tr("저장했습니다.\n")+result.Path,this);
            else if(MessageBox.Show(this,notice+Tr("저장했습니다.\n")+result.Path+Tr("\n\n영상 편집기를 열까요?"),"Winshot",MessageBoxButton.YesNo,MessageBoxImage.Information)==MessageBoxResult.Yes){
                Hide();ClipStudio.Open(hub,result.Path);
            }
            return result;
        }catch(OperationCanceledException){return null;}
        catch(Exception e){
            if(!notify)throw;
            if(!plan.Compatible)compat.IsChecked=true;
            Msg(Tr("녹화를 마치지 못했습니다.\n")+e.Message+Tr("\n\n장치 선택과 저장 폴더를 확인하고 호환 모드에서 다시 시도하세요."),this);
            return null;
        }finally{
            TaskbarItemInfo.ProgressState=System.Windows.Shell.TaskbarItemProgressState.None;
            EndMonitor();counter.Text="";mark.Visibility=pause.Visibility=Visibility.Collapsed;keyTimer.Stop();badge.Visibility=Visibility.Collapsed;ticker.Stop();clock.Reset();stop.Dispose();stop=null;
            if(saved)Close();
            else{
                Left=left;Top=top;timer.Text="00:00";state.Text=Tr("녹화 준비");primary.IsEnabled=true;UpdateLiveSettings();
                setup.Visibility=cancel.Visibility=Visibility.Visible;
            }
        }
    }
}
