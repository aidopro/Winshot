namespace Winshot;
using System.Text.Json.Serialization;

// In/out points use elapsed project time, after speed changes and frame holds.
// They never modify source times or insert a cut.
internal sealed record WorkRange(double From,double To,string Name="",bool Loop=false){
    [JsonIgnore] public double Length=>To-From;
    public bool Valid(double duration)=>From>=0&&To<=duration+.0001&&Length>=.09999&&double.IsFinite(Length)&&Name!=null&&Name.Length<=80;
    internal static MoviePlan Fit(MoviePlan p){
        if(p.Region==null&&p.Regions==null)return p;
        var len=p.Duration;
        if((p.Region==null||p.Region.Valid(len))&&p.Regions?.All(r=>r.Valid(len))!=false)return p;
        WorkRange? Cut(WorkRange? r)=>r==null||r.From+.09999>len?null:r with{To=Min(len,r.To)};
        return p with{Region=Cut(p.Region),Regions=p.Regions?.Select(Cut).OfType<WorkRange>().ToArray()};
    }
}

sealed partial class ClipStudio {
    Button rangeLabel=null!,loopButton=null!,inButton=null!,outButton=null!,clearButton=null!;
    bool rangeOnce;
    double heldAt;
    double? dragStart;
    WorkRange? ghost;
    readonly Canvas rangeView=new(){IsHitTestVisible=false};
    bool PlayingRegion=>plan.Region!=null&&(plan.Region.Loop||rangeOnce);
    static string Stamp(double t)=>TimeSpan.FromSeconds(Max(0,t)).ToString(t>=3600?@"hh\:mm\:ss\.ff":@"mm\:ss\.ff");
    FrameworkElement RangeTools(){
        Button Mini(string name,string tip,Action run,int w)=>Btn(name,run,tip,"#444448",Light,w,28);
        inButton=Mini(Tr("I  시작"),Tr("선택 영역 시작   I"),()=>MarkRange(true),54);
        outButton=Mini(Tr("끝  O"),Tr("선택 영역 끝   O"),()=>MarkRange(false),54);
        rangeLabel=Mini(Tr("구간 선택    ⌄"),Tr("구간 설정, 저장, 재생, 내보내기"),RangeMenu,123);
        loopButton=IconButton("Loop",Tr("선택 구간 반복   R"),ToggleLoop,28);
        clearButton=IconButton("Close",Tr("선택 해제   Alt + X"),()=>SetRange(null),26);
        var row=Row(inButton,Gap(outButton,3),Gap(rangeLabel,6),Gap(loopButton,4),clearButton);
        row.VerticalAlignment=VerticalAlignment.Center;
        return row;
    }
    void UpdateRangeBar(){
        var r=ghost??plan.Region;
        bool small=surface.ActualWidth<1160,slim=surface.ActualWidth<930;
        inButton.Width=outButton.Width=small?28:54;
        inButton.Content=small?"I":Tr("I  시작");outButton.Content=small?"O":Tr("끝  O");
        rangeLabel.Width=slim?72:small?110:171;
        rangeLabel.FontSize=slim?11:12;
        rangeLabel.Content=r==null?(slim?Tr("구간  ⌄"):plan.Regions is {Length:>0}?Trf("저장 구간 {0}   ⌄",plan.Regions.Length):Tr("구간 선택   ⌄")):small?Trf("{0:0.##}초  ⌄",r.Length):$"{Stamp(r.From)}  –  {Stamp(r.To)}   ⌄";
        rangeLabel.Background=B(r==null?"#424246":"#135FA8");
        rangeLabel.ToolTip=r==null?Tr("시간 눈금을 드래그하거나 I와 O로 구간 지정"):Trf("{0}   {1} – {2}   ·   {3:0.###}초",r.Name,Stamp(r.From),Stamp(r.To),r.Length);
        loopButton.IsEnabled=r!=null;clearButton.IsEnabled=r!=null;
        loopButton.Background=B(r?.Loop==true?Blue:"#00444444");
        loopButton.Visibility=clearButton.Visibility=slim?Visibility.Collapsed:Visibility.Visible;
    }
    void MarkRange(bool first){
        if(!Has)return;
        var t=ProjectTime(seek.Value);
        double a=first?t:plan.Region?.From??0,b=!first?t:plan.Region?.To??plan.Duration;
        if(b-a<.1){if(first)b=plan.Duration;else a=0;}
        SetRange(new WorkRange(a,b,Loop:plan.Region?.Loop??false));
    }
    void SetRange(WorkRange? r,WorkRange[]? saved=null){
        if(!Has||!Flush())return;
        if(r?.Valid(plan.Duration)==false){Note(Tr("0.1초 이상으로 구간을 지정하세요."));Ruler();return;}
        if(r==plan.Region&&saved==null){Ruler();return;}
        Pause();rangeOnce=false;
        past.Push((plan,selected));future.Clear();
        plan=plan with{Region=r,Regions=saved??plan.Regions};
        RenderStrip(false);Ruler();due=DateTime.UtcNow.AddSeconds(1.5);
        if(tabIndex==5)ShowPanel(5,true);
        Note(r==null?Tr("구간 선택을 해제했습니다. 영상은 그대로 유지됩니다."):Trf("선택한 구간   {0} – {1}   ·   {2:0.##}초   ·   R 반복 재생",Stamp(r.From),Stamp(r.To),r.Length));
    }
    void ToggleLoop(){
        if(plan.Region is not WorkRange r){Note(Tr("시간 눈금을 드래그해서 반복할 구간을 먼저 선택하세요."));return;}
        SetRange(r with{Loop=!r.Loop});
        if(!r.Loop)PlaySelection(false);
    }
    void PlaySelection(bool once=true){
        if(!Flush()||plan.Region==null)return;
        Pause();rangeOnce=once;
        Jump(plan.Region.From);
        Toggle();
    }
    bool ReachedOut(double at){
        if(!PlayingRegion||plan.Region is not WorkRange r||at<r.To-.0001)return false;
        Pause();rangeOnce=false;
        if(r.Loop)PlaySelection(false);else Jump(r.To);
        return true;
    }
    // Range actions share the inspector's typography and spacing. Keep saved sections
    // visible in one list instead of hiding the play controls in nested menus.
    sealed class StudioMenu {
        readonly Popup popup;
        readonly StackPanel content=new(){Width=292,Background=Brushes.Transparent};
        public StudioMenu(FrameworkElement anchor,bool above=false){
            var scroller=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=Min(490,SystemParameters.WorkArea.Height*.68)};
            var sheet=Box(scroller,7,"#FBFBFD",14);
            sheet.BorderBrush=B("#D6D7DD");sheet.BorderThickness=new Thickness(1);
            sheet.Effect=new System.Windows.Media.Effects.DropShadowEffect{Opacity=.23,BlurRadius=16,ShadowDepth=3,Direction=270};
            popup=new Popup{PlacementTarget=anchor,StaysOpen=false,Placement=above?PlacementMode.Top:PlacementMode.Bottom,
                AllowsTransparency=true,Child=Box(Gap(sheet,13,10,13,14)),HorizontalOffset=-9,VerticalOffset=above?8:-5};
            popup.Child.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){popup.IsOpen=false;anchor.Focus();e.Handled=true;}};
            KeyboardNavigation.SetDirectionalNavigation(content,KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetTabNavigation(content,KeyboardNavigationMode.Cycle);
        }
        public void Header(string text)=>content.Children.Add(Gap(Txt(text,11,PSub,true),11,5,9,6));
        public void Rule()=>content.Children.Add(Gap(new Border{Height=1,Background=B(Line)},8,5,8,5));
        public void Add(string icon,string text,string key,Action handler,bool enabled=true,bool active=false){
            var label=new DockPanel();var hint=Txt(key,11,active?PLink:PSub);
            DockPanel.SetDock(hint,Dock.Right);label.Children.Add(hint);
            label.Children.Add(Row(Symbol(icon,active?Blue:PSub,16),Gap(Txt(text,13,active?PLink:PInk,active),10)));
            var b=Btn(label,()=>{popup.IsOpen=false;handler();},"",active?"#DFEDFF":"#00000000",PInk,0,32);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Padding=new Thickness(10,0,11,0);
            b.IsEnabled=enabled;content.Children.Add(b);
        }
        public void Section(WorkRange r,Action select,Action play,Action remove,bool selected){
            var caption=Txt(r.Name,13,selected?PLink:PInk,true);
            caption.TextWrapping=TextWrapping.NoWrap;caption.TextTrimming=TextTrimming.CharacterEllipsis;caption.Width=190;
            var label=Col(caption,Gap(Txt(Stamp(r.From)+"   –   "+Stamp(r.To),11,PSub),0,1));
            var pick=Btn(label,()=>{popup.IsOpen=false;select();},r.Name,selected?"#DFEDFF":"#EFF0F4",PInk,211,45);
            content.Children.Add(Gap(Row(pick,Gap(HeaderIcon("Play",Tr("구간 재생"),()=>{popup.IsOpen=false;play();},33),4),
                HeaderIcon("Trash",Tr("저장 목록에서 삭제"),()=>{popup.IsOpen=false;remove();},33)),1,2,0,2));
        }
        public FrameworkElement Sheet=>(FrameworkElement)popup.Child;
        public void Close()=>popup.IsOpen=false;
        public void Open(){
            popup.IsOpen=true;
            content.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }
    StudioMenu? visibleMenu;
    void RangeMenu(){
        if(!Has||render!=null)return;
        var menu=visibleMenu=new StudioMenu(rangeLabel,true);
        var picked=plan.Region;
        bool active=picked!=null;
        menu.Header(picked==null?Tr("구간 선택"):Trf("{0}    –    {1}     ·     {2:0.##}초",Stamp(picked.From),Stamp(picked.To),picked.Length));
        menu.Add("Save",Tr("시간 직접 지정 · 이름 저장"),"",RangeDialog);
        menu.Add("Left",Tr("현재 위치를 시작으로"),"I",()=>MarkRange(true));
        menu.Add("Next",Tr("현재 위치를 끝으로"),"O",()=>MarkRange(false));
        menu.Rule();
        menu.Add("Play",Tr("선택 구간 재생"),"Shift  Space",()=>PlaySelection(),active);
        menu.Add("Loop",picked?.Loop==true?Tr("반복 끄기"):Tr("구간 반복"),"R",ToggleLoop,active,picked?.Loop==true);
        menu.Add("Focus",Tr("선택 구간에 줌 적용"),"",RangeZoom,active);
        menu.Add("Export",Tr("선택 구간만 내보내기"),"",()=>Export(false,true),active);
        menu.Add("Captions",Tr("선택 구간 자막 저장"),"SRT",()=>WriteCaptions(true),active);
        menu.Add("Close",Tr("선택 해제"),"Alt  X",()=>SetRange(null),active);
        if(plan.Regions?.Length>0){
            menu.Rule();menu.Header(Trf("저장한 구간    {0}",plan.Regions.Length));
            foreach(var r in plan.Regions)menu.Section(r,()=>{SetRange(r);Jump(r.From);},
                ()=>{SetRange(r);PlaySelection();},
                ()=>SetRange(plan.Region,plan.Regions!.Where(p=>p!=r).ToArray()),picked==r);
        }
        menu.Open();
    }
    static double ReadClock(string value){
        double v=0;var parts=value.Trim().Replace(',','.').Split(':');
        if(parts.Length>3)throw new FormatException();
        foreach(var s in parts){
            if(!double.TryParse(s,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double x)||!double.IsFinite(x)||x<0)throw new FormatException();
            v=v*60+x;
        }
        return v;
    }
    void RangeDialog(){
        if(!Flush())return;Pause();
        var r=plan.Region??new WorkRange(0,plan.Duration);
        var dialog=new Window{Owner=this,Title=Tr("구간 설정"),Background=B(Paper),WindowStartupLocation=WindowStartupLocation.CenterOwner,
            ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.WidthAndHeight,FontFamily=Korean};
        var a=Field(146);var b=Field(146);var name=Field(308);name.MaxLength=80;
        a.Text=Media.Num(r.From);b.Text=Media.Num(r.To);name.Text=string.IsNullOrEmpty(r.Name)?Tr("구간 ")+((plan.Regions?.Length??0)+1):r.Name;
        var hint=Txt(Tr("초 또는 분:초로 입력하세요.    전체 ")+Stamp(plan.Duration),12,PSub);
        void Finish(bool remember){
            try{
                var range=new WorkRange(ReadClock(a.Text),ReadClock(b.Text),remember?name.Text.Trim():"",r.Loop);
                if(!range.Valid(plan.Duration)||remember&&range.Name.Length==0)throw new FormatException();
                var next=remember?(plan.Regions??[]).Where(k=>k.Name!=range.Name).Append(range).OrderBy(k=>k.From).ToArray():null;
                SetRange(range,next);Jump(range.From);dialog.DialogResult=true;
            }catch(FormatException){hint.Text=Tr("이름과 시간을 확인하세요. 최소 길이는 0.1초입니다.");hint.Foreground=B("#B32D35");}
        }
        var ok=ActionButton(Tr("이름 저장"),()=>Finish(true),108,true);
        var cancel=ActionButton(Tr("취소"),dialog.Close,68);cancel.IsCancel=true;
        var col=Col(Label(Tr("저장할 이름")),Gap(name,0,5),Gap(Row(Col(Label(Tr("시작")),Gap(a,0,5)),Gap(Col(Label(Tr("끝")),Gap(b,0,5)),16)),0,13),
            Gap(hint,0,8),Gap(Row(cancel,Gap(ActionButton(Tr("선택만 하기"),()=>Finish(false),107),13),Gap(ok,12)),0,19));
        dialog.Content=Gap(col,21,18,21,20);dialog.ShowDialog();
    }
    void RangeZoom(){
        if(!Flush()||plan.Region is not WorkRange r)return;
        Pause();double elapsed=0;var clips=plan.Clips.ToArray();int affected=0,first=-1;
        for(int i=0;i<clips.Length;i++){
            var c=clips[i];var start=elapsed;elapsed+=c.Duration;
            if(r.To<=start||r.From>=elapsed)continue;
            double a=c.Start+Max(0,r.From-start)*c.Rate,b=Min(c.End,c.Start+(r.To-start)*c.Rate);
            if(b-a<.2)continue;
            var zones=new List<ZoomCue>();
            foreach(var z in c.Moves??[]){
                if(z.To<=a||z.From>=b){zones.Add(z);continue;}
                if(a-z.From>=.2)zones.Add(z with{To=a});
                if(z.To-b>=.2)zones.Add(z with{From=b});
            }
            var path=PointerTrack.For(c);var p=path.Focus((a+b)*.5);
            var (attack,release)=ZoomCue.Ramps(look.Transition);
            zones.Add(new ZoomCue(a,b,p?.X??.5,p?.Y??.5,look.Level,attack,release,p!=null));
            clips[i]=c with{Moves=zones.OrderBy(z=>z.From).ToArray()};
            if(first<0)first=i;
            affected++;
        }
        if(first<0){Note(Tr("줌을 넣을 클립에서 원본 기준 0.2초 이상을 선택하세요."));return;}
        Change(plan with{Clips=clips},first);
        double origin=plan.Clips.Take(first).Sum(c=>c.Duration);
        cueIndex=Array.FindIndex(moves!,z=>Abs(z.From-Active.Start-Max(0,r.From-origin)*Active.Rate)<.001);
        if(Current!=null)seek.Value=(Current.From+Current.To)*.5;
        ShowPanel(5);Ruler();Note(Trf("선택 구간에 줌을 적용했습니다.   ·   클립 {0}개   ·   Ctrl + Z로 취소",affected));
    }
    void DrawRange(){
        rangeView.Children.Clear();rangeView.Width=lane.Width;rangeView.Height=lane.Height;
        var r=ghost??plan.Region;UpdateRangeBar();
        foreach(var saved in plan.Regions??[]){
            if(saved==r)continue;
            Add(Band(Max(2,LaneTime(saved.To)-LaneTime(saved.From)),3,"#7899AC",1),LaneTime(saved.From),21);
        }
        if(r==null)return;
        double x=LaneTime(r.From),y=LaneTime(r.To);
        void Add(Border b,double pos,double top){Canvas.SetLeft(b,pos);Canvas.SetTop(b,top);rangeView.Children.Add(b);}
        if(x>=1)Add(Band(x,lane.Height,"#6006070A",0),0,0);
        if(y<lane.Width)Add(Band(lane.Width-y,lane.Height,"#6006070A",0),y,0);
        Add(Band(y-x,22,"#2A38ABFF",3),x,0);Add(Band(y-x,3,"#4CC7FF",1),x,21);
        foreach(double edge in new[]{x,y})Add(Band(1.5,lane.Height,"#76D0FF",0),edge-.75,0);
    }
    void RangeGrips(){
        Put(rangeView,0,0);DrawRange();
        if(plan.Region is not WorkRange r)return;
        foreach(bool first in new[]{true,false}){
            double anchor=LaneTime(first?r.From:r.To);
            var grip=Grip(19,"#E2F7FF",first?Tr("구간 시작 이동"):Tr("구간 끝 이동"));
            grip.Width=11;grip.Background=B("#8CDCFF");
            double Spot(double pos)=>Clamp(pos+(first?-8:-3),0,Max(0,lane.Width-11));
            grip.DragStarted+=(_,_)=>{Pause();draggingTrack=true;ghost=r;};
            grip.DragDelta+=(_,_)=>{
                var x=AtLane(Mouse.GetPosition(lane).X);
                ghost=first?r with{From=Min(x,r.To-.1)}:r with{To=Max(x,r.From+.1)};
                Canvas.SetLeft(grip,Spot(LaneTime(first?ghost.From:ghost.To)));DrawRange();
            };
            grip.DragCompleted+=(_,e)=>{
                draggingTrack=false;var next=ghost;ghost=null;
                if(!e.Canceled&&next!=null)SetRange(next);else Ruler();
            };
            Put(grip,Spot(anchor),1);
        }
    }
    void BeginSelection(Point point){
        Pause();dragStart=AtLane(point.X);draggingTrack=true;lane.CaptureMouse();
    }
    void DragSelection(double x){
        if(dragStart is not double start)return;
        double t=AtLane(x);
        if(Abs(LaneTime(start)-LaneTime(t))<3){ghost=null;DrawRange();return;}
        ghost=new WorkRange(Min(start,t),Max(start,t),Loop:plan.Region?.Loop??false);DrawRange();
    }
    void FinishSelection(){
        var start=dragStart;var result=ghost;ghost=null;dragStart=null;draggingTrack=false;
        lane.ReleaseMouseCapture();
        if(start==null)return;
        if(result==null){Jump(start.Value);return;}
        SetRange(result);
        if(result.Valid(plan.Duration))Jump(result.From);
    }
}
