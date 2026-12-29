namespace Winshot;
using System.Text.Json;
using System.Text.Json.Serialization;

internal record FrameBox(double X,double Y,double Width,double Height){
    public DRect Pixels(int w,int h){
        int x=Clamp((int)Floor(X*w),0,w-2),y=Clamp((int)Floor(Y*h),0,h-2);
        return new DRect(x,y,Clamp((int)Ceiling((X+Width)*w)-x,2,w-x),Clamp((int)Ceiling((Y+Height)*h)-y,2,h-y));
    }
    public bool Valid()=>X>=0&&Y>=0&&Width>0&&Height>0&&X+Width<=1.0001&&Y+Height<=1.0001;
}
internal record VideoFile(string Path,int Width,int Height,double Duration,bool Audio) {
    static string ProbeBin {
        get{
            var path=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Media.Encoder??throw new IOException(Media.Missing))!,"ffprobe.exe");
            if(!File.Exists(path))throw new IOException(Tr("영상 정보를 읽으려면 FFmpeg와 같은 폴더에 ffprobe.exe가 있어야 합니다."));
            return path;
        }
    }
    internal static async Task<VideoFile> Probe(string path){
        var info=new ProcessStartInfo(ProbeBin){CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var a in new[]{"-v","error","-protocol_whitelist","file,pipe","-show_entries","format=duration:stream=codec_type,width,height,duration:stream_side_data=rotation","-of","json",path})info.ArgumentList.Add(a);
        using var p=Process.Start(info)??throw new IOException(Tr("영상 정보를 읽지 못했습니다."));
        var stdout=p.StandardOutput.ReadToEndAsync();var err=p.StandardError.ReadToEndAsync();
        using var timer=new CancellationTokenSource(12000);
        try{await p.WaitForExitAsync(timer.Token).ConfigureAwait(false);}
        catch(OperationCanceledException){p.Kill();throw new TimeoutException(Tr("영상 정보를 읽는 시간이 초과되었습니다."));}
        if(p.ExitCode!=0)throw new IOException(Tr("영상 파일을 열지 못했습니다. ")+(await err).Trim());
        using var data=JsonDocument.Parse(await stdout);
        var streams=data.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        var video=streams.FirstOrDefault(s=>s.GetProperty("codec_type").GetString()=="video");
        if(video.ValueKind==JsonValueKind.Undefined)throw new IOException(Tr("영상 트랙이 없습니다."));
        double Seconds(JsonElement o)=>o.TryGetProperty("duration",out var t)&&double.TryParse(t.GetString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var v)?v:0;
        var length=Seconds(video);if(length<=0)length=Seconds(data.RootElement.GetProperty("format"));
        if(length<.035||!double.IsFinite(length))throw new IOException(Tr("영상 길이를 확인할 수 없습니다."));
        int w=video.GetProperty("width").GetInt32(),h=video.GetProperty("height").GetInt32();
        if(video.TryGetProperty("side_data_list",out var metadata)&&metadata.EnumerateArray().Any(x=>x.TryGetProperty("rotation",out var r)&&Abs(r.GetInt32()%180)==90))(w,h)=(h,w);
        if(w<2||h<2||w>16384||h>16384)throw new IOException(Tr("영상 크기를 확인하세요."));
        return new(path,w,h,length,streams.Any(s=>s.GetProperty("codec_type").GetString()=="audio"));
    }
    internal async Task<BitmapSource> Still(double time,CancellationToken token){
        double s=Min(1,Min(1280d/Width,800d/Height));
        int w=(int)Max(2,Round(Width*s)),h=(int)Max(2,Round(Height*s));
        using var p=Media.Run(["-nostdin","-ss",Media.Num(Clamp(time,0,Max(0,Duration-.11))),"-protocol_whitelist","file,pipe","-i",Path,
            "-frames:v","1","-vf",$"scale={w}:{h}","-an","-pix_fmt","bgra","-threads","1","-f","rawvideo","pipe:1"],true);
        using var kill=token.Register(()=>{try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}});
        var error=p.StandardError.ReadToEndAsync();var bytes=new byte[w*h*4];
        await p.StandardOutput.BaseStream.ReadExactlyAsync(bytes,token).ConfigureAwait(false);
        await p.WaitForExitAsync(token).ConfigureAwait(false);
        if(p.ExitCode!=0)throw new IOException(await error);
        return Pixels.From(bytes,w,h);
    }
}

