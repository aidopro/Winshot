namespace Winshot;

// Pause closes every device. The completed first take already exists at the chosen
// path. Later takes have unique, recoverable sibling paths until the join succeeds.
internal static class RecordingSession {
    static async Task Concat(IReadOnlyList<string> sources,double[] duration,string output){
        string list=Media.Temporary(output,".ffconcat");
        try{
            var input=new StringBuilder("ffconcat version 1.0\n");
            for(int n=0;n<sources.Count;n++){
                var path=sources[n];
                if(!string.Equals(Path.GetDirectoryName(path),Path.GetDirectoryName(output),StringComparison.OrdinalIgnoreCase))throw new IOException(Tr("녹화 조각 폴더가 다릅니다."));
                var name=Path.GetFileName(path).Replace("'","'\\''");
                input.Append("file '").Append(name).Append("'\nduration ").Append(Media.Num(duration[n])).Append('\n');
            }
            await File.WriteAllTextAsync(list,input.ToString(),new UTF8Encoding(false));
            await Media.ConvertAsync(["-nostdin","-f","concat","-safe","0","-protocol_whitelist","file","-i",list,
                "-map","0:v:0","-map","0:a?","-c","copy","-movflags","+faststart",output]);
            var joined=await VideoFile.Probe(output);
            if(Abs(joined.Duration-duration.Sum())>Max(.26,.12*duration.Length))throw new IOException(Tr("이어 붙인 영상의 길이가 맞지 않습니다."));
        }finally{Media.Remove(list);}
    }
    internal static async Task<Recorded> Join(RecordPlan settings,List<Recorded> parts){
        if(parts.Count==0)throw new OperationCanceledException();
        if(parts.Count==1)return parts[0];
        string main=parts[0].Path;
        string combined=Media.Temporary(main,".mp4");
        string camera=Media.Temporary(main,".mp4");
        var screen=new List<string>();var webcams=new List<string>();
        var dots=new List<PointerDot>();var durations=new List<double>();
        double elapsed=0;bool? audio=null;
        bool editable=settings.Editable&&settings.Pointer;
        try{
            foreach(var part in parts){
                var file=await VideoFile.Probe(part.Path);
                if(audio!=null&&audio!=file.Audio)throw new IOException(Tr("구간별 소리 장치 상태가 달라 원본을 따로 보존했습니다."));
                audio=file.Audio;
                durations.Add(file.Duration);screen.Add(part.Path);
                if(editable){
                    if(elapsed>0)dots.Add(new(elapsed,0,0,4));
                    foreach(var dot in PointerTrack.Read(part.Path))dots.Add(dot with{Time=elapsed+Min(file.Duration,dot.Time)});
                }
                if(part.Layer!=null){
                    if(part.Project==null)throw new IOException(Tr("웹캠 프로젝트가 없어 원본을 따로 보존했습니다."));
                    webcams.Add(part.Layer);
                }
                elapsed+=file.Duration;
            }
            await Concat(screen,durations.ToArray(),combined);
            if(editable)PointerTrack.Write(combined,dots);
            if(webcams.Count>0){
                if(webcams.Count!=parts.Count)throw new IOException(Tr("일부 구간의 웹캠 영상을 찾지 못했습니다."));
                await Concat(webcams,durations.ToArray(),camera);
            }
            // Only replace files from the first take once all joined files can be read.
            var backups=new List<(string final,string backup)>();
            try{
                void Commit(string temp,string final){
                    string backup=Media.Temporary(main,".bak");
                    if(File.Exists(final))File.Replace(temp,final,backup);
                    else File.Move(temp,final);
                    backups.Add((final,backup));
                }
                Commit(combined,main);
                if(editable)Commit(PointerTrack.FileAt(combined),PointerTrack.FileAt(main));
                if(webcams.Count>0){
                    Commit(camera,webcams[0]);
                    var choice=settings.Camera!;
                    var look=new SceneLook(CamCorner:new[]{8,6,2,0}[choice.Position],CamSize:choice.Size,CamCircle:choice.Circle);
                    ClipStudio.RecordingPlan(await VideoFile.Probe(main),look,webcams[0]).Save(parts[0].Project!);
                }
            }catch{
                foreach(var (final,backup) in backups.AsEnumerable().Reverse())if(File.Exists(backup))File.Move(backup,final,true);
                throw;
            }
            foreach(var item in backups)Media.Remove(item.backup);
            foreach(var piece in parts.Skip(1)){
                Media.Remove(piece.Path);if(editable)Media.Remove(PointerTrack.FileAt(piece.Path));Media.Remove(piece.Project);
            }
            foreach(var extra in webcams.Skip(1))Media.Remove(extra);
            return parts[0] with{Notice=string.Join("\n",parts.Select(x=>x.Notice).Where(x=>x.Length>0).Distinct())};
        }finally{Media.Remove(combined);Media.Remove(camera);Media.Remove(PointerTrack.FileAt(combined));}
    }
}

