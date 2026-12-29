namespace Winshot;

sealed partial class Recorder {
    readonly CheckBox trackPrivate=Option(Tr("실시간 자동 모자이크"));
    readonly TextBlock privacyLabel=Txt("",12,"#97E3D8"),privacyNote=Txt("",11,"#C0CFDE");
    bool? trackingChoice;
    bool trackFaces;
    PrivateField trackFields=PrivateField.Numbers;
    int trackBlock=14;
    LiveMaskOptions? SelectedMasks()=>trackPrivate.IsChecked==true?new(trackFields,hub.Lang,trackBlock,trackFaces):null;
    void UpdateTracking(){
        trackPrivate.IsChecked=trackingChoice??outputMode.SelectedIndex>0;
        privacyNote.Text=trackPrivate.IsChecked!=true?Tr("켜면 화면을 스크롤할 때 개인정보를 따라갑니다."):
            (trackFields==PrivateField.Numbers&&!trackFaces?Tr("번호 5종"):Tr("선택 항목"))+
            "   ·   "+trackBlock+" px   ·   "+Tr("스크롤 추적");
    }
    FrameworkElement TrackingPanel(){
        trackPrivate.Click+=(_,_)=>{trackingChoice=trackPrivate.IsChecked==true;UpdateTracking();};
        var choose=Btn(Tr("항목 설정"),ConfigureTracking,Tr("실시간 자동 모자이크"),"#314B61","#EDFAFF",103,29);
        var row=new DockPanel();choose.Margin=new Thickness(12,0,0,0);DockPanel.SetDock(choose,Dock.Right);row.Children.Add(choose);row.Children.Add(trackPrivate);
        var note=Txt(Tr("새 화면을 검사할 때 영상이 잠시 늦어지거나 작은 글자가 누락될 수 있습니다."),11,"#A4BED3");
        var card=Box(Col(row,Gap(privacyNote,0,4),Gap(note,0,5)),11,"#1D3440",10);
        card.Width=358;UpdateTracking();return card;
    }
    internal FrameworkElement TrackingEditor(Window window){
        var local=trackFields;
        var face=new CheckBox{Content=Tr("얼굴도 찾기"),IsChecked=trackFaces,VerticalContentAlignment=VerticalAlignment.Center,FontSize=13};
        var strength=new Slider{Minimum=8,Maximum=32,Value=trackBlock,TickFrequency=2,IsSnapToTickEnabled=true,Width=196};
        var number=Txt(trackBlock+" px",13,"#075CB1",true);
        strength.ValueChanged+=(_,_)=>number.Text=(int)strength.Value+" px";
        var apply=Btn(Tr("적용"),()=>{
            trackFields=local;trackFaces=face.IsChecked==true;trackBlock=(int)strength.Value;
            trackingChoice=true;UpdateTracking();window.DialogResult=true;
        },"",Accent,"#FFFFFF",139);
        void Enable()=>apply.IsEnabled=face.IsChecked==true||local!=0;
        face.Click+=(_,_)=>Enable();Enable();
        var list=PrivateData.Choices(local,v=>{local=v;Enable();},344);
        var title=Row(Glyph("Mosaic","#1265CC",19),Gap(Txt(Tr("실시간 자동 모자이크"),18,Ink,true),9));
        return Box(Col(title,Gap(Txt(Tr("번호만 선택하면 이름과 항목명은 유지하고 인식한 번호에 모자이크를 적용합니다."),12,Muted),0,9),
            Gap(list,0,16),Gap(face,4,13),
            Gap(Row(Txt(Tr("모자이크 크기"),12,Ink,true),Gap(strength,14),Gap(number,10)),0,18),
            Gap(Box(Txt(Tr("이 PC에서 화면을 검사합니다. 새 화면이 준비될 때까지 직전 화면이 잠시 유지됩니다. 작은 글자와 화면 가장자리는 놓칠 수 있습니다. 웹캠과 소리는 별도입니다."),12,"#83451D"),11,"#FFF3E1",8),0,17),
            Gap(Row(Btn(Tr("취소"),window.Close,"",Lt,Ink,114),Gap(apply,10)),0,17)),19,"#FFFFFF");
    }
    void ConfigureTracking(){
        if(stop!=null)return;
        var win=new Window{Owner=this,Title="Winshot  ·  "+Tr("실시간 자동 모자이크"),FontFamily=Korean,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Brushes.White,ShowInTaskbar=false,Topmost=true,
            Width=416,MaxHeight=SystemParameters.WorkArea.Height*.94,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize};
        win.Content=new ScrollViewer{Content=TrackingEditor(win),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        win.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)win.Close();};win.ShowDialog();
    }
}
