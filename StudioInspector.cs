namespace Winshot;

sealed partial class ClipStudio {
    readonly ScrollViewer body=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    readonly List<Button> panels=[];
    readonly StackPanel trimPanel,effectsPanel;
    readonly Dictionary<string,PointerTrack> tracks=new(StringComparer.OrdinalIgnoreCase);
    int tabIndex,cueIndex=-1;
    SceneLook look=SceneLook.Default;
    PointerTrack points=new([]);
    ZoomCue[]? moves;
    Shield[]? masks;
    PointerDot[]? dots;
    int maskMode,block=24;
    bool scanFaces;
    PrivateField scanFields=PrivateField.Numbers;
    int precision=1;
    CancellationTokenSource? scanning;
    CheckBox? frameEnabled;

    void LoadLook(EditClip c){
        look=plan.Scene;hiddenKeys=c.HiddenKeys;faceSource=c.CameraPath;lines=c.Lines;moves=c.Moves;masks=c.Masks;dots=c.Dots;maskMode=c.MaskMode;block=c.Block;
        cueIndex=-1;
        if(!tracks.TryGetValue(c.Source.Path,out var recorded))tracks[c.Source.Path]=recorded=new PointerTrack(PointerTrack.Read(c.Source.Path));
        points=recorded.With(dots);
        if(moves!=null)cueIndex=Array.FindIndex(moves,m=>m.To>c.Start&&m.From<c.End);
    }
    EditClip Draft()=>Active with{Caption=caption.Text.Trim(),CameraPath=faceSource,HiddenKeys=hiddenKeys,Lines=lines,Zoom=focus,Cover=cover,Moves=moves,Masks=masks,Dots=dots,Block=block,MaskMode=maskMode};
    bool NeedsScene=>look.Frame||look.Aspect!=0||moves?.Length>0||masks?.Length>0||look.Show&&points.Dots.Length>0||look.Keys&&points.Commands.Length>0||look.Camera&&faceSource!=null;
    void Dirty(bool renew=false){
        if(binding||!Has)return;
        if(playing){Pause();RequestFrame();}
        MarkDirty();
        if(renew)ShowPanel(tabIndex,true);
        Fit();Ruler();QueuePreview();
    }
    void ShowPanel(int which,bool keep=false){
        if(!Has)return;
        if(draw!=0)DrawMode(0);
        double top=keep?body.VerticalOffset:0;tabIndex=which;
        RailSelection(which);
        if(which==1){while(effectsPanel.Children.Count>6)effectsPanel.Children.RemoveAt(6);AttachCaptionPanel();}
        body.Content=which switch{1=>effectsPanel,2=>ShieldsPanel(),3=>FramesPanel(),4=>CursorPanel(),5=>ZoomPanel(),6=>KeyPanel(),7=>CameraPanel(),_=>trimPanel};
        body.ScrollToVerticalOffset(top);
    }
    void ResetPanel(){
        var d=SceneLook.Default;
        switch(tabIndex){
            case 1:caption.Text="";focus=cover=null;lines=null;look=look with{CaptionSize=100,CaptionLight=false,CaptionPlace=2};break;
            case 2:masks=null;cover=null;maskMode=0;block=24;break;
            case 3:look=look with{Frame=false,Back=0,Style=1,MediaPath=null,Padding=d.Padding,Radius=d.Radius,Shadow=d.Shadow,Edge=true,Blur=0,Aspect=0,Color=d.Color};break;
            case 4:look=look with{Show=true,Shape=0,Size=d.Size,Smooth=d.Smooth,Trail=0,Sway=d.Sway,Click=1,Accent=d.Accent,Bounce=true,Idle=false,Delay=2,Typing=false};dots=dots?.Where(d=>Shortcut.IsCommand(d.Event)).ToArray();points=tracks[Active.Source.Path].With(dots);break;
            case 5:moves=null;cueIndex=-1;look=look with{Level=2,Transition=1,Connect=true,BlurMotion=d.BlurMotion,MotionSpeed=1,Shutter=d.Shutter,Tightness=65};break;
            case 6:hiddenKeys=null;dots=dots?.Where(d=>!Shortcut.IsCommand(d.Event)).ToArray();points=tracks[Active.Source.Path].With(dots);look=look with{Keys=true,KeySize=1,KeyHold=1.4,KeyCorner=7,KeyLight=false};break;
            case 7:look=look with{Camera=true,CamCorner=8,CamSize=21,CamCircle=true,Mirror=false,Shrink=true};break;
            default:ResetClip();return;
        }
        Dirty(true);
    }
    static TextBlock Tip(string label,string color=PSub){var t=Txt(label,12,color==Aqua?PGood:color is "#FFC483" or "#FFCA93"?"#93520D":color==Gray?PSub:color);t.LineHeight=18;return Gap(t,0,7,0,4);}
    static StackPanel Group(params UIElement[] children){
        var col=Col(children);col.Width=268;col.HorizontalAlignment=HorizontalAlignment.Center;return col;
    }
    static FrameworkElement Switch(string name,bool value,Action<bool> set){
        var toggle=Tick(name);toggle.IsChecked=value;toggle.Click+=(_,_)=>set(toggle.IsChecked==true);
        return Gap(toggle,0,8,0,3);
    }
    static FrameworkElement Choices(string name,string[] entries,int selected,Action<int> set,int width=151){
        var pick=Pick(entries,selected,width);LightChoices(pick);
        pick.SelectionChanged+=(_,_)=>{if(pick.SelectedIndex>=0)set(pick.SelectedIndex);};
        return Gap(Sides(Label(name),pick),0,7);
    }
    static FrameworkElement Slide(string title,double val,double min,double max,double step,Action<double> set,string suffix="%"){
        var output=Txt(Media.Num(val)+suffix,11.5,PLink,true);
        var control=new Slider{Minimum=min,Maximum=max,Value=val,TickFrequency=step,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true};
        control.ValueChanged+=(_,_)=>{double value=Round(control.Value,3);output.Text=Media.Num(value)+suffix;set(value);};
        return Gap(Col(Sides(Txt(title,12.5,PInk),Box(output,3,"#E7F0FC",4)),Gap(control,0,1)),0,6);
    }
    void SetLook(SceneLook next,bool refresh=false){look=next;if(frameEnabled!=null)frameEnabled.IsChecked=look.Frame;Dirty(refresh);}
    void ColorChoice(bool pointer){
        using var dlg=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(pointer?look.Accent:look.Color)};
        if(dlg.ShowDialog()!=Forms.DialogResult.OK)return;
        var value=$"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
        SetLook(pointer?look with{Accent=value}:look with{Back=1,Frame=true,Color=value,MediaPath=null},true);
    }
    FrameworkElement ColorPick(bool pointer){
        string hex=pointer?look.Accent:look.Color;
        return Gap(Btn(Row(new Border{Background=B(hex),Width=24,Height=17,CornerRadius=new CornerRadius(4)},
            Gap(Txt((pointer?Tr("클릭 색  "):Tr("단색  "))+hex,12,PInk,true),9)),()=>ColorChoice(pointer),Tr("색 선택"),"#FFFFFF",PInk,260,31),0,7);
    }
    void ChooseBack(int type){
        if(type<=1){SetLook(look with{Frame=true,Back=type,MediaPath=null},true);return;}
        string wall=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Web","Wallpaper");
        var dialog=new Microsoft.Win32.OpenFileDialog{Title=type==4?Tr("반복 재생할 배경 동영상 선택"):Tr("배경 그림 선택"),
            Filter=type==4?VideoFilter:Tr("배경 이미지|*.jpg;*.jpeg;*.bmp;*.png;*.tiff;*.tif")};
        if(type==2&&Directory.Exists(wall))dialog.InitialDirectory=wall;
        if(dialog.ShowDialog(this)!=true){ShowPanel(3,true);return;}
        try{
            if(type<4){using var img=System.Drawing.Image.FromFile(dialog.FileName);if(img.Width<1||img.Height<1)throw new IOException();}
            SetLook(look with{Frame=true,Back=type,MediaPath=dialog.FileName},true);
        }catch{Msg(Tr("배경 파일을 열 수 없습니다."),this);ShowPanel(3,true);}
    }
    StackPanel FramesPanel(){
        frameEnabled=(CheckBox)Switch(Tr("배경과 프레임 사용"),look.Frame,x=>SetLook(look with{Frame=x}));
        var options=Group(frameEnabled,
            Choices(Tr("화면 비율"),[Tr("원본"),Tr("16 : 9   가로"),Tr("9 : 16   세로"),Tr("1 : 1   정사각형"),"4 : 3","4 : 5"],look.Aspect,x=>SetLook(look with{Aspect=x})),
            Choices(Tr("배경 종류"),[Tr("그라데이션"),Tr("단색"),Tr("Windows 배경"),Tr("이미지"),Tr("동영상 반복")],look.Back,ChooseBack));
        if(look.Back==0){
            var grid=new UniformGrid{Columns=6,Rows=5};
            for(int i=1;i<Pixels.Styles.Length;i++){
                int index=i;
                var tile=new Border{Background=Pixels.Background(i),CornerRadius=new CornerRadius(5),Height=21,Width=37,
                    BorderBrush=Brushes.White,BorderThickness=new Thickness(i==look.Style&&look.Frame?2:0)};
                var btn=Btn(tile,()=>SetLook(look with{Style=index,Frame=true},true),Tr(Pixels.Styles[i].name),Paper,PInk,42,26);
                btn.Padding=new Thickness(0);grid.Children.Add(btn);
            }
            options.Children.Add(Gap(grid,0,6));
        }else if(look.Back==1)options.Children.Add(ColorPick(false));
        else{
            var t=Label(Path.GetFileName(look.MediaPath)??Tr("배경 선택"));t.TextTrimming=TextTrimming.CharacterEllipsis;t.TextWrapping=TextWrapping.NoWrap;
            options.Children.Add(Gap(Sides(t,ActionButton(Tr("변경"),()=>ChooseBack(look.Back),58)),0,6));
            if(look.Back==4)options.Children.Add(Tip(Tr("화면을 채우고 배경 소리는 제외합니다.")));
        }
        options.Children.Add(Slide(Tr("여백"),look.Padding,0,35,1,x=>SetLook(look with{Padding=(int)x,Frame=true})));
        options.Children.Add(Slide(Tr("배경 흐림"),look.Blur,0,100,1,x=>SetLook(look with{Blur=(int)x,Frame=true})));
        options.Children.Add(Slide(Tr("모서리"),look.Radius,0,64,1,x=>SetLook(look with{Radius=(int)x,Frame=true})," pt"));
        options.Children.Add(Slide(Tr("그림자"),look.Shadow,0,100,1,x=>SetLook(look with{Shadow=(int)x,Frame=true})));
        options.Children.Add(Switch(Tr("테두리 강조"),look.Edge,x=>SetLook(look with{Edge=x,Frame=true})));
        return options;
    }
    StackPanel CursorPanel(){
        if(points.Baked)return Group(Tip(Trf("라이브 포인터   ·   클릭 {0}회",points.Clicks.Length),Aqua),
            Tip(points.Zoomed?Tr("실시간 줌과 포인터가 원본에 적용되어 있습니다. 자동 줌을 다시 누르면 추가로 확대됩니다."):Tr("포인터와 클릭 효과가 원본에 들어 있습니다. 파란 점을 두 번 누르면 그 클릭 앞뒤를 선택합니다. 확대 구간은 자유롭게 바꿀 수 있습니다.")),
            Gap(Row(ActionButton(Tr("‹  이전 클릭"),()=>SeekClick(-1),127),Gap(ActionButton(Tr("다음 클릭  ›"),()=>SeekClick(1),124),7)),0,10,0,7),
            ActionButton(Tr("클릭 지점 자동 줌"),Suggest,260,true));
        var p=Group(Switch(Tr("마우스 포인터 보기"),look.Show,x=>SetLook(look with{Show=x})),
            Tip(points.Dots.Length>0?Trf("포인터 경로 있음   ·   클릭 {0}회",points.Clicks.Length):Tr("경로 기록이 없습니다. 아래에서 클릭 위치를 직접 넣을 수 있습니다. 이미 찍힌 마우스는 숨길 수 없습니다."),points.Dots.Length>0?Aqua:"#FFC483"),
            Gap(Row(ActionButton(Tr("‹  이전 클릭"),()=>SeekClick(-1),127),Gap(ActionButton(Tr("다음 클릭  ›"),()=>SeekClick(1),124),7)),0,5,0,7),
            Row(ActionButton(Tr("클릭 위치 추가"),()=>DrawMode(5),127),Gap(ActionButton(Tr("직접 추가 취소"),()=>{
                if(dots?.Length>0&&Array.FindLastIndex(dots,p=>p.Event<5) is int i&&i>=0){dots=dots.Where((p,n)=>n!=i).ToArray();points=tracks[Active.Source.Path].With(dots);Dirty(true);}
            },124),7)),Choices(Tr("커서 모양"),[Tr("화살표"),Tr("점"),Tr("원")],look.Shape,x=>SetLook(look with{Shape=x})),
            Slide(Tr("크기"),look.Size,.5,4,.1,x=>SetLook(look with{Size=x})," ×"),
            Slide(Tr("움직임 부드럽게"),look.Smooth,0,100,1,x=>SetLook(look with{Smooth=(int)x})),
            Slide(Tr("움직임 잔상"),look.Trail,0,100,1,x=>SetLook(look with{Trail=(int)x})),
            Slide(Tr("좌우 기울기"),look.Sway,0,100,1,x=>SetLook(look with{Sway=(int)x})),
            Choices(Tr("클릭 효과"),[Tr("없음"),Tr("물결"),Tr("스포트라이트"),Tr("링")],look.Click,x=>SetLook(look with{Click=x})),ColorPick(true),
            Switch(Tr("클릭 시 눌림 효과"),look.Bounce,x=>SetLook(look with{Bounce=x})),
            Switch(Tr("멈추면 숨기기"),look.Idle,x=>SetLook(look with{Idle=x})),
            Slide(Tr("숨길 때까지"),look.Delay,.5,10,.5,x=>SetLook(look with{Delay=x}),Tr(" 초")),
            Switch(Tr("글자 커서가 움직일 때 숨기기"),look.Typing,x=>SetLook(look with{Typing=x})),
            Rule(),ActionButton(Tr("클릭 지점 자동 줌"),Suggest,260,true));
        return p;
    }
    StackPanel ShieldsPanel(){
        var panel=Group(Switch(Tr("얼굴 인식"),scanFaces,x=>scanFaces=x),
            Gap(Box(PrivateData.Choices(scanFields,v=>scanFields=v,248),9,"#FFFFFF",12),0,8,0,4),
            Tip(Tr("다시 검사하면 현재 클립의 자동 영역을 교체합니다. 직접 추가한 영역은 유지됩니다.")),
            Choices(Tr("검사 간격"),[Tr("초당 2장"),Tr("초당 5장"),Tr("초당 10장"),Tr("초당 30장")],precision,x=>precision=x),
            Gap(ActionButton(Tr("자동 모자이크 찾기"),FindShields,260,true),0,10),
            Tip(Trf("자동 영역 {0}개    직접 표시 {1}개",masks?.Count(x=>x.Kind!=0)??0,masks?.Count(x=>x.Kind==0)??0),Aqua),
            Choices(Tr("가림 방식"),[Tr("모자이크"),Tr("검은색 덮기")],maskMode,x=>{maskMode=x;Dirty();}),
            Slide(Tr("모자이크 크기"),block,6,80,2,x=>{block=(int)x;Dirty();}," px"),
            Gap(Row(ActionButton(Tr("영역 직접 추가"),()=>DrawMode(4),126),Gap(ActionButton(Tr("마지막 영역 취소"),()=>{
                var list=masks?.ToList()??[];int i=list.FindLastIndex(m=>m.Kind==0);if(i>=0){list.RemoveAt(i);masks=list.ToArray();Dirty(true);}
            },127),7)),0,9),
            Gap(Row(ActionButton(Tr("다음 감지 위치"),NextMask,126),Gap(ActionButton(Tr("자동 영역 지우기"),()=>{masks=masks?.Where(m=>m.Kind==0).ToArray();Dirty(true);},127),7)),0,7),
            Tip(Tr("구간을 선택한 뒤 직접 추가하면 현재 클립의 선택 시간만 가립니다. 선택이 없으면 클립 전체에 적용됩니다. 빠른 움직임, 작은 글자와 옆얼굴이 빠질 수 있습니다. 민감한 정보는 검은색 덮기로 보완하고 내보낸 영상을 확인하세요."),"#FFCA93"));
        return panel;
    }
    void NextMask(){
        var found=masks?.Where(m=>m.Kind>0&&m.To>Active.Start&&m.From<Active.End).OrderBy(m=>m.From).ToArray();
        if(found==null||found.Length==0){Note(Tr("감지된 자동 영역이 없습니다."));return;}
        var target=found.FirstOrDefault(m=>m.From>seek.Value+.12)??found[0];
        seek.Value=Clamp(target.From+.05,Active.Start,Active.End);
    }
    async void FindShields(){
        if(scanning!=null){scanning.Cancel();return;}
        if(!scanFaces&&scanFields==0){Note(Tr("얼굴이나 개인정보 중에서 가릴 항목을 고르세요."));return;}
        if(!Flush())return;
        Pause();var current=Active;int fps=new[]{2,5,10,30}[precision];bool faces=scanFaces;var fields=scanFields;
        scanning=new();var token=scanning.Token;
        var cancel=ActionButton(Tr("검사 중지"),()=>scanning?.Cancel(),106);
        var meter=new ProgressBar{Minimum=0,Maximum=1,Height=5,Width=240,Foreground=B(Aqua)};
        var label=Txt(Tr("자동 모자이크 분석 중"),14,PInk,true);
        var dialog=Box(Col(label,Gap(meter,0,15,0,12),cancel),20,Card,12);
        dialog.HorizontalAlignment=HorizontalAlignment.Center;dialog.VerticalAlignment=VerticalAlignment.Center;
        surface.Children[0].IsEnabled=false;surface.Children.Add(dialog);
        try{
            var result=await Task.Run(()=>Privacy.Inspect(current,faces,fields,fps,p=>Dispatcher.BeginInvoke(()=>{
                meter.Value=p;label.Text=Trf("자동 모자이크 찾는 중   {0:P0}",p);
            }),token));
            token.ThrowIfCancellationRequested();
            if(result.Length==0){Note(Tr("찾은 항목이 없어 기존 가림을 유지했습니다. 누락된 곳은 직접 가려 주세요."));return;}
            masks=[..(masks??[]).Where(m=>m.Kind==0||m.To<=current.Start||m.From>=current.End),..result];
            Dirty(true);Flush();
            seek.Value=Min(current.End,result[0].From+.1);
            Note(Trf("{0}개 자동 영역을 적용했습니다. 내보내기 전에 누락된 곳을 확인하세요.",result.Length));
        }catch(OperationCanceledException){Note(Tr("검사를 중지했습니다. 이전 영역을 유지합니다."));}
        catch(Exception ex){Msg(Tr("분석을 완료하지 못했습니다. ")+ex.Message,this);}
        finally{surface.Children.Remove(dialog);surface.Children[0].IsEnabled=true;scanning.Dispose();scanning=null;}
    }
}