sealed partial class Recorder {
    readonly Button pause,mark;
    bool inRange;
    int regionCount;
    PointerRecorder? markingTrack;
    internal bool MarkSection(){
        if(!mark.IsEnabled||stop==null||stop.IsCancellationRequested||markingTrack?.Mark(!inRange)!=true)return false;
        inRange=!inRange;
        if(!inRange)regionCount++;
        mark.Content=inRange?Tr("■  구간 끝"):Tr("구간 시작");
        mark.Background=B(inRange?"#086ACD":Slate);
        mark.ToolTip=inRange?Tr("클릭하면 지금까지의 구간을 저장합니다. 녹화를 끝내도 자동으로 저장됩니다."):Trf("저장된 구간 {0}개 · 다음 구간 시작",regionCount);
        return true;
    }
    CancellationTokenSource? currentTake;
    TaskCompletionSource? resuming;
    internal bool IsPaused=>resuming!=null&&pause.IsEnabled;
    internal void PauseOrResume(){
        if(!pause.IsEnabled||stop==null||stop.IsCancellationRequested)return;
        pause.IsEnabled=mark.IsEnabled=false;keyTimer.Stop();badge.Text=Tr("키 표시 켜짐");
        if(resuming!=null){
            state.Text=Tr("다시 시작 중");pause.Content=Tr("일시 정지");resuming.TrySetResult();return;
        }
        if(currentTake==null)return;
        state.Text=Tr("일시 정지 중");clock.Stop();resuming=new(TaskCreationOptions.RunContinuationsAsynchronously);
        currentTake.Cancel();
    }
    async Task<Recorded> RunSession(RecordPlan plan,Action<string> status,CancellationToken end,bool synthetic){
        async Task<Recorded> Take(RecordPlan next,CancellationToken token){
            string? error=null;
            using var layer=next.Live!=null&&next.Pointer?new LivePointer(next.Live,next.Area,synthetic,next.Editable&&!next.Gif,
                msg=>{error=msg;status(msg);},new WindowInteropHelper(this).Handle):null;
            using var close=token.Register(()=>{if(layer!=null)Dispatcher.BeginInvoke(layer.Dispose);});
            var result=await VideoCapture.Run(next,status,token,synthetic,layer,new WindowInteropHelper(this).Handle,
                track=>{markingTrack=track;mark.IsEnabled=track!=null&&!token.IsCancellationRequested;});
            return error==null?result:result with{Notice=result.Notice+"\n"+error};
        }
        if(plan.Gif||plan.Obs==2)return await Take(plan,end);
        var parts=new List<Recorded>();
        try{
            while(!end.IsCancellationRequested){
                using var take=CancellationTokenSource.CreateLinkedTokenSource(end);
                currentTake=take;resuming=null;
                var next=parts.Count==0?plan:plan with{Target=Path.Combine(Path.GetDirectoryName(plan.Target)!,"Winshot-part-"+Guid.NewGuid().ToString("N")+".mp4")};
                try{parts.Add(await Take(next,take.Token));}
                catch(OperationCanceledException)when(parts.Count>0&&end.IsCancellationRequested){break;}
                finally{currentTake=null;}
                if(resuming==null||end.IsCancellationRequested)break;
                state.Text=Tr("일시 정지됨");pause.Content=Tr("계속 녹화");pause.IsEnabled=true;
                TaskbarItemInfo.ProgressState=System.Windows.Shell.TaskbarItemProgressState.Paused;
                TaskbarItemInfo.ProgressValue=1;
                try{await resuming.Task.WaitAsync(end);}catch(OperationCanceledException){break;}
                TaskbarItemInfo.ProgressState=System.Windows.Shell.TaskbarItemProgressState.Indeterminate;
            }
            pause.IsEnabled=false;if(parts.Count>1)status(Tr("영상 연결 중"));
            return await RecordingSession.Join(plan,parts);
        }catch(Exception e)when(parts.Count>0){
            throw new IOException(Tr("완료된 녹화 조각을 보존했습니다.\n")+string.Join("\n",parts.Select(x=>x.Path))+"\n"+e.Message,e);
        }finally{resuming=null;currentTake=null;}
    }
}
