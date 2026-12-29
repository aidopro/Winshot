namespace Winshot;
internal sealed partial class Hub {
    internal bool OpenLiveSetup;
    internal LiveStyle Presentation=new();
    LivePointer? presenter;
    Button liveButton=null!,liveOptions=null!;
    Forms.ToolStripMenuItem? liveTray;
    bool liveHeld;
    internal bool Presenting=>presenter!=null;
    FrameworkElement LiveControls(){
        liveButton=Btn("",ToggleLive,Tr("녹화 없이도 방송과 발표 화면에 포인터 강조 표시"),"#253751","#FAFCFF",163,36);
        liveOptions=Btn("",LiveSettings,Tr("라이브 포인터 모양과 화면 갱신 속도"),"#24262F","#E1E5F7",230,36);
        RefreshLive();
        return Row(liveButton,Gap(liveOptions,7));
    }
    void RefreshLive(){
        var s=Presentation;
        if(liveTray!=null){liveTray.Checked=Presenting;liveTray.Text=Presenting?Tr("라이브 포인터 끄기"):Tr("라이브 포인터 켜기");}
        liveButton.Content=Row(Glyph("Select",Presenting?"#6EEDC5":"#89BCFF",16),
            Gap(Txt(Tr("라이브 포인터"),13,"#FAFCFF",true),6),Gap(Txt(Presenting?Tr("켬"):Tr("끔"),12,Presenting?"#6EEDC5":"#B7C4D8"),10));
        liveOptions.Content=Row(Txt("●",14,"#"+(s.Color.ToArgb()&0xffffff).ToString("X6")),Gap(Txt(LiveStyle.Styles[s.Mode],12,"#ECEEF8"),7),
            Gap(Txt($"{s.Rate} fps   ⌄",12,"#B9BED0"),19));
    }
    void LiveSettings(){
        if(liveHeld)return;
        void Update(LiveStyle s){
            bool was=Presenting;StopLive();Presentation=s;if(was)StartLive();RefreshLive();
        }
        var s=Presentation;var menu=new List<MenuItem>();
        for(int i=0;i<LiveStyle.Styles.Length;i++){int n=i;menu.Add(Menu(LiveStyle.Styles[i],()=>Update(s with{Mode=n}),n==s.Mode));}
        for(int i=0;i<LiveStyle.Colors.Length;i++){int n=i;menu.Add(Menu(Tr("색상   ·   ")+LiveStyle.Colors[i],()=>Update(s with{Hue=n}),n==s.Hue));}
        foreach(int hz in new[]{30,60})menu.Add(Menu(hz==30?Tr("30 fps   ·   기본"):Tr("60 fps   ·   부드럽게"),()=>Update(s with{Rate=hz}),s.Rate==hz));
        menu.Add(Menu(Tr("실시간 클릭 줌 · OBS 설정 열기"),()=>{if(CanDo()){OpenLiveSetup=true;Start(CaptureKind.Record);}}));
        Pop(liveOptions,menu.ToArray());
    }
    void ToggleLive(){
        if(liveHeld){tray.ShowBalloonTip(2000,"Winshot",Tr("현재 녹화의 포인터 설정은 녹화 준비 화면에서 변경할 수 있습니다."),Forms.ToolTipIcon.Info);return;}
        if(Presenting){StopLive();status.Text=Tr("라이브 포인터가 꺼졌습니다.");}
        else{StartLive();if(Presenting)status.Text=Tr("방송용 효과 켜짐  ·  트레이에서도 끌 수 있습니다.");}
    }
    void StartLive(){
        try{presenter=new LivePointer(Presentation,Desktop.Screens,onError:err=>Dispatcher.BeginInvoke(()=>{StopLive();status.Text=err;}));}
        catch(Exception e){status.Text=Tr("효과를 시작하지 못했습니다. ")+e.Message;}
        RefreshLive();
    }
    void StopLive(){presenter?.Dispose();presenter=null;RefreshLive();}
    internal bool SuspendLive(){
        bool restore=Presenting;liveHeld=true;StopLive();return restore;
    }
    internal void ResumeLive(bool restore){
        liveHeld=false;if(restore&&!quitting)StartLive();
    }
}
