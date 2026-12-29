namespace Winshot;

enum CaptureKind { Area, Full, Snap, Quick, OCR, Scroll, Record, Add }
internal static class Program {
    [STAThread] public static int Main(string[] args){
        Desktop.SetProcessDpiAwarenessContext(-4);
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        if(args.FirstOrDefault()=="--self-test")return Check.Run(args.Skip(1).ToArray());
        using var single=new Mutex(true,@"Local\Winshot_Desktop_1_8",out bool first);
        if(!first){try{using var ev=EventWaitHandle.OpenExisting(@"Local\Winshot_Show_1_8");ev.Set();}catch(WaitHandleCannotBeOpenedException){}return 0;}
        using var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Winshot_Show_1_8");
        var hub=new Hub();app.MainWindow=hub;
        var wait=ThreadPool.RegisterWaitForSingleObject(show,(_,_)=>app.Dispatcher.BeginInvoke(hub.Bring),null,-1,false);
        app.DispatcherUnhandledException+=(_,e)=>{e.Handled=true;Msg(Tr("작업을 완료하지 못했습니다.\n")+e.Exception.Message,app.Windows.OfType<Window>().LastOrDefault(w=>w.IsActive));};
        hub.Show();
        if(args.Length>0&&File.Exists(args[0]))hub.Open(args[0]);
        var code=app.Run();wait.Unregister(null!);return code;
    }
}
internal sealed partial class Hub : Window {
    readonly Forms.NotifyIcon tray=new();
    readonly List<(DateTime date,Snapshot state)> history=[];
    TextBlock status=null!,hotLabel=null!;
    readonly List<(int id,Action act)> hotkeys=[];
    readonly Dictionary<(ModifierKeys mods, Key key),Action> local=new();
    Preferences prefs;
    readonly string? settingsFile;
    ResultPopup? popup;
    internal string Lang {get=>prefs.Language;set=>SavePrefs(prefs with{Language=value});}
    internal Rect Last=Rect.Empty;
    internal int Delay {get=>prefs.Delay;set=>SavePrefs(prefs with{Delay=value});}
    internal bool Keep {get=>prefs.History;set=>SavePrefs(prefs with{History=value});}
    void SavePrefs(Preferences next){
        prefs=next;
        try{prefs.Save(settingsFile);}catch(IOException){status.Text=Tr("설정을 저장할 수 없어 이번 실행에만 적용합니다.");}
        catch(UnauthorizedAccessException){status.Text=Tr("설정을 저장할 권한이 없어 이번 실행에만 적용합니다.");}
    }
    bool quitting,busy,initiated;
    internal Editor? Active;
    internal Recorder? Recorder;
    internal ScrollWindow? Joining;
    nint handle;
    void BuildHome(){
        status=Txt("",12,Muted);hotLabel=Txt("",12,"#FFFFFF",true);
        const string Plate="#17181E",Tile="#24262F",Bright="#F6F7FF",Hint="#B3B7C8";
        FontFamily=Korean;
        var heading=new Grid{Height=64,Background=Brushes.Transparent};
        var brand=Row(Logo(44),Gap(Txt("Winshot",21,Bright,true),8),Gap(Txt("1.8",11,"#B19CFF"),7,4));
        brand.VerticalAlignment=VerticalAlignment.Center;brand.HorizontalAlignment=HorizontalAlignment.Left;Drag(this,heading);
        heading.Children.Add(brand);
        var options=Btn(Glyph("Options",Hint,18),Settings,Tr("캡처 설정"),Plate,Hint,34,34);
        var close=Btn(Glyph("Close",Hint,18),Hide,Tr("트레이로 숨기기  Esc"),Plate,Hint,34,34);
        var top=Row(LanguageControl(),Gap(options,7),Gap(close,3));top.HorizontalAlignment=HorizontalAlignment.Right;heading.Children.Add(top);
        var pane=new DockPanel{LastChildFill=true};
        hotLabel.Text="Ctrl + Shift + "+prefs.AreaKey;
        var kbd=Box(hotLabel,7,"#30FFFFFF",6);kbd.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(kbd,Dock.Right);pane.Children.Add(kbd);
        pane.Children.Add(Row(Glyph("Capture","#FFFFFF",23),Gap(Txt(Tr("영역 캡처"),17,"#FFFFFF",true),11)));
        var start=Btn(pane,()=>Start(CaptureKind.Area),Tr("화면을 정지하고 영역 선택"),"#7356EE","#FFFFFF",0,60);
        start.HorizontalContentAlignment=HorizontalAlignment.Stretch;start.Padding=new Thickness(17,0,13,0);
        var grid=new UniformGrid{Columns=3,Rows=2,Margin=new Thickness(-3,8,-3,0)};
        void Quick(string icon,string text,string info,Action act) {
            var g=Glyph(icon,icon=="Video"?"#FF8E96":"#B9ACFF",22);var tt=Txt(text,13,Bright,true);tt.HorizontalAlignment=HorizontalAlignment.Center;
            grid.Children.Add(Gap(Btn(Col(g,Gap(tt,0,7)),act,info,Tile,Bright,0,70),3,3,3,3));
        }
        Quick("Full",Tr("전체 화면"),"Ctrl + Alt + F",()=>Start(CaptureKind.Full));
        Quick("Window",Tr("창 선택"),Tr("창 위에 마우스를 올리고 클릭"),()=>Start(CaptureKind.Snap));
        Quick("Scroll",Tr("스크롤 캡처"),Tr("영역을 선택하고 화면을 아래로 스크롤"),()=>Start(CaptureKind.Scroll));
        Quick("OCR",Tr("글자 추출"),"Ctrl + Alt + T",()=>Start(CaptureKind.OCR));
        Quick("Video",Tr("화면 녹화"),"Ctrl + Alt + R",()=>Start(CaptureKind.Record));
        Quick("History",Tr("최근 기록"),"Ctrl + Alt + H",History);
        var extras=new UniformGrid{Columns=3,Rows=1,Margin=new Thickness(-3,1,-3,0)};
        void Feature(string icon,string label,Action run){
            var button=Btn(Row(Glyph(icon,"#78DED2",18),Gap(Txt(label,12,Bright,true),5)),run,label,Tile,Bright,0,43);
            button.Padding=new Thickness(3);extras.Children.Add(Gap(button,3,3,3,3));
        }
        Feature("Cutout",Tr("AI 배경 제거"),()=>{
            if(!CanDo())return;
            var dlg=new Microsoft.Win32.OpenFileDialog{Filter=Tr("그림 파일|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.webp")};
            if(dlg.ShowDialog(this)!=true)return;
            Open(dlg.FileName);if(Active is Editor editor)Dispatcher.BeginInvoke(()=>editor.Cutout());
        });
        Feature("Mosaic",Tr("자동 모자이크"),()=>{
            if(!CanDo())return;
            var dlg=new Microsoft.Win32.OpenFileDialog{Filter=Tr("그림 파일|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.webp")};
            if(dlg.ShowDialog(this)!=true)return;
            Open(dlg.FileName);if(Active is Editor editor)Dispatcher.BeginInvoke(()=>editor.AutoMosaic());
        });
        Feature("Studio",Tr("영상 편집"),()=>ClipStudio.Open(this));
        Button Small(string icon,string text,Action act)=>Btn(Row(Glyph(icon,Hint,17),Gap(Txt(text,13,Bright,true),7)),act,text,Plate,Bright,0,36);
        var bottom=new UniformGrid{Columns=3,Rows=1,Margin=new Thickness(-5,7,-5,8)};
        bottom.Children.Add(Small("Open",Tr("열기"),()=>Open()));bottom.Children.Add(Small("Copy",Tr("붙여넣기"),Paste));bottom.Children.Add(Small("Edit",Tr("연습하기"),Demo));
        var tryZoom=Btn(Row(Glyph("Select","#C9B9FF",17),Gap(Txt(Tr("자동 줌 체험"),13,"#DFD8FF",true),6),
            Gap(Txt(Tr("여수 일정표  ·  7.6초"),12,"#C7BCE6"),14),Gap(Txt(Tr("편집해 보기  ›"),12,"#D9CCFF",true),28)),
            ()=>ClipStudio.Open(this,ClipStudio.DemoPath,true),Tr("포인터 경로가 담긴 영상 예제 열기"),"#342C4D",Bright,0,38);
        if(!File.Exists(ClipStudio.DemoPath))tryZoom.Visibility=Visibility.Collapsed;
        var recoveryPath=ClipStudio.Recoverable();
        var recover=Btn(Tr("마지막 편집 복구"),()=>{
            var latest=ClipStudio.Recoverable();
            if(latest!=null)ClipStudio.Open(this,latest);else status.Text=Tr("남은 복구본이 없습니다.");
        },Tr("자동 저장된 프로젝트 열기"),"#3C315C","#ECDDFF",0,34);
        if(recoveryPath==null)recover.Visibility=Visibility.Collapsed;
        var footer=new DockPanel();var exit=Btn(Tr("종료"),Quit,Tr("Winshot 완전히 종료"),Plate,Hint,48,28);
        DockPanel.SetDock(exit,Dock.Right);footer.Children.Add(exit);footer.Children.Add(status);
        status.Foreground=B(Hint);status.Text=Tr("창을 닫아도 트레이에서 사용할 수 있습니다.");
        Content=new Border{Background=B(Plate),BorderBrush=B("#393A43"),BorderThickness=new Thickness(1),Padding=new Thickness(18,2,18,12),
            Child=Col(heading,start,grid,extras,Gap(LiveControls(),0,5),Gap(tryZoom,0,4),Gap(recover,0,5),bottom,new Border{Height=1,Background=B("#333440")},Gap(footer,0,7))};
    }
    internal Hub(string? preferencesPath=null){
        settingsFile=preferencesPath;
        prefs=Preferences.Read(settingsFile);
        if(preferencesPath!=null||!Environment.GetCommandLineArgs().Contains("--self-test"))I18n.Select(prefs.DisplayLanguage);
        ClipStudio.NativeStyle(this);
        Title="Winshot";WindowStartupLocation=WindowStartupLocation.CenterScreen;WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;Background=B("#17181E");SizeToContent=SizeToContent.Height;Width=442;
        UseLayoutRounding=true;
        BuildHome();
        AllowDrop=true;Drop+=(_,e)=>{if(e.Data.GetData(DataFormats.FileDrop) is string[] files&&files.Length>0)Open(files[0]);};
        PreviewKeyDown+=(_,e)=>{
            var key=e.Key==Key.System?e.SystemKey:e.Key==Key.ImeProcessed?e.ImeProcessedKey:e.Key;
            if(local.TryGetValue((Keyboard.Modifiers,key),out var run)){e.Handled=true;if(!e.IsRepeat)run();return;}
            if(e.Key==Key.Escape)Hide();
            else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.V)Paste();
            else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.O)Open();
            else if(e.Key==Key.Enter && Keyboard.FocusedElement is not Button)Start(CaptureKind.Area);
        };
        SourceInitialized+=(_,_)=>Setup();
        Closing+=(_,e)=>{if(!quitting){e.Cancel=true;Hide();}};
        Closed+=(_,_)=>{presenter?.Dispose();foreach(var pair in hotkeys)Desktop.UnregisterHotKey(handle,pair.id);tray.Visible=false;tray.Dispose();};
    }
    void Setup(){
        if(initiated)return;initiated=true;
        handle=new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(handle)?.AddHook(Hook);
        ConfigureShortcuts();
        var file=Path.Combine(AppContext.BaseDirectory,"Winshot.ico");
        tray.Icon=File.Exists(file)?new System.Drawing.Icon(file,32,32):System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Application;
        if(File.Exists(file))Icon=BitmapFrame.Create(new Uri(file));
        tray.MouseClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left)Bring();};
        tray.Visible=true;
    }
    void ConfigureShortcuts(){
        foreach(var pair in hotkeys)Desktop.UnregisterHotKey(handle,pair.id);
        hotkeys.Clear();ShortcutErrors.Clear();local.Clear();status.ToolTip=null;
        hotLabel.Text="Ctrl + Shift + "+prefs.AreaKey;
        void Hot(Key k,Action action,uint mods=3){
            int id=900+hotkeys.Count;
            if(Desktop.RegisterHotKey(handle,id,0x4000|mods,(uint)KeyInterop.VirtualKeyFromKey(k)))hotkeys.Add((id,action));
            else {
                var error=Marshal.GetLastWin32Error();ShortcutErrors.Add($"{k}={error}");
                local[((ModifierKeys)mods,k)]=action;
                status.Text=Tr("등록이 제한된 단축키는 이 창에서 작동합니다.");
                status.ToolTip=Tr("전역 단축키 등록 실패  ")+string.Join(", ",ShortcutErrors);
            }
        }
        Hot(Enum.Parse<Key>(prefs.AreaKey),()=>Start(CaptureKind.Area),6);Hot(Key.F,()=>Start(CaptureKind.Full));Hot(Key.T,()=>Start(CaptureKind.OCR));
        Hot(Key.S,()=>Start(CaptureKind.Quick));Hot(Key.R,()=>{if(Recorder!=null)Recorder.Stop();else Start(CaptureKind.Record);});
        Hot(Key.H,History);Hot(Key.End,()=>{if(Joining!=null)Joining.Finish();else Recorder?.Stop();});
        BuildTray();
    }
    void BuildTray(){
        tray.Text="Winshot  ·  "+hotLabel.Text;tray.ContextMenuStrip?.Dispose();
        var menu=new Forms.ContextMenuStrip();
        void Item(string title,Action act)=>menu.Items.Add(title,null,(_,_)=>act());
        Item(Tr("Winshot 열기"),Bring);Item(Tr("영역 캡처      ")+hotLabel.Text,()=>Start(CaptureKind.Area));Item(Tr("빠른 복사      Ctrl + Alt + S"),()=>Start(CaptureKind.Quick));
        Item(Tr("글자 추출      Ctrl + Alt + T"),()=>Start(CaptureKind.OCR));Item(Tr("스크롤 캡처"),()=>Start(CaptureKind.Scroll));
        Item(Tr("녹화 시작 / 종료      Ctrl + Alt + R"),()=>{if(Recorder!=null)Recorder.Stop();else Start(CaptureKind.Record);});
        liveTray=new Forms.ToolStripMenuItem(Tr("라이브 포인터 켜기"),null,(_,_)=>ToggleLive());menu.Items.Add(liveTray);RefreshLive();
        Item(Tr("실시간 클릭 줌 · OBS 설정"),()=>{if(CanDo()){OpenLiveSetup=true;Start(CaptureKind.Record);}});
        Item(Tr("Winshot Studio 열기"),()=>{if(CanDo())ClipStudio.Open(this);});
        Item(Tr("최근 기록      Ctrl + Alt + H"),History);Item(Tr("종료"),Quit);tray.ContextMenuStrip=menu;
    }
    nint Hook(nint h,int msg,nint wp,nint lp,ref bool handled){
        if(msg==0x312){var a=hotkeys.FirstOrDefault(x=>x.id==wp).act;if(a!=null){handled=true;Dispatcher.BeginInvoke(a);}}return 0;
    }
    void Quit(){if(Recorder!=null){Recorder.Stop();return;}quitting=true;Application.Current.Shutdown();}
    internal void CloseFixture(){quitting=true;Close();}
    internal int ShortcutCount=>hotkeys.Count;
    internal int FallbackCount=>local.Count;
    internal readonly List<string> ShortcutErrors=[];
    bool CanDo(){
        if(busy)return false;if(Active!=null){if(Active.WindowState==WindowState.Minimized)Active.WindowState=WindowState.Normal;Active.Activate();return false;}
        if(Recorder!=null){Recorder.Activate();return false;}if(Joining!=null){Joining.Activate();return false;}return true;
    }
    public void Bring(){if(!CanDo())return;popup?.Close();Show();WindowState=WindowState.Normal;Activate();Topmost=true;Topmost=false;}
    internal void Preview(Snapshot state,BitmapSource bitmap,int op){
        if(!prefs.Preview||op==2)return;popup?.Close();
        popup=new ResultPopup(this,state,bitmap,op==0?Tr("클립보드에 복사됨"):Tr("파일로 저장됨"));popup.Closed+=(_,_)=>popup=null;popup.Show();
    }
    internal void Settings(){
        var menu=new ContextMenu();
        menu.Items.Add(Menu(Tr("표시 언어")+"   ·   "+I18n.Native,ShowLanguages));
        menu.Items.Add(new Separator());
        var a=new MenuItem{Header=Tr("캡처 지연")};
        foreach(int sec in new[]{0,3,5,10,30})a.Items.Add(Menu(sec==0?Tr("바로 캡처"):sec+Tr("초 후"),()=>{Delay=sec;status.Text=sec==0?Tr("지연 없이 캡처합니다."):sec+Tr("초 후 캡처합니다.");},Delay==sec));
        var b=new MenuItem{Header=Tr("문자 인식 언어")};
        foreach(var z in new[]{("",Tr("Windows 기본")),("ko","한국어"),("en-US","English"),("ja","日本語"),("zh-Hans-CN","简体中文")})
            b.Items.Add(Menu(z.Item2,()=>{Lang=z.Item1;status.Text=Tr("문자 인식 언어  ·  ")+z.Item2;},Lang==z.Item1));
        menu.Items.Add(a);menu.Items.Add(b);
        var keyMenu=new MenuItem{Header=Tr("영역 캡처 단축키")};
        foreach(var key in new[]{"X","Q","D","W","F8"})keyMenu.Items.Add(Menu("Ctrl + Shift + "+key,()=>{SavePrefs(prefs with{AreaKey=key});status.Text=Tr("영역 캡처  ·  Ctrl + Shift + ")+key;ConfigureShortcuts();},prefs.AreaKey==key));
        menu.Items.Add(keyMenu);
        menu.Items.Add(Menu(Tr("캡처 후 미리보기"),()=>SavePrefs(prefs with{Preview=!prefs.Preview}),prefs.Preview));
        menu.Items.Add(Menu(Tr("실행 중 최근 기록 보관"),()=>{Keep=!Keep;if(!Keep)history.Clear();status.Text=Keep?Tr("기록은 앱 종료 시 지워집니다."):Tr("현재 기록을 비우고 기록 보관을 껐습니다.");},Keep));
        menu.Items.Add(Menu(Tr("녹화 영상 편집 열기"),()=>ClipStudio.Open(this)));
        menu.Items.Add(Menu(Tr("단축키 안내"),()=>Msg(Tr("영역 캡처     ")+hotLabel.Text+Tr("\n빠른 복사     Ctrl + Alt + S\n전체 화면     Ctrl + Alt + F\n글자 추출     Ctrl + Alt + T\n최근 기록     Ctrl + Alt + H\n녹화 시작과 중지     Ctrl + Alt + R\n스크롤 및 녹화 완료     Ctrl + Alt + End\n\n편집 중에는 F1으로 사용법을 열 수 있습니다."),this)));
        menu.Placement=PlacementMode.MousePoint;menu.IsOpen=true;
    }
    public async void Start(CaptureKind kind){
        if(!CanDo())return;busy=true;bool back=IsVisible;popup?.Close();Hide();
        try{
            if(Delay>0 && !await Countdown.Wait(Delay)){if(back)Show();return;}
            await Task.Delay(220);var rect=Desktop.Screens;var windows=Desktop.Windows(rect);
            var bitmap=Desktop.Capture(rect);
            ShowEditor(new Document(bitmap,kind==CaptureKind.Full),rect,windows,kind,back);
        }catch(Exception ex){Show();Msg(ex.Message,this);}finally{busy=false;if(Active==null)OpenLiveSetup=false;}
    }
    internal void ShowEditor(Document doc,DRect desktop=default,List<Rect>? windows=null,CaptureKind kind=CaptureKind.Area,bool back=true){
        popup?.Close();Hide();var overlay=new Editor(this,doc,desktop,windows??[],kind);
        Active=overlay;
        overlay.Closed+=(_,_)=>{if(Active==overlay)Active=null;OpenLiveSetup=false;
            if(!overlay.Redirect&&back&&!quitting)Bring();};
        overlay.Show();overlay.Activate();overlay.Focus();
    }
    internal void Demo(){if(CanDo())ShowEditor(Example.Make());}
    internal void Open(string? file=null){
        if(!CanDo())return;
        if(file==null){var dlg=new Microsoft.Win32.OpenFileDialog{Filter=Tr("이미지, 영상 및 프로젝트|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tif;*.tiff;*.webp;*.mp4;*.mov;*.mkv;*.webm;*.avi;*.m4v;*.winshot|모든 파일|*.*")};
            if(dlg.ShowDialog(this)!=true)return;file=dlg.FileName;}
        try{
            if(new[]{".mp4",".mov",".mkv",".webm",".avi",".m4v",".winshot"}.Contains(Path.GetExtension(file).ToLowerInvariant())){ClipStudio.Open(this,file);return;}
            ShowEditor(new Document(Pixels.Load(file),true));
        }catch(Exception ex){Msg(Tr("이미지를 열지 못했습니다.\n")+ex.Message,this);}
    }
    void Paste(){if(!CanDo())return;
        if(Clipboard.ContainsFileDropList()&&Clipboard.GetFileDropList() is {Count:>0} list&&list[0] is string item&&File.Exists(item)){Open(item);return;}
        if(Clipboard.GetImage() is BitmapSource b){Pixels.Check(b.PixelWidth,b.PixelHeight);ShowEditor(new Document(Pixels.From(Pixels.Read(b),b.PixelWidth,b.PixelHeight),true));}
        else Msg(Tr("클립보드에 복사한 이미지가 없습니다."),this);}
    public void Remember(Snapshot shot){
        if(!Keep)return;
        if(history.Count>0&&history[0].state==shot)return;
        history.Insert(0,(DateTime.Now,shot));
        long SizeOf(Snapshot s)=>(long)s.Image.PixelWidth*s.Image.PixelHeight*(s.Original==null?4:8)
            +s.Marks.Where(m=>m.Picture!=null).Sum(m=>(long)m.Picture!.PixelWidth*m.Picture.PixelHeight*4);
        while(history.Count>1&&(history.Count>12||history.Sum(s=>SizeOf(s.state))>185_000_000))history.RemoveAt(history.Count-1);
    }
    void History(){
        if(!CanDo())return;Bring();if(history.Count==0){Msg(Keep?Tr("복사, 저장 또는 고정한 이미지가 여기에 표시됩니다.\n기록은 Winshot을 종료하면 지워집니다."):Tr("설정에서 최근 기록 보관을 켜 주세요."),this);return;}
        var win=new Window{Owner=this,Title=Tr("Winshot  ·  최근 기록"),Width=460,Height=490,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Brushes.White};
        var list=Col();var dock=new DockPanel{Margin=new Thickness(16)};
        var clear=Btn(Tr("기록 모두 지우기"),()=>{history.Clear();win.Close();});
        DockPanel.SetDock(clear,Dock.Bottom);dock.Children.Add(clear);
        foreach(var s in history){
            var item=Row(new Image{Source=new Document(s.state).Output(),Stretch=Stretch.Uniform,Width=124,Height=70},
                Gap(Col(Txt(s.date.ToString("HH:mm:ss"),16,Ink,true),Txt($"{s.state.Image.PixelWidth} × {s.state.Image.PixelHeight} px",13,Muted)),16),Gap(Txt(Tr("편집"),13,Accent,true),22));
            list.Children.Add(Gap(Btn(item,()=>{win.Close();Dispatcher.BeginInvoke(()=>ShowEditor(new Document(s.state)));},Tr("다시 열기"),Lt,Ink,0,82),0,0,0,8));
        }
        dock.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});win.Content=dock;win.ShowDialog();
    }
}
sealed class Countdown {
    public static async Task<bool> Wait(int seconds){
        var label=Txt("",23,"#FFFFFF",true);bool stop=false;
        var w=new Window{Title="Winshot",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterScreen,SizeToContent=SizeToContent.WidthAndHeight,Topmost=true,Content=Box(Row(label,Gap(Btn(Tr("취소"),()=>stop=true,"",Slate,"#FFFFFF"),20)),18,Dark)};
        w.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)stop=true;};w.Closed+=(_,_)=>stop=true;
        w.Show();for(int i=seconds*10;i>0&&!stop;i--){label.Text=Trf("{0}초 후 캡처",(i+9)/10);await Task.Delay(100);}
        bool done=!stop;if(w.IsVisible)w.Close();return done;
    }
}
