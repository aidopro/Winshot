namespace Winshot;

sealed partial class Recorder {
    readonly CheckBox liveZoom=Option(Tr("클릭 자동 줌"));
    readonly ComboBox magnify=Choice(["1.5×","1.8×","2×","2.5×","3×"],2,84),
        pauseAt=Choice([Tr("0.7초"),Tr("1.3초"),Tr("2초"),Tr("3초")],1,84),
        easing=Choice([Tr("빠르게"),Tr("보통"),Tr("부드럽게")],1,103),
        outputMode=Choice([Tr("녹화만"),Tr("녹화 + OBS"),Tr("OBS만  ·  파일 없음")],0,179);
    readonly TextBlock fixedStatus=Txt(Tr("고정 없음"),12,"#A8B9D0");
    readonly TextBlock obsTip=Txt("",12,"#C3D9FA");
    readonly Image monitor=new(){Stretch=Stretch.Uniform,Width=312,MaxHeight=162};
    readonly TextBlock outBadge=Txt("",11,"#A5D5FF",true);
    readonly TextBox portBox=new(){Text=LiveRelay.Port.ToString(),Width=68,MaxLength=5,FontSize=13,Background=B("#1B2130"),Foreground=Brushes.White,BorderBrush=B("#495974"),Padding=new Thickness(6,3,6,3),VerticalContentAlignment=VerticalAlignment.Center};
    FrameworkElement zoomOptions=null!,relayOptions=null!,broadcastPreview=null!;
    Button blank=null!;
    bool allowPreview;
    volatile bool obscured;
    int pendingPreview,generation;
    FrameBox[] fixedMasks=[];
    PrivateField preFields=PrivateField.Numbers;
    bool preFaces;
    bool OnlyLive=>outputMode.SelectedIndex==2;
    int Port=>int.TryParse(portBox.Text,NumberStyles.None,CultureInfo.InvariantCulture,out int p)&&p is >=1024 and <=65535?p:0;
    void RefreshMasks(){
        fixedStatus.Text=fixedMasks.Length>0?Trf("고정 {0}곳",fixedMasks.Length):Tr("고정 없음");
        fixedStatus.Foreground=B(fixedMasks.Length>0?"#7AE5CE":"#A8B9D0");
    }
    void CopyAddress(){
        if(Port==0){obsTip.Text=Tr("1024에서 65535 사이의 포트를 입력하세요.");return;}
        try{
            Clipboard.SetText(LiveRelay.Input(Port));
            obsTip.Text=Tr("입력 주소를 복사했습니다. OBS 미디어 소스에서 ‘로컬 파일’을 끄고 붙여 넣으세요. 소리는 OBS에서 설정하세요.");
        }catch(Exception){obsTip.Text=Tr("주소를 복사하지 못했습니다.  ")+LiveRelay.Input(Port);}
    }
    FrameworkElement LiveSettings(Action refresh){
        DarkChoices(magnify,pauseAt,easing,outputMode);
        var fold=Txt(Tr("확대 후 자동으로 원래 크기로 돌아옵니다."),11,"#BBD4F9");
        var head=new DockPanel();head.Children.Add(liveZoom);head.Children.Add(Gap(fold,13));
        zoomOptions=Gap(Row(Col(Txt(Tr("배율"),11,"#C3CDE0"),Gap(magnify,0,4)),
            Gap(Col(Txt(Tr("유지 시간"),11,"#C3CDE0"),Gap(pauseAt,0,4)),13),Gap(Col(Txt(Tr("전환"),11,"#C3CDE0"),Gap(easing,0,4)),13)),0,11);
        liveZoom.Click+=(_,_)=>{
            if(liveZoom.IsChecked==true){cursor.IsChecked=true;live.IsChecked=true;}
            refresh();
        };
        var top=Box(Col(head,zoomOptions),11,"#242D3E",9);top.Width=358;
        var copy=Btn(Tr("OBS 입력 주소 복사"),CopyAddress,Tr("이 PC의 미디어 소스 주소를 클립보드로 복사"),"#2566CF","#FFFFFF",174,31);
        obsTip.Width=326;obsTip.LineHeight=18;
        void Explain()=>obsTip.Text=Tr("OBS 미디어 소스 → 로컬 파일 끄기 → 입력에 붙여넣기. 이 PC에 영상만 보냅니다. 원본 화면 소스는 꺼 주세요.");
        Explain();portBox.TextChanged+=(_,_)=>Explain();
        relayOptions=Gap(Box(Col(Row(Txt(Tr("포트"),12,"#B6C9E8"),Gap(portBox,8),Gap(copy,21)),Gap(obsTip,0,7)),11,"#222D40",9),0,8);
        outputMode.SelectionChanged+=(_,_)=>{
            if(outputMode.SelectedIndex>0){
                codec.SelectedIndex=0;cursor.IsChecked=true;live.IsChecked=true;liveZoom.IsChecked=true;
                separate.IsChecked=false;
            }
            refresh();
        };
        var prepare=Btn(Row(Glyph("Mosaic","#89DED4",16),Gap(Txt(Tr("고정 모자이크"),12,"#ECF4FC",true),7)),SetShields,Tr("정해 둔 위치에 모자이크를 적용합니다. 스크롤을 따라가지 않습니다."),"#29354A","#FFFFFF",158,33);
        var clear=Btn(Tr("해제"),()=>{fixedMasks=[];RefreshMasks();},Tr("고정 가림 전체 해제"),Slate,"#D9E6F6",52,32);
        var privacy=new DockPanel{Width=358};
        DockPanel.SetDock(clear,Dock.Right);privacy.Children.Add(clear);privacy.Children.Add(prepare);privacy.Children.Add(Gap(fixedStatus,13));
        return Col(Gap(top,0,11),Gap(Row(Txt(Tr("영상 출력"),13,"#DBE7F9",true),Gap(outputMode,24)),0,12),
            relayOptions,Gap(TrackingPanel(),0,11),Gap(privacy,0,9));
    }
    void UpdateLiveSettings(){
        bool gif=codec.SelectedIndex==1,only=OnlyLive,broadcast=outputMode.SelectedIndex>0;
        UpdateTracking();outputMode.IsEnabled=!gif;codec.IsEnabled=!broadcast;
        bool pointer=cursor.IsChecked==true;
        if(!pointer)live.IsChecked=false;
        if(!pointer||live.IsChecked!=true)liveZoom.IsChecked=false;
        zoomOptions.Visibility=liveZoom.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        relayOptions.Visibility=broadcast?Visibility.Visible:Visibility.Collapsed;
        mic.IsEnabled=system.IsEnabled=!gif&&!only;
        if(only){mic.IsChecked=system.IsChecked=false;separate.IsChecked=false;}
        separate.IsEnabled=!gif&&!broadcast;
        editable.IsEnabled=pointer&&!gif&&!only&&(!broadcast||live.IsChecked==true);
        primary.Content=only?Tr("OBS 시작"):broadcast?Tr("녹화 + OBS"):Tr("녹화 시작");
        primary.Background=B(only?"#156BDD":"#DE4051");
    }
    LiveStyle? SelectedLive()=>live.IsChecked!=true?null:hub.Presentation with{
        Mode=motion.SelectedIndex,Hue=tone.SelectedIndex,
        Zoom=liveZoom.IsChecked==true?new[]{1.5,1.8,2,2.5,3}[magnify.SelectedIndex]:1,
        Hold=new[]{.7,1.3,2,3}[pauseAt.SelectedIndex],Ramp=new[]{.17,.30,.53}[easing.SelectedIndex]};
    FrameworkElement LiveMonitor(){
        blank=Btn(Tr("화면 가림"),()=>{
            obscured=!obscured;blank.Content=obscured?Tr("가림 해제"):Tr("화면 가림");blank.Background=B(obscured?"#B73750":"#313E55");
            if(obscured)monitor.Source=null;
        },Tr("녹화·OBS 영상 전체를 검게 전환합니다. 소리와 별도 카메라는 계속됩니다."),"#313E55","#FAFCFF",85,27);
        var label=new DockPanel();DockPanel.SetDock(blank,Dock.Right);label.Children.Add(blank);label.Children.Add(outBadge);
        var box=Box(Col(label,Gap(privacyLabel,0,4),Gap(monitor,0,8)),10,"#111827",9);
        box.Visibility=Visibility.Collapsed;return broadcastPreview=box;
    }
    RecordPlan BeginMonitor(RecordPlan plan){
        int take=++generation;obscured=false;
        privacyLabel.Visibility=plan.AutoMasks==null?Visibility.Collapsed:Visibility.Visible;
        if(plan.Obs==0&&plan.Live?.Zoom is not >1&&!(plan.FixedMasks?.Length>0)&&plan.AutoMasks==null)return plan;
        if(plan.AutoMasks is {} tracking){
            privacyLabel.Text=Tr("모자이크 준비 중…");
            plan=plan with{AutoMasks=tracking with{Report=n=>Dispatcher.BeginInvoke(new Action(()=>{
                if(take!=generation||stop==null)return;
                privacyLabel.Foreground=B(n==-2?"#FFBC85":"#97E3D8");
                privacyLabel.Text=n switch{
                    -2=>Tr("문자 인식 오류 · 화면 보호 중 · 다시 시도합니다."),
                    -1=>Tr("모자이크 준비 중…"),
                    _=>Trf("스크롤 추적 · 모자이크 {0}곳",n)};
            }))}};
        }
        blank.Content=Tr("화면 가림");blank.Background=B("#313E55");
        outBadge.Text=(plan.Obs>0?"OBS   ·   ":Tr("녹화   ·   "))+(plan.Live?.Zoom>1?Trf("클릭 줌 {0:0.#}×",plan.Live.Zoom):Tr("원본 배율"))+
            (plan.FixedMasks?.Length>0?Trf("   ·   고정 {0}곳",plan.FixedMasks.Length):"");
        monitor.Visibility=allowPreview?Visibility.Visible:Visibility.Collapsed;
        broadcastPreview.Visibility=Visibility.Visible;
        void Display(BitmapSource frame){
            if(Interlocked.Exchange(ref pendingPreview,1)!=0)return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                Interlocked.Exchange(ref pendingPreview,0);
                if(take==generation&&stop!=null&&!obscured)monitor.Source=frame;
            }));
        }
        return plan with{Monitor=allowPreview?Display:null,Blank=()=>obscured};
    }
    void EndMonitor(){
        generation++;obscured=false;monitor.Source=null;broadcastPreview.Visibility=Visibility.Collapsed;
    }
    internal void TestBroadcast(string folder){
        outputMode.SelectedIndex=1;
        var panel=(FrameworkElement)Content;
        panel.UpdateLayout();panel.InvalidateMeasure();
        Check.RenderView(panel,Path.Combine(folder,"broadcast.png"));
        if(primary.TranslatePoint(new Point(0,0),panel).Y+primary.ActualHeight>panel.ActualHeight)
            throw new Exception("Broadcast setup clips its start button");
        if(SelectedMasks()?.Fields!=PrivateField.Numbers||SelectedMasks()?.Faces!=false)throw new Exception("Default live mask settings");
        var dialog=new Window();RenderSettings(dialog);dialog.Close();
        void RenderSettings(Window win)=>Check.RenderView(TrackingEditor(win),Path.Combine(folder,"mosaic-settings.png"),390);
        if(SelectedLive()?.Zoom!=2||!editable.IsEnabled||Port!=LiveRelay.Port)throw new Exception("Zoom not enabled");
        outputMode.SelectedIndex=2;
        if(editable.IsEnabled||mic.IsEnabled||separate.IsEnabled)throw new Exception("Live-only mode controls");
        outputMode.SelectedIndex=0;
    }
}