internal record EditClip(VideoFile Source,double Start,double End,double Rate=1,double Hold=0,double Volume=1,
    string Caption="",FrameBox? Zoom=null,FrameBox? Cover=null,bool Fade=false,
    ZoomCue[]? Moves=null,Shield[]? Masks=null,PointerDot[]? Dots=null,int MaskMode=0,int Block=24,string? CameraPath=null,double[]? HiddenKeys=null,SubtitleLine[]? Lines=null){
    [JsonIgnore] public double Duration=>(End-Start)/Rate+Hold;
    internal void Validate(){
        if(Source==null||!File.Exists(Source.Path))throw new IOException(Tr("원본 영상이 없습니다. ")+Source?.Path);
        if(!double.IsFinite(Duration+Volume+Source.Duration)||Start<0||End>Source.Duration+.002||End-Start<.034||Rate is <.5 or >2||
            Hold is <0 or >60||Volume is <0 or >2||Zoom?.Valid()==false||Cover?.Valid()==false||Caption==null||Caption.Length>500)
            throw new InvalidDataException(Tr("시작과 끝, 정지 시간(0~60초), 자막(500자 이내)을 확인하세요."));
        if(CameraPath!=null&&(!Path.IsPathFullyQualified(CameraPath)||CameraPath.StartsWith('\\')||CameraPath.StartsWith('/')||!File.Exists(CameraPath)))
            throw new IOException(Tr("웹캠 영상을 찾을 수 없습니다. ")+CameraPath);
        if(Lines?.Any(x=>x==null||!x.Valid())==true||HiddenKeys?.Any(x=>!double.IsFinite(x)||x<0)==true)throw new IOException(Tr("자막 또는 키 시간 값을 확인하세요."));
        if(Moves?.Any(m=>m==null||!m.Valid())==true||Masks?.Any(m=>m==null||!m.Valid())==true||
            Dots?.Any(d=>d==null||!d.Valid())==true||MaskMode is <0 or >1||Block is <6 or >80)
            throw new InvalidDataException(Tr("줌, 포인터 또는 모자이크 정보를 확인하세요."));
        var zones=(Moves??[]).OrderBy(x=>x.From).ToArray();
        for(int i=1;i<zones.Length;i++)if(zones[i-1].Intersects(zones[i]))throw new IOException(Tr("줌 구간이 겹칩니다. 시작과 끝을 조정하세요."));
    }
}
internal record MoviePlan(EditClip[] Clips,string? Soundtrack=null,double MixVolume=.25,int Scale=100,bool Mute=false,int Quality=20,SceneLook? Look=null,WorkRange? Region=null,WorkRange[]? Regions=null){
    [JsonIgnore] public SceneLook Scene=>Look??SceneLook.Default;
    [JsonIgnore] public bool Composed=>Scene.Frame||Scene.Aspect!=0||Clips.Any(c=>c.Moves?.Length>0||c.Masks?.Length>0||
        (Scene.Camera&&c.CameraPath!=null)||((Scene.Show||Scene.Keys)&&(c.Dots?.Length>0||File.Exists(PointerTrack.FileAt(c.Source.Path)))));
    [JsonIgnore] public double Duration=>Clips.Sum(c=>c.Duration);
    public (int Width,int Height) Size(bool low=false){
        var src=Clips[0].Source;
        var (w,h)=Scene.Canvas(src.Width,src.Height);
        double k=Scale*.01;
        if(low)k=Min(k,Min(960d/w,540d/h));
        return (Max(2,(int)Round(w*k/2)*2),Max(2,(int)Round(h*k/2)*2));
    }
    internal void Validate(){
        if(Clips==null||Clips.Length==0||Clips.Any(x=>x==null)||Scale is not (100 or 75 or 50)||Quality is not (16 or 20 or 25)||MixVolume<0||MixVolume>2)
            throw new InvalidDataException(Tr("올바른 Winshot 프로젝트가 아닙니다."));
        if(Region?.Valid(Duration)==false||Regions?.Any(r=>r==null||!r.Valid(Duration))==true)throw new IOException(Tr("저장된 구간의 시간을 확인하세요."));
        Scene.Validate();
        foreach(var item in Clips)item.Validate();
        if(!string.IsNullOrEmpty(Soundtrack)&&!File.Exists(Soundtrack))throw new IOException(Tr("오디오 파일이 없습니다. ")+Soundtrack);
    }
    internal void CheckDestination(string path){
        var all=Clips.Select(c=>c.Source.Path).Concat(Clips.Select(c=>PointerTrack.FileAt(c.Source.Path))).Concat(Clips.Select(c=>c.CameraPath)).Append(Soundtrack).Append(Scene.MediaPath);
        if(all.Any(x=>x!=null&&string.Equals(Path.GetFullPath(x),Path.GetFullPath(path),StringComparison.OrdinalIgnoreCase)))
            throw new IOException(Tr("원본을 보호하려면 다른 이름으로 저장하세요."));
    }
    internal MoviePlan Split(int index,double at){
        var c=Clips[index];
        if(at-c.Start<.05||c.End-at<.05)throw new InvalidOperationException(Tr("시작과 끝 사이에서 분할 지점을 고르세요."));
        return this with{Clips=[..Clips.Take(index),c with{End=at,Hold=0},c with{Start=at},..Clips.Skip(index+1)]};
    }
    internal MoviePlan Move(int index,int to){
        var list=Clips.ToList();var selected=list[index];list.RemoveAt(index);list.Insert(to,selected);
        return this with{Clips=list.ToArray()};
    }
    internal static async Task<MoviePlan> Load(string path){
        if(new FileInfo(path).Length>120_000_000)throw new IOException(Tr("프로젝트 파일이 너무 큽니다."));
        var data=JsonSerializer.Deserialize<MoviePlan>(await File.ReadAllTextAsync(path).ConfigureAwait(false))??throw new IOException(Tr("이 프로젝트를 열지 못했습니다."));
        var verified=new Dictionary<string,VideoFile>(StringComparer.OrdinalIgnoreCase);
        static bool Local(string? name)=>!string.IsNullOrEmpty(name)&&Path.IsPathFullyQualified(name)&&!name.StartsWith('\\')&&!name.StartsWith('/');
        if(data.Soundtrack!=null&&!Local(data.Soundtrack))throw new IOException(Tr("로컬 오디오 파일만 불러올 수 있습니다."));
        if(data.Clips==null)throw new IOException(Tr("영상 목록이 없습니다."));
        var clips=new List<EditClip>();
        foreach(var c in data.Clips){
            if(!Local(c?.Source?.Path))throw new IOException(Tr("로컬 영상 경로를 확인하세요."));
            var source=c!.Source.Path;
            if(!verified.TryGetValue(source,out var f))verified[source]=f=await VideoFile.Probe(source).ConfigureAwait(false);
            clips.Add(c with{Source=f});
        }
        var result=data with{Clips=clips.ToArray()};result.Validate();return result;
    }
    internal static void WriteText(string path,string value){
        string work=Media.Temporary(path,".txt");
        try{File.WriteAllText(work,value,new UTF8Encoding(false));File.Move(work,path,true);}finally{Media.Remove(work);}
    }
    internal void Save(string path){CheckDestination(path);Validate();var data=JsonSerializer.Serialize(this);
        if(Encoding.UTF8.GetByteCount(data)>120_000_000)throw new IOException(Tr("프로젝트가 너무 큽니다. 짧은 구간별로 나누어 저장하세요."));
        WriteText(path,data);}
    internal string Subtitles(bool ass=false,WorkRange? range=null){
        var (w,h)=Size();
        var sb=new StringBuilder();double t=0;int number=0;
        if(ass)sb.Append("[Script Info]\nScriptType: v4.00+\nPlayResX: "+w+"\nPlayResY: "+h+"\nWrapStyle: 0\nScaledBorderAndShadow: yes\n"+
            "[V4+ Styles]\nFormat: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding\n"+
            $"Style: Base,Malgun Gothic,{Max(12,(int)Round(h*.062*Scene.CaptionSize*.01))},{(Scene.CaptionLight?"&H00171612":"&H00FFFFFF")},&H00FFFFFF,{(Scene.CaptionLight?"&H25FFFFFF":"&H340E0B0A")},&H70000000,-1,0,0,0,100,100,0,0,3,{Max(2,h/135)},0,{8-3*Scene.CaptionPlace},{w/18},{w/18},{h/18},1\n"+
            "[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\n");
        string Clock(double v){
            long count=(long)Round(v*(ass?100:1000));
            long seconds=count/(ass?100:1000);
            return ass?$"{seconds/3600}:{seconds/60%60:00}:{seconds%60:00}.{count%100:00}":$"{seconds/3600:00}:{seconds/60%60:00}:{seconds%60:00},{count%1000:000}";
        }
        foreach(var c in Clips){
            void Piece(string text,double from,double to){
                if(range!=null){from=Max(0,from-range.From);to=Min(to,range.To)-range.From;}
                string caption=text.Replace("\r","").Trim();
                if(caption.Length==0||to<=from)return;
                if(ass)sb.Append("Dialogue: 0,"+Clock(from)+","+Clock(to)+",Base,,0,0,0,,"+
                    caption.Replace(@"\","＼").Replace("{","｛").Replace("}","｝").Replace("\n",@"\N")+"\n");
                else sb.Append($"{++number}\r\n{Clock(from)} --> {Clock(to)}\r\n{caption.Replace("\n","\r\n")}\r\n\r\n");
            }
            if(!string.IsNullOrWhiteSpace(c.Caption))Piece(c.Caption,t,t+c.Duration);
            else foreach(var line in (c.Lines??[]).Where(l=>l.To>c.Start&&l.From<c.End))
                Piece(line.Text,t+Max(0,line.From-c.Start)/c.Rate,t+(line.To>=c.End?c.Duration:(line.To-c.Start)/c.Rate));
            t+=c.Duration;
        }
        return sb.ToString();
    }
}

internal static class MovieRender {
    static string N(double d)=>Media.Num(d);
    internal static async Task Export(MoviePlan plan,string destination,bool gif,bool preview,CancellationToken ct,Action<double>? progress=null,WorkRange? range=null){
        plan.Validate();plan.CheckDestination(destination);
        if(range?.Valid(plan.Duration)==false)throw new IOException(Tr("선택한 구간을 확인하세요."));
        double length=range?.Length??plan.Duration;
        var folder=Directory.CreateTempSubdirectory("Winshot-render-").FullName;
        string assFile=Path.Combine(folder,"caption.ass"),graphFile=Path.Combine(folder,"edit.txt");
        var temp=Media.Temporary(destination,gif?".gif":".mp4");
        try{
            bool audio=!gif&&!plan.Mute&&(plan.Soundtrack!=null||plan.Clips.Any(c=>c.Source.Audio&&c.Volume>0));
            bool captions=plan.Clips.Any(c=>c.Lines?.Length>0||!string.IsNullOrWhiteSpace(c.Caption));
            if(captions)File.WriteAllText(assFile,plan.Subtitles(true,range),new UTF8Encoding(true));
            var args=new List<string>{"-nostdin","-nostats","-progress","pipe:1","-filter_complex_threads","3"};
            var graph=new StringBuilder();
            var (w,h)=plan.Size(preview);
            bool scene=plan.Composed||range!=null;
            int index=0;
            foreach(var c in plan.Clips){
                ct.ThrowIfCancellationRequested();
                int i=index++;
                args.AddRange(["-threads","2","-ss",N(c.Start),"-t",N(c.End-c.Start),"-protocol_whitelist","file,pipe","-i",c.Source.Path]);
                double fade=Min(.35,c.Duration*.24);
                if(!scene){
                graph.Append($"[{i}:v:0]setpts=(PTS-STARTPTS)/{N(c.Rate)}");
                if(c.Cover!=null){
                    var r=c.Cover.Pixels(c.Source.Width,c.Source.Height);
                    graph.Append($",drawbox=x={r.X}:y={r.Y}:w={r.Width}:h={r.Height}:t=fill:color=black");
                }
                if(c.Zoom!=null){
                    var r=c.Zoom.Pixels(c.Source.Width,c.Source.Height);
                    graph.Append($",crop={r.Width}:{r.Height}:{r.X}:{r.Y}:exact=1");
                }
                graph.Append($",scale={w}:{h}:force_original_aspect_ratio=decrease,pad={w}:{h}:(ow-iw)/2:(oh-ih)/2:black,setsar=1,format=yuv420p,fps=30,tpad=stop_mode=clone:stop_duration={N(c.Hold+.15)},trim=duration={N(c.Duration)},setpts=PTS-STARTPTS");
                if(c.Fade)graph.Append($",fade=in:st=0:d={N(fade)},fade=out:st={N(c.Duration-fade)}:d={N(fade)}");
                graph.Append($"[v{i}];");
                }
                if(audio){
                    if(c.Source.Audio&&c.Volume>0)graph.Append($"[{i}:a:0]asetpts=PTS-STARTPTS,aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo,atempo={N(c.Rate)},volume={N(c.Volume)},atrim=duration={N(c.Duration-c.Hold)},apad");
                    else graph.Append("anullsrc=r=48000:cl=stereo");
                    graph.Append($",atrim=duration={N(c.Duration)},asetpts=PTS-STARTPTS");
                    if(c.Fade)graph.Append($",afade=in:st=0:d={N(fade)},afade=out:st={N(c.Duration-fade)}:d={N(fade)}");
                    graph.Append($"[a{i}];");
                }
            }
            if(!scene){
                for(int i=0;i<index;i++)graph.Append($"[v{i}]"+(audio?$"[a{i}]":""));
                graph.Append($"concat=n={index}:v=1:a={(audio?1:0)}[cut]"+(audio?"[original]":"")+";");
            }else if(audio){
                for(int i=0;i<index;i++)graph.Append($"[a{i}]");
                graph.Append($"concat=n={index}:v=0:a=1[original];");
            }
            string track="[original]";
            if(audio&&plan.Soundtrack!=null){
                args.AddRange(["-stream_loop","-1","-protocol_whitelist","file,pipe","-i",plan.Soundtrack]);
                graph.Append($"[{index}:a:0]aresample=48000,aformat=channel_layouts=stereo,volume={N(plan.MixVolume)},atrim=duration={N(plan.Duration)},asetpts=PTS-STARTPTS[music];[original][music]amix=inputs=2:duration=first:normalize=0,alimiter=limit=0.95:latency=1[mixed];");
                track="[mixed]";
            }
            if(range!=null&&audio){
                graph.Append($"{track}atrim=start={N(range.From)}:duration={N(length)},asetpts=PTS-STARTPTS[excerpt];");
                track="[excerpt]";
            }
            if(scene){
                int feed=index+(audio&&plan.Soundtrack!=null?1:0);
                args.AddRange(["-f","rawvideo","-pixel_format","bgra","-video_size",$"{w}x{h}","-framerate","30","-i","pipe:0"]);
                graph.Append($"[{feed}:v:0]setsar=1,format=yuv420p");
                if(range!=null)graph.Append($",setpts=PTS+{N(range.From)}/TB");
                double start=0;
                foreach(var c in plan.Clips){
                    double fade=Min(.35,c.Duration*.24);
                    if(c.Fade)graph.Append($",fade=in:st={N(start)}:d={N(fade)}:enable='between(t,{N(start)},{N(start+fade)})',fade=out:st={N(start+c.Duration-fade)}:d={N(fade)}:enable='between(t,{N(start+c.Duration-fade)},{N(start+c.Duration-.0005)})'");
                    start+=c.Duration;
                }
                if(range!=null)graph.Append(",setpts=PTS-STARTPTS");
                graph.Append("[cut];");
            }
            graph.Append("[cut]");
            if(captions)graph.Append("ass=filename=caption.ass,");
            graph.Append(gif?"fps=12,split[x][y];[x]palettegen=stats_mode=single[p];[y][p]paletteuse=new=1[final]":"format=yuv420p[final]");
            File.WriteAllText(graphFile,graph.ToString(),new UTF8Encoding(false));
            args.AddRange(["-/filter_complex","edit.txt","-map","[final]"]);
            if(audio)args.AddRange(["-map",track,"-c:a","aac","-b:a","192k"]);else args.Add("-an");
            if(gif)args.AddRange(["-loop","0"]);
            else args.AddRange(["-c:v","libx264","-crf",preview?"24":plan.Quality.ToString(),"-preset",preview?"ultrafast":"veryfast","-movflags","+faststart","-pix_fmt","yuv420p"]);
            args.AddRange(["-t",N(length),temp]);
            using var p=Media.Run(args,true,folder);
            using var kill=ct.Register(()=>{try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}});
            var err=p.StandardError.ReadToEndAsync();
            var feedTask=scene?Task.Run(()=>SceneFrames.Send(plan,p.StandardInput.BaseStream,w,h,ct,range)):Task.CompletedTask;
            while(await p.StandardOutput.ReadLineAsync().ConfigureAwait(false) is string line)
                if(line.StartsWith("out_time_us=")&&long.TryParse(line.AsSpan(12),out long us))progress?.Invoke(Clamp(us/(1e6*length),0,1));
            await p.WaitForExitAsync().ConfigureAwait(false);ct.ThrowIfCancellationRequested();
            var error=await err;
            try{await feedTask.ConfigureAwait(false);}catch(IOException)when(error.Length>0&&p.ExitCode!=0){}
            if(p.ExitCode!=0||!File.Exists(temp)||new FileInfo(temp).Length<128)throw new IOException(Tr("영상 내보내기 실패\n")+error[..Min(error.Length,750)]);
            File.Move(temp,destination,true);
        }finally{
            Media.Remove(temp);Media.Remove(assFile);Media.Remove(graphFile);
            try{Directory.Delete(folder);}catch(IOException){}
        }
    }
}
