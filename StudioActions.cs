namespace Winshot;

sealed partial class ClipStudio {
    async Task OpenFile(string source,bool demo=false){
        loading=true;surface.IsEnabled=false;
        try{
            if(Path.GetExtension(source).Equals(".winshot",StringComparison.OrdinalIgnoreCase)){
                plan=await MoviePlan.Load(source);projectPath=source;
            }else{
                var file=await VideoFile.Probe(source);
                plan=RecordingPlan(file,SceneLook.Default);
                if(plan.Clips[0].Moves?.Length>0)tabIndex=5;
            }
            if(closed)return;
            if(demo){
                plan=PracticePlan(plan.Clips[0].Source);tabIndex=5;
            }
            clean=plan;
            if(projectPath!=null&&string.Equals(Path.GetDirectoryName(projectPath),RecoveryFolder,StringComparison.OrdinalIgnoreCase)&&Path.GetFileName(projectPath).StartsWith("Autosave-")){
                recovery=projectPath;clean=null;projectPath=null;
            }
            Bind(0);
            if(!demo&&Active.Moves?.Length>0)Note(Trf("자동 줌 {0}개   ·   파란 구간을 누르면 배율과 시간을 조정할 수 있습니다.",Active.Moves.Length));
            if(plan.Regions is {Length:>0})Note(Trf("저장된 구간 {0}개   ·   시간 눈금 위의 구간 메뉴에서 골라 재생하거나 내보내세요.",plan.Regions.Length));
            if(demo)Note(Tr("재생을 눌러 보세요. 파란 줌 구간을 누르거나 시간 눈금을 드래그해 구간을 선택하세요."));
        }catch(Exception e){if(!closed){Msg(e.Message,this);Close();}}
        finally{loading=false;surface.IsEnabled=true;}
    }
    internal static MoviePlan RecordingPlan(VideoFile file,SceneLook style,string? camera=null){
        var clip=new EditClip(file,0,file.Duration,CameraPath:camera);
        var source=PointerTrack.Read(file.Path);
        var recorded=new PointerTrack(source);
        ZoomCue[] found=recorded.Zoomed?[]:ZoomCue.Suggest(clip,recorded,style);
        var ranges=PointerTrack.Sections(source,file.Duration);
        clip=clip with{Moves=found.Length==0?null:found};
        return new MoviePlan([clip],Look:style,Region:ranges.FirstOrDefault(),Regions:ranges.Length==0?null:ranges);
    }
    internal static EditClip NewRecording(VideoFile file,SceneLook style)=>RecordingPlan(file,style).Clips[0];
    internal static MoviePlan PracticePlan(VideoFile file){
        var style=new SceneLook(Frame:true,Style:25,Padding:7,Radius:22,Shadow:55,Aspect:1,Size:1.85,BlurMotion:38,KeyCorner:7);
        return new MoviePlan([NewRecording(file,style)],Look:style);
    }
    void Bind(int i,double? position=null,bool test=false){
        selected=Clamp(i,0,plan.Clips.Length-1);
        var clip=Active;
        binding=true;
        try{
            changed=false;due=DateTime.UtcNow.AddSeconds(1.5);Pause();heldAt=0;draw=0;fetching?.Cancel();waiting.Stop();LoadLook(clip);
            start.Text=Media.Num(clip.Start);end.Text=Media.Num(clip.End);hold.Text=Media.Num(clip.Hold);
            speed.SelectedIndex=Max(0,Array.IndexOf(Rates,clip.Rate));volume.Value=clip.Volume*100;volValue.Text=$"{volume.Value:0}%";
            caption.Text=clip.Caption;fade.IsChecked=clip.Fade;
            focus=clip.Zoom;cover=clip.Cover;DrawMode(0);
            title.Text=Path.GetFileName(clip.Source.Path);summary.Text=Trf("{0} × {1}  ·  원본 보기",clip.Source.Width,clip.Source.Height);
            inspector.Text=Trf("클립 {0:00}",selected+1);
            size.SelectedIndex=Array.IndexOf(Scales,plan.Scale);quality.SelectedIndex=Array.IndexOf(Qualities,plan.Quality);mute.IsChecked=plan.Mute;
            sound.Text=plan.Soundtrack==null?Tr("추가한 오디오 없음"):Path.GetFileName(plan.Soundtrack);
            mix.SelectedIndex=Max(0,Array.IndexOf(Gains,plan.MixVolume));mix.IsEnabled=plan.Soundtrack!=null;
            seek.Maximum=clip.Source.Duration;seek.Value=position??clip.Start;ClockLabel();
            if(!test){
                play.IsEnabled=true;RequestFrame();
            }
            Note(Tr("시간 눈금을 드래그해 구간 선택   ·   I 시작   O 끝   R 반복   ·   줌 트랙을 두 번 눌러 확대"));
            ShowPanel(tabIndex);Fit();RenderStrip(!test);Ruler();
        }finally{binding=changed=false;}
    }
    void Change(MoviePlan next,int index,double? at=null){
        if(plan==next)return;
        past.Push((plan,selected));future.Clear();
        plan=WorkRange.Fit(next);Bind(index,at);
    }
    static double Number(TextBox t){
        if(!double.TryParse(t.Text.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
            throw new InvalidDataException(Tr("초 단위의 숫자를 입력하세요."));
        return value;
    }
    MoviePlan PendingPlan(){
        var c=Draft() with{Start=Number(start),End=Min(Number(end),Active.Source.Duration),Hold=Number(hold),
            Rate=Rates[speed.SelectedIndex],Volume=volume.Value/100,Caption=caption.Text.Trim(),Fade=fade.IsChecked==true,Zoom=focus,Cover=cover};
        c.Validate();look.Validate();
        var next=plan with{Look=look==SceneLook.Default?null:look,Scale=Scales[size.SelectedIndex],Quality=Qualities[quality.SelectedIndex],MixVolume=Gains[mix.SelectedIndex],Mute=mute.IsChecked==true};
        if(c!=Active){var list=plan.Clips.ToArray();list[selected]=c;next=next with{Clips=list};}
        return WorkRange.Fit(next);
    }
    bool Flush(){
        if(!Has||loading||render!=null)return false;
        if(!changed)return true;
        try{
            var next=PendingPlan();var c=next.Clips[selected];
            changed=false;changes.Visibility=Visibility.Collapsed;
            Change(next,selected,Clamp(seek.Value,c.Start,c.End));
            Note(Tr("구간에 적용했습니다. 최종 화면과 소리는 결과 미리보기로 확인하세요."));
            return true;
        }catch(Exception e){Msg(e.Message,this);return false;}
    }
    void SetTime(bool first){
        Pause();if(!Has)return;
        if(first)start.Text=Media.Num(seek.Value);else end.Text=Media.Num(seek.Value);
    }
    void Undo(bool forward){
        if(!Has||render!=null)return;
        if(changed&&!forward){Bind(selected,seek.Value);return;}
        var src=forward?future:past;var dst=forward?past:future;
        if(src.TryPop(out var old)){dst.Push((plan,selected));plan=old.plan;Bind(old.index);}
    }
    void SelectClip(int i){if(Flush())Bind(i);}
    void ResetClip(){
        if(!Has)return;
        var c=Active;var list=plan.Clips.ToArray();
        list[selected]=new(c.Source,0,c.Source.Duration);Change(plan with{Clips=list},selected);
    }
    void Split(){
        if(!Has)return;
        var at=seek.Value;if(!Flush())return;
        try{Change(plan.Split(selected,at),selected+1);}
        catch(Exception e){Note(e.Message);}
    }
    void Move(int step){
        if(!Flush())return;int next=selected+step;if(next<0||next>=plan.Clips.Length)return;
        Change(plan.Move(selected,next),next);
    }
    void Duplicate(){
        if(!Flush())return;var list=plan.Clips.ToList();list.Insert(selected+1,Active);Change(plan with{Clips=list.ToArray()},selected+1);
    }
    void Delete(){
        if(!Has||plan.Clips.Length==1){Note(Tr("한 개 이상의 클립이 필요합니다."));return;}
        if(!Flush())return;
        var list=plan.Clips.ToList();list.RemoveAt(selected);Change(plan with{Clips=list.ToArray()},selected);
    }
    async void Append(){
        if(!Flush())return;Pause();
        var open=new Microsoft.Win32.OpenFileDialog{Filter=VideoFilter,Multiselect=true};if(open.ShowDialog(this)!=true)return;
        await AppendFiles(open.FileNames);
    }
    async Task AppendFiles(string[] files){
        if(!Flush())return;Pause();
        surface.IsEnabled=false;loading=true;
        try{
            var list=plan.Clips.ToList();var first=list.Count;
            var ranges=plan.Regions?.ToList()??[];double origin=plan.Duration;
            foreach(string name in files){
                var file=await VideoFile.Probe(name);var added=RecordingPlan(file,plan.Scene);
                list.Add(added.Clips[0]);
                foreach(var part in added.Regions??[]){
                    var imported=part with{From=part.From+origin,To=part.To+origin,Name=Trf("클립 {0} · {1}",list.Count,part.Name)};
                    ranges.Add(imported);
                }
                origin+=added.Duration;
            }
            if(!closed)Change(plan with{Clips=list.ToArray(),Regions=ranges.Count==0?null:ranges.ToArray()},first);
        }catch(Exception e){if(!closed)Msg(e.Message,this);}
        finally{loading=false;surface.IsEnabled=true;}
    }
    void AttachSound(){
        if(!Flush())return;
        var open=new Microsoft.Win32.OpenFileDialog{Title=Tr("직접 준비한 오디오를 선택하세요"),Filter=Tr("오디오|*.wav;*.m4a;*.aac;*.mp3;*.flac;*.ogg")};
        if(open.ShowDialog(this)==true){Change(plan with{Soundtrack=open.FileName},selected);Note(Tr("추가한 소리는 영상 끝까지 반복됩니다. 오른쪽에서 음량을 고르세요."));}
    }
    bool SaveProject(bool ask){
        if(!Flush())return false;
        var file=projectPath;
        if(file==null||ask){
            var dialog=new Microsoft.Win32.SaveFileDialog{DefaultExt=".winshot",FileName=Path.GetFileNameWithoutExtension(Active.Source.Path)+Tr("_편집"),Filter=Tr("Winshot 편집 프로젝트|*.winshot")};
            if(dialog.ShowDialog(this)!=true)return false;
            file=dialog.FileName;
        }
        try{plan.Save(file);clean=plan;projectPath=file;RemoveRecovery();projectName.Text=Path.GetFileName(file);autosaved.Text=Tr("저장됨");Note(Tr("저장했습니다. 원본, .winptr, 배경, 오디오 파일을 현재 위치에 유지하세요."));return true;}
        catch(Exception e){Msg(e.Message,this);return false;}
    }
    void WriteCaptions()=>WriteCaptions(false);
    void WriteCaptions(bool region){
        if(!Flush())return;var srt=plan.Subtitles(false,region?plan.Region:null);
        if(srt.Length==0){Note(Tr("클립에 자막을 입력하세요."));return;}
        var dlg=new Microsoft.Win32.SaveFileDialog{DefaultExt=".srt",Filter=Tr("자막|*.srt"),FileName=Path.GetFileNameWithoutExtension(Active.Source.Path)+Tr("_자막")};
        if(dlg.ShowDialog(this)!=true)return;
        try{plan.CheckDestination(dlg.FileName);MoviePlan.WriteText(dlg.FileName,srt);Note(Tr("편집 시간에 맞춰 자막을 저장했습니다."));}
        catch(Exception e){Msg(e.Message,this);}
    }
    void Export(bool sample){
        if(render!=null){render.Cancel();return;}
        if(plan.Region==null){Export(sample,false);return;}
        var popup=visibleMenu=new StudioMenu(sample?peek:export);
        string verb=sample?Tr("미리보기"):Tr("내보내기");
        popup.Header(Tr("범위 선택"));
        popup.Add("Focus",Tr("선택 구간 ")+verb,Trf("{0:0.##}초",plan.Region.Length),()=>Export(sample,true),true,true);
        popup.Add("Film",Tr("전체 영상 ")+verb,Clock(plan.Duration),()=>Export(sample,false));
        popup.Open();
    }
    async void Export(bool sample,bool region){
        if(render!=null){render.Cancel();return;}
        if(!Flush()||region&&plan.Region==null)return;Pause();bool gif=!sample&&codec.SelectedIndex==1;
        string path;
        if(sample)path=Path.Combine(Path.GetTempPath(),"Winshot-preview-"+Guid.NewGuid().ToString("N")+".mp4");
        else{
            var ext=gif?".gif":".mp4";
            var dlg=new Microsoft.Win32.SaveFileDialog{FileName=Path.GetFileNameWithoutExtension(plan.Clips[0].Source.Path)+(region?Tr("_선택구간"):Tr("_완성")),DefaultExt=ext,Filter=gif?"GIF|*.gif":"MP4|*.mp4"};
            if(dlg.ShowDialog(this)!=true)return;
            path=dlg.FileName;
        }
        var snapshot=plan;var range=region?snapshot.Region:null;
        render=new();Busy(true);Note(Tr("영상 처리 중…  Esc로 취소"));
        try{
            await Task.Run(()=>MovieRender.Export(snapshot,path,gif,sample,render.Token,done=>Dispatcher.BeginInvoke(()=>{if(render!=null){TaskbarItemInfo.ProgressValue=Clamp(done,0,1);Note(Trf("영상 처리 중   {0:P0}     Esc로 취소",done));}}),range));
            if(sample)PreviewResult(path);
            else{Note(Tr("내보내기 완료   ·   ")+path);if(MessageBox.Show(this,Tr("저장했습니다.\n")+path+Tr("\n\n파일 탐색기에서 확인할까요?"),"Winshot Studio",MessageBoxButton.YesNo,MessageBoxImage.Information)==MessageBoxResult.Yes)Reveal(path);}
        }catch(OperationCanceledException){Note(Tr("내보내기를 취소했습니다."));}
        catch(Exception ex){Msg(ex.Message,this);Note(Tr("내보내지 못했습니다. 저장 위치와 파일을 확인하세요."));}
        finally{
            if(sample)Media.Remove(path);
            render.Dispose();render=null;Busy(false);
            if(sample)Note(Tr("원본 영상과 편집 내용은 유지됩니다."));
        }
    }
    void PreviewResult(string path){
        var w=new Window{Owner=this,Title=Tr("Winshot  ·  결과 미리보기"),Width=Min(850,ActualWidth*.95),Height=Min(590,ActualHeight*.94),
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=B(Bg)};
        var video=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Manual,Stretch=Stretch.Uniform};
        var dock=new DockPanel();var controls=Row(ActionButton(Tr("처음부터"),()=>{video.Position=TimeSpan.Zero;video.Play();},90,true),
            Gap(ActionButton(Tr("일시 정지"),video.Pause,92),7),Gap(ActionButton(Tr("재생"),video.Play,65),7),Gap(ActionButton(Tr("닫기"),w.Close,65),7));
        DockPanel.SetDock(controls,Dock.Bottom);dock.Children.Add(Gap(controls,14,12,14,14));dock.Children.Add(video);w.Content=dock;
        w.Loaded+=(_,_)=>{video.Source=new Uri(path);video.Play();};
        video.MediaFailed+=(_,_)=>{if(w.IsVisible)Msg(Tr("미리보기용 Windows 미디어 코덱을 사용할 수 없습니다."),w);};
        w.Closed+=(_,_)=>video.Close();w.ShowDialog();
    }
    internal static async Task<string> TestLive(string source,string png){
        var w=new ClipStudio(null);
        try{
            w.Show();
            await w.OpenFile(source);
            if(!w.Has)throw new Exception("No media");
            for(int i=0;i<40&&w.poster.Source==null;i++)await Task.Delay(100);
            w.Busy(true);
            if(!w.export.IsEnabled||w.editArea.IsEnabled||w.TaskbarItemInfo.ThumbButtonInfos.Count!=3)throw new Exception("Windows taskbar, cancel or edit controls");
            w.Busy(false);
            if(w.poster.Source==null)throw new Exception("Preview extraction");
            w.Toggle();for(int i=0;i<100&&w.seek.Value<.18;i++)await Task.Delay(45);w.Pause();
            bool playable=w.seek.Value>.01;
            w.seek.Value=.85;w.Split();
            if(w.plan.Clips.Length!=2||w.selected!=1)throw new Exception("Split");
            w.caption.Text=Tr("테스트 자막");w.speed.SelectedIndex=5;
            w.cover=new(.1,.2,.2,.3);w.Flush();
            if(w.Active.Rate!=2||w.Active.Caption.Length<3)throw new Exception("Property update");
            w.Undo(false);if(w.Active.Rate!=1)throw new Exception("Undo");
            w.Undo(true);if(w.Active.Rate!=2)throw new Exception("Redo");
            w.ShowPanel(3);w.SetLook(w.look with{Frame=true,Aspect=1,Radius=26,Style=5});
            w.ShowPanel(4);w.dots=[new(1.05,.38,.44,1),new(1.5,.61,.39,1)];
            w.points=w.tracks[w.Active.Source.Path].With(w.dots);w.Dirty();w.Suggest();
            if(w.moves?.Length!=1||!w.Flush()||w.Active.Moves?.Length!=1)throw new Exception("Auto zoom UI");
            w.seek.Value=1.13;
            for(int i=0;i<35&&w.styled.Source==null;i++)await Task.Delay(100);
            if(w.styled.Source==null)throw new Exception("Live styled preview");
            var last=w.styled.Source;
            w.seek.Value=.85;w.speed.SelectedIndex=0;w.Toggle();await Task.Delay(1100);w.Pause();
            if(w.styled.Source==last)throw new Exception("Live effect playback did not advance");
            w.ShowPanel(2);w.CheckScaling();
            w.quality.IsDropDownOpen=true;await Task.Delay(200);w.quality.IsDropDownOpen=false;
            await Task.Delay(850);Check.RenderView(w.surface,png,(int)w.surface.ActualWidth,(int)w.surface.ActualHeight);
            if(!playable)throw new Exception("Studio preview did not advance");
            w.Pause();w.speed.SelectedIndex=2;
            await w.ImportFiles([DemoPath]);
            if(w.plan.Clips.Length!=3||w.selected!=2||w.moves?.Length!=2||w.points.Commands.Length!=3)throw new Exception("Windows Explorer import");
            w.ShowPanel(6);w.Jump(w.plan.Duration-1.5);w.Step(-1);
            if(w.selected!=2||Abs(w.seek.Value-6.0667)>.01)throw new Exception("Cross-clip seek");
            w.SelectTool(6);if(w.editArea.Visibility!=Visibility.Collapsed)throw new Exception("Collapse");
            w.ShowPanel(5);w.Width=775;w.Height=618;w.UpdateLayout();
            await Task.Delay(410);
            if(w.viewport.ActualWidth<240||w.viewport.ActualHeight<80)throw new Exception("Snap layout");
            Check.RenderView(w.surface,Path.Combine(Path.GetDirectoryName(png)!,"studio-snap.png"),(int)w.surface.ActualWidth,(int)w.surface.ActualHeight);
            w.Jump(.32);if(w.selected!=0||Abs(w.seek.Value-.32)>.01)throw new Exception("First clip");
            w.Jump(.93);if(w.selected!=1)throw new Exception("Second clip");
            double duration=w.plan.Duration;
            w.Jump(.35);w.MarkRange(true);w.Jump(1.29);w.MarkRange(false);
            if(w.plan.Region is not WorkRange range||Abs(range.From-.35)>.005||Abs(range.To-1.29)>.005||w.plan.Duration!=duration||w.plan.Clips.Length!=3)throw new Exception("Non-destructive I/O marks");
            w.RangeZoom();
            if(w.plan.Clips.Length!=3||w.plan.Clips.Take(2).Any(c=>c.Moves?.Length is not >0))throw new Exception("Across clips zoom");
            w.Undo(false);w.Jump(.45);w.FinishDrawing(4,new FrameBox(.1,.1,.14,.16),new());
            if(w.masks?.LastOrDefault() is not Shield mask||Abs(mask.From-.35)>.01||Abs(mask.To-.85)>.01)throw new Exception("Range mask");
            w.SetRange(new WorkRange(.25,.56,Tr("짧은 반복"),true));w.PlaySelection(false);
            double highest=0;bool wrapped=false;
            for(int i=0;i<100;i++){
                await Task.Delay(35);
                double current=w.ProjectTime(w.seek.Value);
                if(!w.playing||current<.21||current>.68)throw new Exception($"Loop stopped at {current:F3}, playing={w.playing}, note={w.status.Text}");
                if(highest>.39&&current<highest-.08){wrapped=true;break;}
                highest=Max(highest,current);
            }
            if(!wrapped)throw new Exception("Loop failed to return, max="+highest);
            w.Pause();w.SetRange(w.plan.Region! with{Loop=false});w.PlaySelection();
            for(int i=0;i<130&&w.playing;i++)await Task.Delay(35);
            if(w.playing||Abs(w.ProjectTime(w.seek.Value)-.56)>.04)throw new Exception("One-shot range");
            double join=w.plan.Duration-w.plan.Clips[^1].Duration;
            w.mute.IsChecked=true;
            w.SetRange(new WorkRange(join-.3,join+.32));w.PlaySelection();
            for(int i=0;i<135&&w.playing;i++)await Task.Delay(50);
            if(w.playing||w.selected!=2||Abs(w.seek.Value-.32)>.02)throw new Exception($"Cross-file range failed at {w.seek.Value:F3}, {w.status.Text}");
            w.SetRange(null);w.Jump(w.plan.Duration-7.55);w.SeekClick(1);
            if(Abs(w.seek.Value-1.32)>.01)throw new Exception("Seek click");
            w.SelectClick(w.ProjectTime(w.seek.Value));
            if(w.plan.Region==null||Abs(w.plan.Region.Length-2)>.01)throw new Exception("Click range");
            w.BeginSelection(new(w.LaneTime(1.8),8));w.DragSelection(w.LaneTime(.62));w.FinishSelection();
            if(Abs(w.plan.Region!.Length-1.18)>.01||w.plan.Clips.Length!=3)throw new Exception("Reverse range drag");
            var saved=w.plan.Region with{Name=Tr("발표 구간")};
            w.SetRange(saved,[saved,new(2.12,3.3,Tr("클릭 강조"))]);w.RangeMenu();await Task.Delay(150);
            if(w.visibleMenu?.Sheet.IsVisible!=true)throw new Exception("Range controls not visible");
            Check.RenderView(w.visibleMenu.Sheet,Path.Combine(Path.GetDirectoryName(png)!,"studio-sections.png"));
            w.visibleMenu.Close();await Task.Delay(70);w.Export(false);await Task.Delay(120);
            if(w.visibleMenu.Sheet.IsVisible!=true)throw new Exception("Export menu");
            w.visibleMenu.Close();
            return "Live studio playback OK, Snap layout, taskbar controls, import, cross-clip seek, range marks, drag, loop, mask, zoom, cross-file playback, click navigation and menus OK";
        }finally{w.changed=false;w.clean=w.plan;w.Close();}
    }
    internal static void TestUi(MoviePlan project,BitmapSource preview,string path){
        var studio=new ClipStudio(null){plan=project,clean=project};studio.poster.Source=preview;studio.Bind(0,null,true);
        Check.RenderView(studio.surface,path,1140,775);
        Check.RenderView(studio.surface,Path.Combine(Path.GetDirectoryName(path)!,"studio-compact.png"),960,615);
    }
    void CheckScaling(){
        ScaleStage(1.25);Expand(2);if(viewerZoom!=1.25||rulerScale!=2)throw new Exception("Stage and ruler");
        ScaleStage(0);Expand(0);
    }
}
