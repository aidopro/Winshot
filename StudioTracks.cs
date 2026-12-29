namespace Winshot;
sealed partial class ClipStudio {
    readonly StackPanel trackNames=Col();
    readonly Dictionary<string,BitmapSource[]> strips=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,float[]> peaks=new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> tracksRequested=new(StringComparer.OrdinalIgnoreCase);
    readonly SemaphoreSlim jobs=new(2);
    readonly Border cap=new(){Width=8,Height=10,Background=B("#48C2FF"),CornerRadius=new CornerRadius(1,1,4,4),IsHitTestVisible=false};
    bool compactTimeline,snap=true,draggingTrack;
    static Thumb Grip(double height,string color,string help){
        var grip=new Thumb{Width=9,Height=height,Background=B(color),Cursor=Cursors.SizeWE,ToolTip=help};
        grip.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Thumb">
  <Grid Background="Transparent"><Border Width="3" Background="{TemplateBinding Background}" CornerRadius="2"/></Grid>
</ControlTemplate>
""");
        return grip;
    }
    int zoomY,keysY,soundY,filmHeight;
    FrameworkElement BuildTracks(){
        var main=new DockPanel();
        needle.Background=B("#47C1FF");mix.Background=B("#39393C");mix.BorderBrush=B("#535357");
        var line=new DockPanel{Margin=new Thickness(16,5,15,5)};
        var snapBtn=IconButton("Snap",Tr("경계 · 클릭 지점에 맞춤"),()=>{},30);
        snapBtn.Background=B("#455C73");snapBtn.Click+=(_,_)=>{snap=!snap;snapBtn.Background=B(snap?"#455C73":"#00000000");Note(snap?Tr("구간 경계와 클릭 지점에 맞춥니다."):Tr("자유롭게 이동합니다."));};
        DockIn(line,Row(timelineTitle,Gap(total,9),VRule(),IconButton("Cut",Tr("재생 위치에서 분할   Ctrl + K"),Split),
            IconButton("Clone",Tr("클립 복제   Ctrl + D"),Duplicate),IconButton("Trash",Tr("선택한 클립 삭제   Delete"),Delete),
            IconButton("Left",Tr("앞으로 이동"),()=>Move(-1)),IconButton("Right",Tr("뒤로 이동"),()=>Move(1)),VRule(),snapBtn),Dock.Left);
        var right=Row(IconButton("Plus",Tr("오디오 파일 추가"),AttachSound,27),Gap(mix,5),IconButton("Trash",Tr("추가한 소리 삭제"),()=>{
            if(Flush()&&plan.Soundtrack!=null)Change(plan with{Soundtrack=null},selected,seek.Value);},30),VRule(),
            IconButton("Minus",Tr("타임라인 축소"),()=>Expand(.5),28),IconButton("Fit",Tr("타임라인 맞춤"),()=>Expand(0),30),
            IconButton("Plus",Tr("타임라인 확대"),()=>Expand(2),28));
        DockIn(line,right,Dock.Right);
        var rangeTools=RangeTools();
        DockIn(line,Gap(rangeTools,10),Dock.Left);
        line.SizeChanged+=(_,_)=>{
            bool small=line.ActualWidth<950;
            if(line.Children[0] is StackPanel left){
                foreach(int i in new[]{1,4,6,7,8})left.Children[i].Visibility=small?Visibility.Collapsed:Visibility.Visible;
            }
            sound.Visibility=line.ActualWidth<1250?Visibility.Collapsed:Visibility.Visible;
            mix.Visibility=small?Visibility.Collapsed:Visibility.Visible;
        };
        sound.TextTrimming=TextTrimming.CharacterEllipsis;sound.TextWrapping=TextWrapping.NoWrap;
        sound.TextAlignment=TextAlignment.Right;line.Children.Add(sound);
        DockIn(main,Pane(line,Chrome,new Thickness(0,0,0,1)),Dock.Top);
        trackNames.Width=100;trackNames.Margin=new Thickness(12,0,3,0);DockIn(main,Pane(trackNames,Chrome,new Thickness(0)),Dock.Left);
        rulerView.Content=lane;rulerView.Margin=new Thickness(0,0,14,9);main.Children.Add(rulerView);
        rulerView.SizeChanged+=(_,_)=>Ruler();
        rulerView.PreviewMouseWheel+=(_,e)=>{
            if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control))Expand(e.Delta>0?2:.5);
            else if(rulerScale>1)rulerView.ScrollToHorizontalOffset(rulerView.HorizontalOffset-e.Delta);
            else Step(e.Delta>0?-3:3);
            e.Handled=true;
        };
        lane.MouseLeftButtonDown+=(_,e)=>{
            if(!Has||render!=null)return;
            var pt=e.GetPosition(lane);
            if(pt.Y<25||Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)){
                BeginSelection(pt);e.Handled=true;return;
            }
            Jump(AtLane(pt.X));
            if(pt.Y>=zoomY&&pt.Y<keysY){
                if(e.ClickCount>1)AddCue(seek.Value);
                else{
                    int i=Array.FindIndex(moves??[],v=>v.From<=seek.Value&&v.To>=seek.Value);
                    if(i>=0){cueIndex=i;ShowPanel(5);Ruler();}
                }
            }else if(pt.Y>=keysY&&pt.Y<soundY)ShowPanel(6);
            else if(pt.Y>=soundY||pt.Y>=25&&e.ClickCount==2)ShowPanel(0);
            if(e.ClickCount==1)lane.CaptureMouse();e.Handled=true;
        };
        lane.MouseMove+=(_,e)=>{
            if(!lane.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed)return;
            if(dragStart!=null)DragSelection(e.GetPosition(lane).X);else Jump(AtLane(e.GetPosition(lane).X));
        };
        lane.MouseLeftButtonUp+=(_,_)=>{if(dragStart!=null)FinishSelection();else lane.ReleaseMouseCapture();};
        lane.LostMouseCapture+=(_,e)=>{if(e.OriginalSource==lane&&dragStart!=null){dragStart=null;draggingTrack=false;ghost=null;Ruler();}};
        return Pane(main,Chrome,new Thickness(0,1,0,0));
    }
    double AtLane(double x)=>plan.Duration*Clamp(x/Max(1,lane.Width),0,1);
    double LaneTime(double t)=>Clamp(t/plan.Duration,0,1)*lane.Width;
    void Step(int n){if(Has)Jump(ProjectTime(seek.Value)+n/30d);}
    void Jump(double t){
        if(!Has||!double.IsFinite(t)||loading||render!=null)return;
        Pause();t=Clamp(t,0,plan.Duration);int i=0;
        while(i<plan.Clips.Length-1&&t>=plan.Clips[i].Duration){t-=plan.Clips[i++].Duration;}
        var c=plan.Clips[i];double at=Clamp(c.Start+t*c.Rate,c.Start,c.End);
        if(i!=selected){if(!Flush())return;Bind(i,at);}else seek.Value=at;
        heldAt=Clamp(t-(c.End-c.Start)/c.Rate,0,c.Hold);
        ClockLabel();
    }
    void Expand(double factor){
        rulerScale=factor==0?1:Clamp(rulerScale*factor,1,64);Ruler();
        if(Has)rulerView.ScrollToHorizontalOffset(Max(0,LaneTime(ProjectTime(seek.Value))-rulerView.ActualWidth*.5));
    }
    void UpdateNeedle(){
        if(!Has||!double.IsFinite(lane.Width))return;
        double x=LaneTime(ProjectTime(seek.Value));
        Canvas.SetLeft(needle,Clamp(x,0,Max(1,lane.Width-2)));Canvas.SetLeft(cap,x-4);
        if(playing&&(x<rulerView.HorizontalOffset||x>rulerView.HorizontalOffset+rulerView.ActualWidth))rulerView.ScrollToHorizontalOffset(Max(0,x-12));
    }
    void Put(FrameworkElement item,double x,double y){
        Canvas.SetLeft(item,x);Canvas.SetTop(item,y);lane.Children.Add(item);
    }
    void NameTrack(string icon,string name,string color,int height,int panel){
        var label=Row(Gap(Symbol(icon,color,15),8),Gap(Txt(name,12,Light),11));
        var btn=Btn(label,()=>ShowPanel(panel),PanelNames[panel],"#38383B",Light,98,height-2);btn.HorizontalContentAlignment=HorizontalAlignment.Left;
        trackNames.Children.Add(Gap(btn,0,1,0,1));
    }
    static Border Band(double width,double height,string bg,int r=5)=>new(){Width=Max(width,1),Height=height,Background=B(bg),CornerRadius=new CornerRadius(r),ClipToBounds=true};
    static TextBlock TrackText(string label,string fg=Light,double max=1000){
        var text=Txt(label,11,fg,true);text.TextWrapping=TextWrapping.NoWrap;text.MaxWidth=Max(1,max);text.TextTrimming=TextTrimming.CharacterEllipsis;return text;
    }
    void Ruler(){
        if(!Has||draggingTrack)return;
        lane.Children.Clear();trackNames.Children.Clear();lane.Width=Max(1,Floor(rulerView.ActualWidth*rulerScale));
        int zH=compactTimeline?26:34,kH=compactTimeline?24:31,aH=compactTimeline?26:35;
        filmHeight=compactTimeline?37:53;zoomY=25+filmHeight;keysY=zoomY+zH;soundY=keysY+kH;
        lane.Height=rulerView.Height=needle.Height=soundY+aH;
        lane.Background=B(Base);
        trackNames.Children.Add(Gap(Txt(Tr("시간"),11,Gray),16,4,0,0));((TextBlock)trackNames.Children[0]).Height=21;
        NameTrack("Film",Tr("영상"),"#94B9FF",filmHeight,0);NameTrack("Focus",Tr("줌"),"#C6D5E6",zH,5);
        NameTrack("Keys",Tr("키 표시"),"#D7D7DD",kH,6);NameTrack("Wave",Tr("오디오"),"#B0DED4",aH,0);
        double ideal=plan.Duration*82/lane.Width, power=Pow(10,Floor(Log10(ideal)));
        double step=power*new[]{1d,2,5,10}.First(n=>n*power>=ideal);
        for(double t=0;t<plan.Duration;t+=step){
            double x=LaneTime(t);
            if(x<lane.Width-48)Put(Txt(step<.1?TimeSpan.FromSeconds(t).ToString(@"mm\:ss\.ff"):Clock(t),10.6,"#999AA8"),x+5,1);
            for(int j=0;j<5;j++)Put(Band(1,j==0?7:4,j==0?"#676978":"#3B3D48",0),LaneTime(t+step*j/5),j==0?17:20);
        }
        Put(Band(lane.Width,zH-4,"#3C3C3F"),0,zoomY+2);Put(Band(lane.Width,kH-4,"#3A3A3D"),0,keysY+2);
        double offset=0;int keyCount=0,zoomCount=0;
        for(int n=0;n<plan.Clips.Length;n++){
            var clip=n==selected?Draft():plan.Clips[n];double begin=offset;offset+=clip.Duration;
            double left=LaneTime(begin),width=Max(1,LaneTime(offset)-left-2);
            double X(double t)=>LaneTime(begin+Clamp(t-clip.Start,0,clip.End-clip.Start)/clip.Rate);
            PaintStrip(clip,left,width,n);
            PaintWave(clip,left,width,aH);
            if(!tracks.TryGetValue(clip.Source.Path,out var recorded))tracks[clip.Source.Path]=recorded=new PointerTrack(PointerTrack.Read(clip.Source.Path));
            var data=n==selected?points:recorded.With(clip.Dots);
            double prior=-10;
            foreach(var d in data.Clicks.Where(p=>p.Time>=clip.Start&&p.Time<clip.End)){
                double where=X(d.Time);if(where<prior+4)continue;prior=where;
                var dot=Band(8,8,d.Event==2?"#FFAE51":"#42CFFF",5);
                var marker=Box(dot,4,"#01000000",6);
                marker.Cursor=Cursors.Hand;dot.BorderBrush=B("#153E58");dot.BorderThickness=new Thickness(1);
                var clickTime=begin+(d.Time-clip.Start)/clip.Rate;
                marker.ToolTip=(d.Event==2?Tr("우클릭   "):Tr("클릭   "))+Stamp(clickTime)+Tr("   ·   두 번 누르면 구간 선택");
                marker.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;Jump(clickTime);if(e.ClickCount>=2)SelectClick(clickTime);};
                Put(marker,where-8,zoomY-14);
            }
            int index=0;
            foreach(var z in clip.Moves??[]){
                int i=index++;
                if(z.To<=clip.Start||z.From>=clip.End)continue;
                zoomCount++;double l=X(z.From),w=Max(2,X(z.To)-l-2);
                var name=(z.Auto?Tr("자동 줌   "):Tr("수동 줌   "))+Media.Num(z.Level)+"×";
                bool current=n==selected&&i==cueIndex;
                var bar=Band(w,zH-4,current?"#086BC6":"#314861");
                bar.BorderBrush=B(current?"#57B4FF":"#577C9F");bar.BorderThickness=new Thickness(1);
                bar.ToolTip=$"{name}     {Clock(z.From)} – {Clock(z.To)}";
                var text=TrackText(w>105?name:w>46?Media.Num(z.Level)+"×":"",Light,w-15);
                text.HorizontalAlignment=HorizontalAlignment.Center;bar.Child=text;Put(bar,l,zoomY+2);
                if(n==selected&&w>=22){
                    AddGrips(z,i,l,w,begin,zH);
                    if(z.From>=clip.Start&&z.To<=clip.End)MoveZoom(bar,z,i);
                }
            }
            if(look.Keys)foreach(var k in data.Commands.Where(p=>p.Time>=clip.Start&&p.Time<clip.End&&clip.HiddenKeys?.Contains(p.Time)!=true).Take(700)){
                keyCount++;var label=Shortcut.Name(k.Event);double pos=X(k.Time);
                var box=Band(Min(left+width-pos,Min(X(k.Time+look.KeyHold)-pos,Max(51,22+label.Length*6.5))),kH-5,"#49494D");
                box.ToolTip=label+"   "+Clock(k.Time);box.BorderBrush=B("#67676D");box.BorderThickness=new Thickness(1);
                var key=TrackText(label,"#F0F0F4",box.Width-7);key.HorizontalAlignment=HorizontalAlignment.Center;box.Child=key;
                Put(box,pos,keysY+2);
            }
        }
        if(keyCount==0)Put(Txt(look.Keys?Tr("키 표시 추가"):Tr("키 표시 꺼짐"),11,"#A7988D"),12,keysY+(kH-17)/2);
        if(zoomCount==0)Put(Txt(Tr("두 번 클릭하여 줌 추가"),11,"#A9A1C5"),12,zoomY+(zH-17)/2);
        RangeGrips();lane.Children.Add(needle);Put(cap,0,2);UpdateNeedle();
    }
    void SelectClick(double t){
        if(Has)SetRange(new WorkRange(Max(0,t-.65),Min(plan.Duration,t+1.35)));
    }
    void SeekClick(int sign){
        double at=ProjectTime(seek.Value),baseTime=0;
        var times=new List<double>();
        for(int i=0;i<plan.Clips.Length;i++){
            var c=plan.Clips[i];
            var track=i==selected?points:tracks[c.Source.Path].With(c.Dots);
            double offset=baseTime;
            times.AddRange(track.Clicks.Where(p=>p.Time>=c.Start&&p.Time<c.End).Select(p=>offset+(p.Time-c.Start)/c.Rate));
            baseTime+=c.Duration;
        }
        if(times.Count==0){Note(Tr("이 영상에는 분리된 클릭 기록이 없습니다."));return;}
        double target=sign>0?times.FirstOrDefault(t=>t>at+.02,times.First()):times.LastOrDefault(t=>t<at-.02,times.Last());
        Jump(target);rulerView.ScrollToHorizontalOffset(Max(0,LaneTime(target)-rulerView.ActualWidth*.5));
        Note(Trf("클릭   {0} / {1}   ·   {2}   ·   쉼표와 마침표로 이전·다음 클릭 이동",times.IndexOf(target)+1,times.Count,Stamp(target)));
    }
    void AddGrips(ZoomCue z,int index,double left,double width,double startOffset,int height){
        foreach(bool first in new[]{true,false}){
            var handle=Grip(height-14,"#DEEEFF",first?Tr("줌 시작 조정"):Tr("줌 끝 조정"));
            double edge=0;
            handle.DragStarted+=(_,_)=>{Pause();draggingTrack=true;edge=first?left:left+width+2;};
            handle.DragDelta+=(_,e)=>{edge=Clamp(edge+e.HorizontalChange,0,lane.Width);Canvas.SetLeft(handle,edge-(first?0:7));};
            handle.DragCompleted+=(_,_)=>{
                draggingTrack=false;cueIndex=index;var time=Clamp(Active.Start+(AtLane(edge)-startOffset)*Active.Rate,Active.Start,Active.End);
                if(snap){
                    var targets=points.Clicks.Select(d=>d.Time).Concat((moves??[]).Where((_,j)=>j!=index).SelectMany(d=>new[]{d.From,d.To})).Append(Active.Start).Append(Active.End).Append(seek.Value);
                    double closest=targets.Where(t=>t>=Active.Start&&t<=Active.End).MinBy(t=>Abs(time-t));
                    if(Abs(closest-time)<8*Active.Rate*plan.Duration/lane.Width)time=closest;
                }
                ShowPanel(5);EditCue(first?z with{From=time}:z with{To=time},true);
            };
            Put(handle,first?left+1:left+width-10,zoomY+7);
        }
    }
    void MoveZoom(Border bar,ZoomCue zone,int index){
        double left=Canvas.GetLeft(bar),click=0,delta=0;bar.Cursor=Cursors.Hand;
        bar.MouseLeftButtonDown+=(_,e)=>{
            Pause();click=e.GetPosition(lane).X;delta=0;draggingTrack=true;bar.CaptureMouse();e.Handled=true;
        };
        bar.MouseMove+=(_,e)=>{
            if(!bar.IsMouseCaptured)return;
            delta=Clamp((e.GetPosition(lane).X-click)*Active.Rate*plan.Duration/lane.Width,Active.Start-zone.From,Active.End-zone.To);
            Canvas.SetLeft(bar,left+delta*lane.Width/(Active.Rate*plan.Duration));
        };
        bar.LostMouseCapture+=(_,_)=>draggingTrack=false;
        bar.MouseLeftButtonUp+=(_,e)=>{
            if(!bar.IsMouseCaptured)return;
            bar.ReleaseMouseCapture();draggingTrack=false;
            cueIndex=index;ShowPanel(5);
            if(Abs(delta)*lane.Width/(Active.Rate*plan.Duration)>3){
                EditCue(zone with{From=zone.From+delta,To=zone.To+delta},true);
                seek.Value=Clamp((Current!.From+Current.To)*.5,Active.Start,Active.End);
            }else{Jump(AtLane(click));Ruler();}
            e.Handled=true;
        };
    }
    void TrimHandles(EditClip clip,double left,double width){
        foreach(bool begin in new[]{true,false}){
            var grip=Grip(filmHeight-20,"#F3F8FF",begin?Tr("드래그하여 클립 시작 변경"):Tr("드래그하여 클립 끝 변경"));
            double edge=begin?left:left+width,shift=0;
            grip.DragStarted+=(_,_)=>{Pause();draggingTrack=true;shift=0;};
            grip.DragDelta+=(_,e)=>{
                shift+=e.HorizontalChange;
                double seconds=shift*plan.Duration*clip.Rate/lane.Width;
                double time=begin?Clamp(clip.Start+seconds,0,clip.End-.032):Clamp(clip.End+seconds,clip.Start+.032,clip.Source.Duration);
                Note((begin?Tr("시작   "):Tr("끝   "))+Clock(time));
                Canvas.SetLeft(grip,Clamp(edge+shift,0,Max(1,lane.Width-10)));
            };
            grip.DragCompleted+=(_,e)=>{
                draggingTrack=false;
                if(e.Canceled||Abs(shift)<2||!Flush()){Ruler();return;}
                var c=Active;double delta=shift*plan.Duration*c.Rate/lane.Width;
                var next=begin?c with{Start=Clamp(c.Start+delta,0,c.End-.04)}:c with{End=Min(c.Source.Duration,Max(c.Start+.04,c.End+delta))};
                if(next!=c){var list=plan.Clips.ToArray();list[selected]=next;Change(plan with{Clips=list},selected,begin?next.Start:Max(next.Start,next.End-.04));}
                else Ruler();
            };
            Put(grip,begin?left+1:left+width-10,35);
        }
    }
    void PaintStrip(EditClip c,double left,double width,int n){
        var panel=new Grid{ClipToBounds=true,Background=B("#1C365A")};
        strips.TryGetValue(c.Source.Path,out var images);
        int count=Clamp((int)Ceiling(width/80),1,80);
        if(c.Cover!=null||c.Masks?.Length>0)count=0;
        var frames=new UniformGrid{Rows=1,Columns=count,Opacity=.94};
        for(int j=0;j<count;j++){
            double at=c.Start+(c.End-c.Start)*(j+.5)/count;
            var src=images?.Length>0?images[Min(images.Length-1,(int)(at/c.Source.Duration*images.Length))]:n==selected?poster.Source:null;
            if(src!=null)frames.Children.Add(new Image{Source=src,Stretch=Stretch.UniformToFill,ClipToBounds=true});
        }
        panel.Children.Add(frames);
        var title=$"{n+1:00}   {Path.GetFileName(c.Source.Path)}"+(count==0?Tr("    가림 적용"):"")+(c.Rate==1?"":$"    {c.Rate}×")+(c.Lines?.Length>0||c.Caption.Length>0?"   CC":"")+(c.CameraPath!=null?"    CAM":"");
        var label=Box(TrackText(title,Light,width-25),4,"#D3111828",4);label.HorizontalAlignment=HorizontalAlignment.Left;label.VerticalAlignment=VerticalAlignment.Center;
        panel.Children.Add(Gap(label,7));
        var box=Band(width,filmHeight-4,"#1F3454");box.BorderThickness=new Thickness(n==selected?2:1);
        box.BorderBrush=B(n==selected?"#63B8FF":"#4F6593");box.Child=panel;box.ToolTip=title+"    "+Clock(c.Duration);Put(box,left,27);
        if(n==selected&&width>=42&&c.End-c.Start>=.05)TrimHandles(c,left,width);

    }
    void PaintWave(EditClip c,double left,double width,int height){
        var band=Band(width,height-4,c.Source.Audio?"#38383B":"#353537");
        if(!c.Source.Audio||!peaks.TryGetValue(c.Source.Path,out var values)||values.Length==0)
            band.Child=Gap(TrackText(!c.Source.Audio?Tr("원본 소리 없음"):peaks.ContainsKey(c.Source.Path)?Tr("파형 없음"):Tr("파형 분석 중"),"#B6C4DA",width-10),10);
        else{
            var wave=new StreamGeometry();double center=(height-4)*.5;
            using(var stroke=wave.Open()){
                double pitch=Max(2.4,width/4800);
                for(double x=0;x<width;x+=pitch){
                    double start=c.Start+c.Duration*c.Rate*x/width;int lo=(int)(start*50);
                    int hi=Min(values.Length,(int)Ceiling((start+c.Duration*c.Rate*pitch/width)*50));
                    float v=0;for(int j=lo;j<hi&&start<c.End;j++)v=Max(v,values[j]);
                    double level=Clamp(v*center*c.Volume,.6,center-1);
                    stroke.BeginFigure(new(x,center-level),false,false);stroke.LineTo(new(x,center+level),true,false);
                }
            }
            wave.Freeze();
            band.Child=new System.Windows.Shapes.Path{Data=wave,Stroke=B("#8EB5D6"),StrokeThickness=1.5,Opacity=plan.Mute?.28:.94};
        }
        Put(band,left,soundY+2);
    }
    static float[] ReadPeaks(VideoFile f,CancellationToken ct){
        if(!f.Audio)return [];
        using var p=Media.Run(["-nostdin","-protocol_whitelist","file,pipe","-i",f.Path,"-t","14400","-vn","-ac","1","-ar","2000","-f","s16le","pipe:1"],true);
        using var kill=ct.Register(()=>{try{p.Kill();}catch{}});
        var log=p.StandardError.ReadToEndAsync();var bytes=new byte[80];var values=new List<float>();
        var stream=p.StandardOutput.BaseStream;
        while(stream.ReadAtLeast(bytes,80,false)==80){
            int peak=0;for(int i=0;i<80;i+=2)peak=Max(peak,Abs((int)BitConverter.ToInt16(bytes,i)));
            values.Add((float)Sqrt(peak/32768d));
        }
        p.WaitForExit();ct.ThrowIfCancellationRequested();return values.ToArray();
    }
    async void LoadTracks(){
        var token=lifetime.Token;
        foreach(var f in plan.Clips.Select(c=>c.Source).Distinct()){
            if(!tracksRequested.Add(f.Path))continue;
            try{
                await jobs.WaitAsync(token);
                try{
                    var frames=new List<BitmapSource>();
                    int count=Clamp((int)(f.Duration/2),2,6);
                    for(int i=0;i<count;i++){
                        token.ThrowIfCancellationRequested();
                        var image=await f.Still((i+.22)*f.Duration/count,token);
                        double ratio=Min(1,140d/image.PixelWidth);
                        var scaled=new TransformedBitmap(image,new ScaleTransform(ratio,ratio));
                        frames.Add(Pixels.From(Pixels.Read(scaled),scaled.PixelWidth,scaled.PixelHeight));
                        if(i==0){strips[f.Path]=frames.ToArray();Ruler();}
                    }
                    strips[f.Path]=frames.ToArray();
                    if(f.Audio)peaks[f.Path]=await Task.Run(()=>ReadPeaks(f,token),token);
                }finally{jobs.Release();}
            }catch(OperationCanceledException){return;}catch{peaks[f.Path]=[];}
            if(!closed)Ruler();
        }
    }
}
