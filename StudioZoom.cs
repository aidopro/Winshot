namespace Winshot;
sealed partial class ClipStudio {
    readonly Canvas lane=new(){Height=29,Background=B("#121926"),ClipToBounds=true};
    readonly ScrollViewer rulerView=new(){HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Height=29};
    readonly Border needle=new(){Width=2,Height=29,Background=Brushes.White,IsHitTestVisible=false};
    readonly Button viewScale=ActionButton(Tr("맞춤"),()=>{},66,false,Tr("편집 화면을 창에 맞춤  Ctrl + 0"));
    double rulerScale=1,viewerZoom=1;
    Point? panning;
    readonly TranslateTransform panView=new();
    ZoomCue? Current=>cueIndex>=0&&cueIndex<(moves?.Length??0)?moves![cueIndex]:null;
    void ScaleStage(double by){
        viewerZoom=by==0?1:Clamp(viewerZoom*by,.25,8);
        if(viewerZoom<=1)panView.X=panView.Y=0;
        viewScale.Content=Abs(viewerZoom-1)<.001?Tr("맞춤"):$"{viewerZoom:P0}";
        imageArea.RenderTransformOrigin=new Point(.5,.5);
        imageArea.RenderTransform=new TransformGroup{Children={new ScaleTransform(viewerZoom,viewerZoom),panView}};
        Note(Tr("편집 화면 배율입니다. 내보낼 영상에는 줌 탭에서 구간을 지정하세요."));
    }
    void Suggest(){
        if(!Has||!Flush())return;
        Pause();
        var found=ZoomCue.Suggest(Active,points,look);
        if(!found.Any(m=>m.Auto)){
            ShowPanel(5);Note(Tr("이 구간에 새 클릭이 없습니다. 포인터 탭에서 직접 클릭을 추가하거나 수동 줌을 사용하세요."));return;
        }
        moves=found;cueIndex=Array.FindIndex(found,z=>z.Auto);
        seek.Value=(Current!.From+Current.To)*.5;
        ShowPanel(5);Dirty();
        Note(Trf("클릭을 묶어 자동 줌 {0}개를 만들었습니다. 재생으로 확인하세요.",moves.Count(v=>v.Auto)));
    }
    void AddCue(double at){
        if(!Has)return;
        Pause();at=Clamp(at,Active.Start,Active.End);
        var existing=moves??[];int i=Array.FindIndex(existing,z=>z.From<=at&&at<z.To);
        if(i>=0){cueIndex=i;ShowPanel(5);Note(Tr("이미 줌이 있는 구간입니다. 시간을 조정하거나 다른 지점을 고르세요."));Ruler();return;}
        double before=Max(Active.Start,existing.Where(z=>z.To<=at).Select(z=>z.To).DefaultIfEmpty(Active.Start).Max());
        double after=Min(Active.End,existing.Where(z=>z.From>at).Select(z=>z.From).DefaultIfEmpty(Active.End).Min());
        if(after-before<.25){Note(Tr("줌을 추가하려면 0.25초 이상 비어 있는 지점을 선택하세요."));return;}
        double a=Max(before,Min(at-.55,after-.3)),b=Min(after,a+2.6);
        var (enter,exit)=ZoomCue.Ramps(look.Transition);
        var p=points.Focus(at);
        var cue=new ZoomCue(a,b,p?.X??.5,p?.Y??.5,look.Level,enter,exit);
        moves=existing.Append(cue).OrderBy(z=>z.From).ToArray();cueIndex=Array.IndexOf(moves,cue);
        seek.Value=(a+b)*.5;ShowPanel(5);Dirty();
    }
    void EditCue(ZoomCue update,bool rebuild=false){
        if(Current==null)return;
        var candidate=moves!.ToArray();
        if(!update.Valid()||update.To-update.From<.2||update.To>Active.Source.Duration+.001||update.To<=Active.Start||update.From>=Active.End||
            candidate.Where((z,i)=>i!=cueIndex).Any(z=>z.Intersects(update))){
            Note(Tr("줌은 서로 겹치지 않게 0.2초 이상 지정하세요."));Ruler();return;
        }
        candidate[cueIndex]=update;
        moves=candidate.OrderBy(x=>x.From).ToArray();cueIndex=Array.IndexOf(moves,update);
        Dirty(rebuild);
    }
    void FinishDrawing(int mode,FrameBox r,Point start){
        double x=Clamp(start.X/Max(1,marks.ActualWidth),0,1),y=Clamp(start.Y/Max(1,marks.ActualHeight),0,1);
        if(mode==3&&Current!=null){
            var cue=Current with{Follow=false,X=x,Y=y};
            if(r.Width>.02&&r.Height>.02)cue=cue with{X=r.X+r.Width/2,Y=r.Y+r.Height/2,Level=Round(Clamp(1/Max(r.Width,r.Height),1.2,5),2)};
            EditCue(cue);seek.Value=Clamp((cue.From+cue.To)/2,Active.Start,Active.End);
        }
        if(mode==4&&r.Width>.003&&r.Height>.003){
            double a=Active.Start,b=Active.End;
            if(plan.Region is WorkRange slice){
                double origin=plan.Clips.Take(selected).Sum(c=>c.Duration);
                a+=Max(0,slice.From-origin)*Active.Rate;
                b=Min(b,Active.Start+(slice.To-origin)*Active.Rate);
                if(b-a<.001){DrawMode(0);Note(Tr("선택 구간 안의 클립으로 이동해 주세요. 정지 화면만 따로 가릴 수 없습니다."));return;}
            }
            masks=[..masks??[],new Shield(a,b,r)];
        }
        if(mode==5){
            dots=[..dots??[],new PointerDot(seek.Value,x,y,1)];look=look with{Show=true};
            points=tracks[Active.Source.Path].With(dots);
        }
        DrawMode(0);Dirty(true);
    }
    StackPanel ZoomPanel(){
        var automatic=ActionButton(Tr("자동 줌"),Suggest,131);
        var manual=ActionButton(Tr("＋  수동 줌"),()=>AddCue(seek.Value),131);
        var off=Current?.Auto==false?automatic:manual;
        off.Background=Brushes.Transparent;off.Effect=null;off.Foreground=B(PSub);
        var group=Group(Box(Row(automatic,manual),3,"#E1E1E6",9),
            Tip(points.Activity.Length==0?Tr("클릭 기록이 없으면 포인터 탭에서 위치를 추가하거나 수동 줌을 사용하세요."):Trf("●  클릭 {0}회    /    줌 {1}개",points.Clicks.Count(d=>d.Time>=Active.Start&&d.Time<Active.End),moves?.Count(m=>m.To>Active.Start&&m.From<Active.End)??0),Aqua));
        group.Children.Add(Slide(Tr("줌 · 이동 속도"),look.MotionSpeed,.25,3,.05,x=>SetLook(look with{MotionSpeed=x})," ×"));
        group.Children.Add(Slide(Tr("모션 블러"),look.BlurMotion,0,100,1,x=>SetLook(look with{BlurMotion=(int)x})));
        group.Children.Add(Slide(Tr("블러 노출 시간"),look.Shutter,5,120,1,x=>SetLook(look with{Shutter=(int)x})," ms"));
        group.Children.Add(Rule());
        if(Current is ZoomCue z){
            var inside=Col();
            var a=Field(68);var b=Field(68);a.Text=Media.Num(z.From);b.Text=Media.Num(z.To);
            inside.Children.Add(Sides(Row(Txt(Trf("구간 {0}",cueIndex+1),14,PInk,true),Gap(Box(Txt(z.Auto?Tr("자동"):Tr("수동"),11,PLink,true),4,"#E4EFFD",5),8)),ActionButton(Tr("삭제"),()=>{
                moves=moves!.Where((m,i)=>i!=cueIndex).ToArray();cueIndex=Min(cueIndex,moves.Length-1);Dirty(true);
            },59)));
            inside.Children.Add(Gap(Label(Tr("시작 · 끝   /   원본 초")),0,5));
            inside.Children.Add(Gap(Row(a,Gap(b,6),Gap(ActionButton(Tr("시간 변경"),()=>{
                try{EditCue(Current! with{From=Number(a),To=Number(b)},true);}catch(Exception ex){Note(ex.Message);}
            },77),7)),0,5));
            inside.Children.Add(Slide(Tr("줌 배율"),z.Level,1.2,5,.1,x=>EditCue(Current! with{Level=x})," ×"));
            inside.Children.Add(Switch(Tr("포인터 따라가기"),z.Follow,x=>{
                if(x&&points.Dots.Length==0){ShowPanel(5,true);Note(Tr("포인터 탭에서 클릭 지점을 추가하세요."));return;}
                EditCue(Current! with{Follow=x});
            }));
            inside.Children.Add(Gap(ActionButton(Tr("원본에서 줌 중심 지정"),()=>DrawMode(3),244),0,6));
            inside.Children.Add(Slide(Tr("줌인 시간"),z.Attack,.1,2.5,.05,x=>EditCue(Current! with{Attack=x}),Tr(" 초")));
            inside.Children.Add(Slide(Tr("줌아웃 시간"),z.Release,.1,2.5,.05,x=>EditCue(Current! with{Release=x}),Tr(" 초")));
            var card=Box(inside,12,"#FEFEFF",12);
            card.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=8,ShadowDepth=2,Direction=270,Opacity=.1};
            group.Children.Add(card);
        }
        if(plan.Region!=null)group.Children.Add(Gap(ActionButton(Tr("선택 구간에 줌 적용"),RangeZoom,268,true),0,9));
        group.Children.Add(Rule());group.Children.Add(Label(Tr("기본 동작")));
        group.Children.Add(Slide(Tr("기본 배율"),look.Level,1.2,5,.1,x=>SetLook(look with{Level=x})," ×"));
        group.Children.Add(Choices(Tr("전환"),[Tr("느긋하게"),Tr("부드럽게"),Tr("빠르게")],look.Transition,x=>{
            var (a,b)=ZoomCue.Ramps(x);
            moves=moves?.Select(m=>m with{Attack=a,Release=b}).ToArray();
            SetLook(look with{Transition=x},true);
        }));
        group.Children.Add(Switch(Tr("가까운 줌을 부드럽게 연결"),look.Connect,x=>SetLook(look with{Connect=x})));
        group.Children.Add(Slide(Tr("추적 민감도"),look.Tightness,0,100,1,x=>SetLook(look with{Tightness=(int)x})));
        group.Children.Add(Gap(ActionButton(Tr("이 클립의 모든 줌에 배율 적용"),()=>{moves=moves?.Select(z=>z with{Level=look.Level}).ToArray();Dirty(true);},260),0,7));
        group.Children.Add(Gap(ActionButton(Tr("자동 줌만 지우기"),()=>{moves=moves?.Where(z=>!z.Auto).ToArray();cueIndex=moves?.Length>0?0:-1;Dirty(true);},260),0,7));
        return group;
    }
}
