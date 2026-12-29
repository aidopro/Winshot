namespace Winshot;
internal sealed record SubtitleLine(double From,double To,string Text){
    internal bool Valid()=>From>=0&&double.IsFinite(To)&&To>From&&Text!=null&&Text.Length<=500;
    internal static SubtitleLine[] Parse(string source,double duration,double offset=0){
        if(source.Length>8_000_000)throw new IOException(Tr("자막 파일이 너무 큽니다."));
        static double Value(string clock){
            var parts=clock.Replace(',','.').Split(':');
            return int.Parse(parts[0])*3600d+int.Parse(parts[1])*60+double.Parse(parts[2],CultureInfo.InvariantCulture);
        }
        var lines=new List<SubtitleLine>();
        foreach(var part in Regex.Split(source.Trim().Replace("\r",""),@"\n[ \t]*\n+")){
            var m=Regex.Match(part,@"(?m)^\s*(\d{1,4}:\d\d:\d\d[,.]\d{1,3})\s*-->\s*(\d{1,4}:\d\d:\d\d[,.]\d{1,3})[^\n]*\n([\s\S]+)");
            if(!m.Success)continue;
            var item=new SubtitleLine(Value(m.Groups[1].Value)+offset,Min(duration,Value(m.Groups[2].Value)+offset),m.Groups[3].Value.Trim());
            if(item.From>=duration)continue;
            if(!item.Valid())throw new IOException(Tr("자막 시간과 글자 수를 확인하세요."));
            if(item.Text.Length>0)lines.Add(item);
        }
        if(lines.Count==0)throw new IOException(Tr("선택한 시간 안에 사용할 수 있는 자막이 없습니다."));
        return lines.OrderBy(x=>x.From).ToArray();
    }
    internal static async Task<SubtitleLine[]> Recognize(EditClip clip,string model,string lang,CancellationToken ct){
        var temp=Directory.CreateTempSubdirectory("Winshot-speech-");
        var local=Path.Combine(temp.FullName,"speech.bin");
        string srt=Path.Combine(temp.FullName,"speech.srt");
        try{
            // A relative ASCII filter path also works with whisper builds using narrow fopen.
            await using(var src=File.OpenRead(model))
            await using(var dst=new FileStream(local,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
                await src.CopyToAsync(dst,ct);
            using var proc=Media.Run(["-nostdin","-ss",Media.Num(clip.Start),"-t",Media.Num(clip.End-clip.Start),"-protocol_whitelist","file,pipe","-i",clip.Source.Path,
                "-vn","-af","whisper=model=speech.bin:language="+lang+":use_gpu=false:queue=8:destination=speech.srt:format=srt","-f","null","-"],false,temp.FullName);
            using var abort=ct.Register(()=>{try{if(!proc.HasExited)proc.Kill();}catch{}});
            var errors=proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();ct.ThrowIfCancellationRequested();
            var log=await errors;
            if(proc.ExitCode!=0||!File.Exists(srt))throw new IOException(Tr("Whisper 필터가 포함된 FFmpeg와 다국어 GGML 모델을 확인하세요.\n")+log[..Min(log.Length,350)]);
            return Parse(await File.ReadAllTextAsync(srt,ct),clip.End,clip.Start);
        }finally{Media.Remove(local);Media.Remove(srt);try{temp.Delete();}catch(IOException){}}
    }
}
sealed partial class ClipStudio {
    SubtitleLine[]? lines;
    readonly StackPanel subtitleList=Col();
    int language;
    string? lastModel;
    internal static string? InstalledSpeechModel(){
        try{
            var root=Path.Combine(AppContext.BaseDirectory,"Models");
            var file=Path.Combine(root,"whisper.path.txt");
            if(File.Exists(file)){
                var path=File.ReadAllText(file).Trim();
                if(Path.IsPathFullyQualified(path)&&!path.StartsWith('\\')&&path.EndsWith(".bin",StringComparison.OrdinalIgnoreCase)&&File.Exists(path))return path;
            }
            if(Directory.Exists(root))return Directory.EnumerateFiles(root,"ggml-*.bin").OrderBy(f=>f).FirstOrDefault();
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        return null;
    }
    void RefreshTitle(){
        if(!Has)return;
        var text=caption.Text;
        if(string.IsNullOrWhiteSpace(text)&&lines!=null){
            int lo=0,hi=lines.Length;
            while(lo<hi){int mid=(lo+hi)/2;if(lines[mid].From>seek.Value)hi=mid;else lo=mid+1;}
            if(lo>0&&lines[lo-1].To>seek.Value)text=lines[lo-1].Text;
        }
        if(labelCaption.Text!=text)labelCaption.Text=text;
        captionBox.Visibility=string.IsNullOrWhiteSpace(text)?Visibility.Collapsed:Visibility.Visible;
        if(double.IsFinite(imageArea.Height)){
            labelCaption.FontSize=Clamp(imageArea.Height*.058*look.CaptionSize*.01,9,58);
            double m=Max(4,imageArea.Height/19);
            captionBox.Margin=new Thickness(0,m,0,m);
        }
        captionBox.VerticalAlignment=look.CaptionPlace switch{0=>VerticalAlignment.Top,1=>VerticalAlignment.Center,_=>VerticalAlignment.Bottom};
        captionBox.Background=B(look.CaptionLight?"#EFF9FAFF":"#DA0E121B");labelCaption.Foreground=B(look.CaptionLight?Bg:Light);
    }
    void AttachCaptionPanel(){
        effectsPanel.Children.Add(Rule());
        effectsPanel.Children.Add(Row(ActionButton(Tr("SRT 불러오기"),()=>LoadSrt(null),115),Gap(ActionButton(Tr("SRT 저장"),WriteCaptions,115),8)));
        effectsPanel.Children.Add(Gap(ActionButton(Tr("음성에서 자동 자막 만들기"),Transcribe,238,true),0,8));
        effectsPanel.Children.Add(Choices(Tr("음성 언어"),[Tr("한국어"),Tr("자동 감지"),Tr("영어"),Tr("일본어")],language,v=>language=v,125));
        effectsPanel.Children.Add(Tip(Tr("선택한 클립의 원본 소리를 PC에서 처리합니다. Whisper GGML 모델이 필요합니다.")));
        effectsPanel.Children.Add(Choices(Tr("자막 위치"),[Tr("상단"),Tr("가운데"),Tr("하단")],look.CaptionPlace,v=>SetLook(look with{CaptionPlace=v}),125));
        effectsPanel.Children.Add(Choices(Tr("스타일"),[Tr("다크"),Tr("라이트")],look.CaptionLight?1:0,v=>SetLook(look with{CaptionLight=v==1}),125));
        effectsPanel.Children.Add(Slide(Tr("자막 크기"),look.CaptionSize,60,180,5,v=>SetLook(look with{CaptionSize=(int)v})));
        effectsPanel.Children.Add(subtitleList);
        RefreshLines();
    }
    void RefreshLines(){
        subtitleList.Children.Clear();
        if(lines==null||lines.Length==0)return;
        subtitleList.Children.Add(Rule());
        subtitleList.Children.Add(Sides(Label(Trf("시간 자막  {0}개",lines.Length)),ActionButton(Tr("비우기"),()=>{lines=null;RefreshLines();Dirty();},74)));
        subtitleList.Children.Add(Tip(Tr("클립 자막을 비우면 시간 자막이 표시됩니다. 현재 위치와 가까운 12개를 보여줍니다.")));
        subtitleList.Children.Add(ActionButton(Tr("현재 위치로 목록 이동"),RefreshLines,238));
        foreach(var line in lines.OrderBy(a=>Abs(a.From-seek.Value)).Take(12).OrderBy(a=>a.From)){
            int index=Array.IndexOf(lines,line);
            var edit=Field(148);edit.Text=line.Text;edit.MaxLength=500;edit.ToolTip=line.Text;
            edit.TextChanged+=(_,_)=>{
                if(lines==null||index>=lines.Length)return;
                var copy=lines.ToArray();copy[index]=copy[index] with{Text=edit.Text};lines=copy;MarkDirty();RefreshTitle();
            };
            subtitleList.Children.Add(Gap(Row(ActionButton(Clock(line.From),()=>seek.Value=Clamp(line.From,Active.Start,Active.End),83),Gap(edit,6)),0,6));
        }
    }
    void ApplyLines(SubtitleLine[] next){
        lines=next;caption.Text="";ShowPanel(1);Dirty();seek.Value=Clamp(next[0].From+.03,Active.Start,Active.End);
        Note(Trf("시간 자막 {0}개   ·   자막 탭 하단에서 내용을 수정할 수 있습니다.",next.Length));
    }
    void LoadSrt(string? file){
        if(!Flush())return;Pause();
        if(file==null){
            var dialog=new Microsoft.Win32.OpenFileDialog{Title=Tr("선택한 클립의 원본 시간 기준 자막"),Filter=Tr("SRT 자막|*.srt")};
            if(dialog.ShowDialog(this)!=true)return;file=dialog.FileName;
        }
        try{
            if(new FileInfo(file).Length>8_000_000)throw new IOException(Tr("크기가 8MB 이하인 자막을 사용하세요."));
            ApplyLines(SubtitleLine.Parse(File.ReadAllText(file),Active.Source.Duration));
        }catch(Exception e){Msg(e.Message,this);}
    }
    async void Transcribe(){
        if(!Flush()||scanning!=null)return;Pause();
        if(!Active.Source.Audio){Note(Tr("원본 영상에 녹음된 소리가 없습니다."));return;}
        lastModel??=InstalledSpeechModel();
        if(!File.Exists(lastModel)){
            var open=new Microsoft.Win32.OpenFileDialog{Title=Tr("로컬 Whisper 다국어 모델 선택"),Filter=Tr("Whisper GGML|ggml-*.bin|모델|*.bin")};
            if(open.ShowDialog(this)!=true)return;lastModel=open.FileName;
        }
        scanning=new();
        var cancel=ActionButton(Tr("중지"),()=>scanning?.Cancel(),100);
        var panel=Box(Col(Txt(Tr("PC에서 음성을 자막으로 변환 중"),15,Light,true),Gap(cancel,0,12)),18,Card,10);
        panel.VerticalAlignment=VerticalAlignment.Center;panel.HorizontalAlignment=HorizontalAlignment.Center;
        workspace.IsEnabled=false;surface.Children.Add(panel);
        TaskbarItemInfo.ProgressState=System.Windows.Shell.TaskbarItemProgressState.Indeterminate;
        try{
            var result=await SubtitleLine.Recognize(Active,lastModel,new[]{"ko","auto","en","ja"}[language],scanning.Token);
            scanning.Token.ThrowIfCancellationRequested();ApplyLines(result);
        }catch(OperationCanceledException){Note(Tr("자막 변환을 취소했습니다."));}
        catch(Exception e){lastModel=null;Msg(e.Message,this);}
        finally{surface.Children.Remove(panel);workspace.IsEnabled=true;scanning.Dispose();scanning=null;TaskbarItemInfo.ProgressState=System.Windows.Shell.TaskbarItemProgressState.None;}
    }
}
