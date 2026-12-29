namespace Winshot;

// Clip properties are expressed in seconds on each source, while the sequence uses
// the duration after retiming and holds. The final preview uses the same export graph.
sealed partial class ClipStudio : Window {
    const string Bg="#303032",Card="#262629",Inner="#39393D",Line="#DCDDE0",Light="#F5F5F7",Gray="#C3C4C9",Aqua="#85CBF5",Blue="#0A6BD8";
    const string Paper="#EEEEF0",PInk="#1F2024",PSub="#5C6068",PLink="#075EB9",PGood="#116D55";
    static string VideoFilter=>Tr("영상|*.mp4;*.mov;*.mkv;*.webm;*.avi;*.m4v;*.gif");
    static readonly double[] Rates=[.5,.75,1,1.25,1.5,2];
    static readonly int[] Qualities=[16,20,25],Scales=[100,75,50];
    static string Clock(double sec)=>TimeSpan.FromSeconds(Max(0,sec)).ToString(sec>=3600?@"hh\:mm\:ss\.f":@"mm\:ss\.f");
    static TextBox Field(int width=84)=>new(){Width=width,Height=31,Padding=new Thickness(7,4,5,4),VerticalContentAlignment=VerticalAlignment.Center,
        FontFamily=Korean,FontSize=13,Foreground=B(PInk),CaretBrush=B(PInk),Background=B("#E9E9EE"),BorderBrush=B(Line)};
    static ComboBox Pick(string[] options,int i,int w)=>new(){ItemsSource=options,SelectedIndex=i,Width=w,Height=29,VerticalContentAlignment=VerticalAlignment.Center,FontFamily=Korean,FontSize=12};
    static CheckBox Tick(string name)=>new(){Content=name,FontFamily=Korean,FontSize=12.5,Foreground=B(PInk),VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};
    static Border Rule()=>Gap(new Border{Background=B(Line),Height=1},0,12,0,12);
    static TextBlock Label(string name)=>Txt(name,12,PSub,true);
    static Button ActionButton(string name,Action run,int width=0,bool main=false,string tip="")=>SurfaceButton(name,run,tip,width,main);
    static DockPanel Sides(UIElement left,UIElement right){
        var g=new DockPanel();DockPanel.SetDock(right,Dock.Right);g.Children.Add(right);g.Children.Add(left);return g;
    }
    readonly TextBlock time=Txt("00:00.0",12,Light,true),total=Txt("",12,Aqua,true),summary=Txt("",12,Gray),status=Txt(Tr("원본"),12,PSub);
    readonly TextBlock title=Txt(Tr("영상 불러오는 중"),14,Light,true),inspector=Txt(Tr("클립 01"),16,PInk,true),sound=Txt(Tr("추가한 오디오 없음"),12,Gray);
    readonly TextBlock labelCaption=Txt("",15,"#FFFFFF",true),volValue=Txt("100%",12,PLink,true);
    readonly TextBox start=Field(),end=Field(),hold=Field(64),caption=Field(238);
    readonly Slider volume=new(){Minimum=0,Maximum=200,TickFrequency=5,IsSnapToTickEnabled=true,Width=149};
    readonly Slider seek=new(){Minimum=0,Maximum=1,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center};
    readonly ComboBox speed=Pick(["0.5 ×","0.75 ×","1 ×","1.25 ×","1.5 ×","2 ×"],2,84);
    readonly ComboBox size=Pick([Tr("원본 크기"),"75%","50%"],0,91),quality=Pick([Tr("고화질"),Tr("표준"),Tr("작은 용량")],1,92),codec=Pick(["MP4","GIF"],0,68);
    readonly ComboBox mix=Pick(["10%","25%","50%","75%","100%"],1,75);
    static readonly double[] Gains=[.1,.25,.5,.75,1];
    readonly CheckBox fade=Tick(Tr("시작과 끝 페이드")),mute=Tick(Tr("전체 음소거"));
    readonly Canvas marks=new(){Background=Brushes.Transparent,ClipToBounds=true};
    readonly Grid viewport=new(){ClipToBounds=true,Background=B("#080B11")},imageArea=new(){ClipToBounds=true};
    readonly Image poster=new(){Stretch=Stretch.Fill};
    readonly DispatcherTimer tick=new(){Interval=TimeSpan.FromMilliseconds(32)},waiting=new(){Interval=TimeSpan.FromMilliseconds(145)};
    readonly DockPanel workspace=new();
    readonly StackPanel commands=Row();
    readonly Button play,save,export,peek,undo,redo,zoom,hide,apply;
    readonly Border captionBox;
    readonly Grid surface=new(){Background=B(Bg)};
    readonly Stack<(MoviePlan plan,int index)> past=new(),future=new();
    readonly Dictionary<string,BitmapSource> thumbs=new();
    readonly CancellationTokenSource lifetime=new();
    CancellationTokenSource? fetching,render;
    MoviePlan plan=new([]);
    MoviePlan? clean;
    int selected,draw;
    bool playing,loading,changed,binding,closed;
    FrameBox? focus,cover;
    Point? mouse;
    EditClip Active=>plan.Clips[selected];
    bool Has=>plan.Clips.Length>0;
    string? projectPath;
    internal static string DemoPath=>Path.Combine(AppContext.BaseDirectory,"Examples","Yeosu.mp4");
    internal static void Open(Hub hub,string? path=null,bool demo=false){
        if(!Media.Available){Msg(Media.Missing,hub.IsVisible?hub:null);return;}
        if(path==null){
            var open=new Microsoft.Win32.OpenFileDialog{Title=Tr("영상 또는 편집 프로젝트 열기"),Filter=Tr("영상 및 프로젝트|*.mp4;*.mov;*.mkv;*.webm;*.avi;*.m4v;*.gif;*.winshot|")+VideoFilter+Tr("|편집 프로젝트|*.winshot")};
            if((hub.IsVisible?open.ShowDialog(hub):open.ShowDialog())!=true)return;
            path=open.FileName;
        }
        var win=new ClipStudio(path,demo);
        if(hub.IsVisible)win.Owner=hub;
        win.ShowDialog();
    }
    internal ClipStudio(string? input,bool demo=false){
        FontFamily=Korean;Background=B(Bg);Title=Tr("Winshot Studio  ·  영상 편집");
        LightChoices(speed,size,quality,codec);DarkChoices(mix);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var area=SystemParameters.WorkArea;
        MinWidth=Min(742,area.Width);MinHeight=Min(587,area.Height);
        Width=Min(1580,area.Width*.965);Height=Min(1030,area.Height*.95);
        NativeStyle(this);Theme(surface,true);
        undo=HeaderIcon("Undo",Tr("실행 취소   Ctrl + Z"),()=>Undo(false));
        redo=HeaderIcon("Redo",Tr("다시 실행   Ctrl + Y"),()=>Undo(true));
        save=HeaderIcon("Save",Tr("프로젝트 저장   Ctrl + S"),()=>SaveProject(true));
        peek=HeaderIcon("Preview",Tr("전체 결과 미리보기"),()=>Export(true));
        export=CommandButton("Export",Tr("내보내기"),()=>Export(false),true);
        caption.Height=59;caption.TextWrapping=TextWrapping.Wrap;caption.AcceptsReturn=true;caption.VerticalContentAlignment=VerticalAlignment.Top;
        caption.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;caption.MaxLength=500;
        play=Btn(TransportIcon(false),Toggle,Tr("재생 또는 일시 정지   Space"),"#00000000",Light,42,42);play.Padding=new Thickness(0);
        zoom=ActionButton(Tr("부분 확대"),()=>DrawMode(1),102);
        hide=ActionButton(Tr("가림 영역"),()=>DrawMode(2),102);
        apply=ActionButton(Tr("변경 사항 적용"),()=>Flush(),0,true);
        var trimBody=Col(
            Gap(Row(Label(Tr("시작  /  초")),Gap(Label(Tr("끝  /  초")),80)),0,9,0,6),
            Row(start,Gap(end,43)),Gap(Row(ActionButton(Tr("현재부터"),()=>SetTime(true),112),Gap(ActionButton(Tr("현재까지"),()=>SetTime(false),112),12)),0,7),
            Gap(Sides(Label(Tr("재생 속도")),speed),0,15),Gap(Sides(Label(Tr("마지막 화면 정지  /  초")),hold),0,10),
            Gap(Sides(Label(Tr("원본 음량")),volValue),0,13),Gap(volume,0,5),Gap(fade,0,11));
        volume.Width=238;
        var screenBody=Col(
            Gap(Row(zoom,Gap(ActionButton(Tr("해제"),()=>ClearBox(1),62),7)),0,9),
            Gap(Row(hide,Gap(ActionButton(Tr("해제"),()=>ClearBox(2),62),7)),0,7),
            Gap(Txt(Tr("도구를 고르고 원본 위에 드래그하세요."),12,PSub),0,9),Rule(),
            Label(Tr("클립 자막")),Gap(caption,0,6));
        trimBody.Width=screenBody.Width=238;
        trimPanel=trimBody;effectsPanel=screenBody;
        body.Content=trimPanel;
        BuildWorkspace();
        imageArea.Children.Add(poster);imageArea.Children.Add(styled);imageArea.Children.Add(marks);
        captionBox=Box(labelCaption,6,"#DA0E121B",4);captionBox.VerticalAlignment=VerticalAlignment.Bottom;captionBox.HorizontalAlignment=HorizontalAlignment.Center;captionBox.IsHitTestVisible=false;
        imageArea.Children.Add(captionBox);viewport.Children.Add(imageArea);WireScene();
        surface.Children.Add(workspace);Content=surface;
        Wire();
        if(input!=null)Loaded+=async(_,_)=>await OpenFile(input,demo);
    }

    internal static List<string> Args(string src,string target,double a,double b,bool gif,bool muted,double rate=1){
        if(!Rates.Contains(rate))throw new ArgumentOutOfRangeException(nameof(rate));
        var args=new List<string>{"-ss",Media.Num(a),"-t",Media.Num(b-a),"-i",src,"-map","0:v:0"};
        if(!gif&&!muted){
            args.AddRange(["-map","0:a?","-c:a","aac"]);
            if(rate!=1)args.AddRange(["-af","atempo="+Media.Num(rate)]);
        }else if(!gif)args.Add("-an");
        var options=Media.VideoOptions(gif,12);
        if(rate!=1){int i=options.IndexOf("-vf")+1;options[i]="setpts=(PTS-STARTPTS)/"+Media.Num(rate)+","+options[i];}
        args.AddRange(options);args.AddRange(["-t",Media.Num((b-a)/rate)]);args.Add(target);return args;
    }
}
