namespace Winshot;

sealed partial class Editor : Window {
    readonly Hub app;
    internal readonly Document Doc;
    readonly DRect desktop;
    readonly List<Rect> windows;
    readonly CaptureKind kind;
    internal BitmapSource? Added {get;private set;}
    internal bool Redirect;
    bool ScreenMode=>!desktop.IsEmpty;
    readonly Grid root=new(){Background=B("#141518"),ClipToBounds=true};
    readonly Canvas hud=new(){ClipToBounds=true};
    readonly Stage layer;
    readonly StackPanel row=Row(),rail=Col();
    readonly Border tools,commands,tipBox;
    readonly Dictionary<Tool,Button> buttons=new();
    readonly TextBlock tip=Txt("",13,"#F8FAFF",true);
    readonly DispatcherTimer timeout=new(){Interval=TimeSpan.FromSeconds(3.2)};
    readonly Border colorDot=Box(new Border{Width=19,Height=19},0,"#FF5145",5);
    readonly TextBlock thickness=Txt("5",14,"#FFFFFF",true);
    Tool tool=Tool.Arrow;
    Color color=C("#FA4B42");
    int width=5,mode,lettering=1,align;
    string stamp="✓";
    bool snap,hidden,redrawing,reading;
    internal double Zoom=1;
    Point origin,pan;
    double factor=1;
    int selected=-1,handleIndex=-1;
    Mark? preview,original;
    Rect initial;
    Point from,dragScreen,lastPointer;
    CaptureKind action;
    enum Gesture {Idle, NewArea, ResizeArea, MoveArea, Draw, Move, Resize, Pan}
    Gesture gesture;
    TextBox? input;
    Mark? draft;
    int draftIndex=-1;
    static readonly string[] Palette=["#FA4B42","#FF9836","#FFDF38","#63D54C","#04BEB6","#3987FF","#8C53F6","#F44894","#FFFFFF","#111317"];
    static Border Bar(StackPanel panel){
        var b=Box(panel,4,"#FC212226",10);b.BorderThickness=new Thickness(1);b.BorderBrush=B("#55575D");
        b.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=14,ShadowDepth=3,Opacity=.24};return b;
    }
    public Editor(Hub hub,Document doc,DRect screen,List<Rect> frames,CaptureKind kind){
        app=hub;Doc=doc;desktop=screen;windows=frames;this.kind=action=kind;snap=kind==CaptureKind.Snap;
        Title="Winshot  ·  "+(ScreenMode?Tr("화면 캡처"):Tr("이미지 편집"));
        WindowStartupLocation=ScreenMode?WindowStartupLocation.Manual:WindowStartupLocation.CenterScreen;
        if(ScreenMode){
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;Topmost=true;
            SourceInitialized+=(_,_)=>Desktop.SetWindowPos(new WindowInteropHelper(this).Handle,-1,desktop.X,desktop.Y,desktop.Width,desktop.Height,0x0040);
        }else{
            Width=Min(1240,SystemParameters.WorkArea.Width*.90);Height=Min(860,SystemParameters.WorkArea.Height*.9);
            MinHeight=440;MinWidth=640;AllowDrop=true;
            Drop+=(_,e)=>{if(e.Data.GetData(DataFormats.FileDrop) is string[] file&&file.Length>0)Place(Pixels.Load(file[0]));};
        }
        UseLayoutRounding=true;SnapsToDevicePixels=true;Background=B("#141518");
        layer=new Stage(this){Focusable=true,Cursor=Cursors.Cross};root.Children.Add(layer);root.Children.Add(hud);Content=root;
        tools=Bar(row);commands=Bar(rail);tipBox=Box(tip,9,"#EB1B1D23",8);tipBox.IsHitTestVisible=false;
        hud.Children.Add(tools);hud.Children.Add(commands);hud.Children.Add(tipBox);
        timeout.Tick+=(_,_)=>{timeout.Stop();tipBox.Visibility=Visibility.Collapsed;};
        Toolbar();
        SizeChanged+=(_,_)=>Layout();Loaded+=(_,_)=>{
            if(ScreenMode)Desktop.SetWindowPos(new WindowInteropHelper(this).Handle,-1,desktop.X,desktop.Y,desktop.Width,desktop.Height,0x0040);
            layer.Focus();Layout();
            if(Doc.Region.IsEmpty)Prompt();else if(!ScreenMode)Tell(Tr("휠로 확대  ·  가운데 버튼으로 이동  ·  F1 도움말"));
        };
        Closed+=(_,_)=>{timeout.Stop();};
        PreviewKeyDown+=OnKey;
        layer.MouseLeftButtonDown+=Down;layer.MouseLeftButtonUp+=Up;layer.MouseMove+=Move;
        layer.MouseDown+=(_,e)=>{if(!ScreenMode&&e.ChangedButton==MouseButton.Middle){gesture=Gesture.Pan;dragScreen=e.GetPosition(layer);layer.CaptureMouse();}};
        layer.MouseUp+=(_,e)=>{if(gesture==Gesture.Pan){gesture=Gesture.Idle;layer.ReleaseMouseCapture();}};
        layer.MouseRightButtonUp+=(_,_)=>{if(gesture!=Gesture.Idle){CancelDrag();return;}if(Doc.Region.IsEmpty){Close();return;}Options();};
        layer.MouseWheel+=(_,e)=>{
            if(ScreenMode){SetWidth(Clamp(width+(e.Delta>0?1:-1),1,24));return;}
            ChangeZoom(e.Delta>0?1.15:1/1.15,e.GetPosition(layer));};
        layer.LostMouseCapture+=(_,_)=>{if(gesture!=Gesture.Idle)CancelDrag();};
    }
    void Prompt()=>Tell(snap?Tr("클릭으로 창 선택  ·  Tab으로 직접 선택  ·  Esc 취소"):
        (kind switch{CaptureKind.OCR=>Tr("글자를 읽을 영역"),CaptureKind.Record=>Tr("녹화할 영역"),CaptureKind.Scroll=>Tr("스크롤할 본문 영역"),_=>Tr("캡처할 영역")})+Tr("을 드래그하세요    ·    Tab 창 선택    F 전체    Esc 취소"),true);
    Button Command(string icon,string title,Action act,bool vertical=false,string col="#F5F7FB"){
        var btn=Btn(Glyph(icon,col,19),()=>{Commit();layer.Focus();act();},title,"#00000000",col,35,35);
        btn.Focusable=false;(vertical?rail:row).Children.Add(btn);return btn;
    }
    void Divider(bool side=false){
        (side?rail:row).Children.Add(new Border{Background=B("#46474C"),Width=side?23:1,Height=side?1:22,Margin=new Thickness(side?0:3,side?3:0,side?0:3,side?3:0),VerticalAlignment=VerticalAlignment.Center});
    }
    void Toolbar(){
        void Add(Tool t,string label){var b=Command(t.ToString(),label,()=>{if(tool==t && t is Tool.Text or Tool.Number or Tool.Stamp or Tool.Arrow or Tool.Rectangle or Tool.Ellipse or Tool.Mosaic or Tool.Blur or Tool.Mask)Variants();else Choose(t);});buttons[t]=b;}
        Add(Tool.Select,Tr("주석 선택 및 편집  S"));Add(Tool.Pen,Tr("펜  P"));Add(Tool.Line,Tr("직선  L"));Add(Tool.Arrow,Tr("화살표  A"));Add(Tool.Rectangle,Tr("사각형  R"));Add(Tool.Ellipse,Tr("타원  O"));Add(Tool.Marker,Tr("형광펜  M"));
        Add(Tool.Text,Tr("텍스트  T"));Add(Tool.Number,Tr("순서 번호  N"));Divider();Add(Tool.Mosaic,Tr("모자이크  B"));Add(Tool.Blur,Tr("흐림"));Add(Tool.Mask,Tr("불투명 가리기  K"));Add(Tool.Spot,Tr("강조  H"));Add(Tool.Loupe,Tr("돋보기  J"));Add(Tool.Stamp,Tr("기호 스탬프  G"));
        Add(Tool.Pick,Tr("색상 추출  I"));Add(Tool.Measure,Tr("픽셀 자  U"));Divider();
        var palette=Btn(colorDot,PaletteMenu,Tr("색상 변경"),"#00000000",Ink,35,35);palette.Focusable=false;row.Children.Add(palette);
        var thick=Btn(thickness,ThicknessMenu,Tr("굵기와 크기"),"#00000000",Ink,31,35);thick.Focusable=false;row.Children.Add(thick);
        Command("Undo",Tr("실행 취소  Ctrl + Z"),()=>Undo(false));Command("Redo",Tr("다시 실행  Ctrl + Y"),()=>Undo(true));
        Command("Cutout",Tr("AI 배경 제거  Ctrl + Shift + B"),Cutout,false,"#98EBDC");
        Command("Frame",Tr("배경 및 모서리 꾸미기"),Decorate,false,"#FFD361");Command("Options",Tr("자르기, 이미지 조정, 더 보기"),Options); 
        Command("Close",Tr("닫기  Esc"),Close,true);Command("Move",Tr("선택 영역 이동  Space + 드래그"),()=>{moveMode=!moveMode;Tell(moveMode?Tr("영역을 드래그하세요. 도구를 선택하면 이동 모드가 끝납니다."):Tr("이동 모드를 껐습니다."));},true);
        if(ScreenMode)Command("Edit",Tr("별도 편집기에서 열기  E"),Detach,true);
        else Command("Capture",Tr("다시 자르기  C"),CropMode,true);
        Divider(true);Command("Copy",Tr("클립보드에 복사  Ctrl + C"),()=>Export(0),true,"#91BFFF");Command("Save",Tr("파일 저장  Ctrl + S"),()=>Export(1),true);
        Command("Pin",Tr("화면에 고정  F"),()=>Export(2),true);Divider(true);Command("OCR",Tr("텍스트 추출  Ctrl + T"),()=>Recognize(false),true);
        Command("Mosaic",Tr("얼굴과 개인정보 자동 모자이크  Ctrl + M"),AutoMosaic,true,"#FFBA81");
        Command("Mask",Tr("개인정보 모자이크  Ctrl + B"),()=>Recognize(true),true,"#FFBA81");
        if(ScreenMode){Command("Scroll",Tr("스크롤 캡처"),Scroll,true);Command("Video",Tr("선택 영역 녹화"),Record,true);}
        else{Command("Window",Tr("화면에서 이미지 추가"),AddCapture,true);Command("Open",Tr("이미지 레이어 추가"),Insert,true);Command("Full",Tr("화면에 맞추기  Ctrl + 0"),ResetZoom,true);}
        Choose(tool);
    }
    internal void Choose(Tool t){
        selected=-1;moveMode=false;tool=t;mode=0;
        colorDot.Background=B(color);thickness.Text=width.ToString();
        foreach(var b in buttons)b.Value.Background=B(b.Key==t?Accent:"#00000000");
        layer.InvalidateVisual();
    }
    void Variants(){
        if(tool==Tool.Stamp){Pop(buttons[tool],new[]{"✓","✕","★","!","?","♥","↗","●","▶","※","◎","✎","☑","☒","☎","✈","▸","⚑","⚠","☀","✚"}.Select(x=>Menu(x,()=>stamp=x,stamp==x)).ToArray());return;}
        if(tool is Tool.Mosaic or Tool.Mask or Tool.Blur){Pop(buttons[tool],Menu(Tr("자동 모자이크   Ctrl + M"),AutoMosaic),Menu(Tr("모자이크"),()=>Choose(Tool.Mosaic)),Menu(Tr("흐림"),()=>Choose(Tool.Blur)),Menu(Tr("검은색으로 덮기"),()=>Choose(Tool.Mask)),Menu(Tr("연락처 등 가리기   Ctrl + B"),()=>Recognize(true)),Menu(Tr("얼굴 가리기   Ctrl + G"),()=>ReadCodesOrFaces(true)));return;}
        Pop(buttons[tool],VariantMenu(tool,null).ToArray());
    }
    IEnumerable<MenuItem> VariantMenu(Tool t,Mark? mark){
        string[] variants=t switch{
            Tool.Arrow=>[Tr("단방향"),Tr("양방향"),Tr("열린 화살표"),Tr("굵은 화살표"),Tr("꼬리가 가는 화살표")],
            Tool.Text=>[Tr("투명 배경"),Tr("흰색 배경"),Tr("검은색 배경")],
            Tool.Number=>[Tr("숫자   1, 2, 3"),Tr("로마 숫자   I, II, III"),Tr("대문자   A, B, C"),Tr("소문자   a, b, c")],
            _=>[Tr("윤곽선"),Tr("반투명 채움"),Tr("단색 채움")]};
        int at=selected;
        void Change(Mark next){if(at>=0&&at<Doc.Marks.Length&&Doc.Marks[at]==mark){Doc.Replace(at,next);Refresh();}}
        foreach(var (name,index) in variants.Select((n,i)=>(n,i)))
            yield return Menu(name,()=>{if(mark==null)mode=index;else Change(mark with{Mode=index});},(mark?.Mode??mode)==index);
        if(t==Tool.Arrow&&mark!=null)yield return Menu(Tr("방향 뒤집기"),()=>Change(mark with{A=mark.Z,Z=mark.A}));
        if(t!=Tool.Text)yield break;
        foreach(var (name,flag) in new[]{(Tr("굵게"),1),(Tr("기울임"),2),(Tr("밑줄"),4),(Tr("취소선"),8)})
            yield return Menu(name,()=>{if(mark==null)lettering^=flag;else Change(mark with{Lettering=mark.Lettering^flag});},((mark?.Lettering??lettering)&flag)!=0);
        foreach(var (name,index) in new[]{(Tr("왼쪽 정렬"),0),(Tr("가운데 정렬"),1),(Tr("오른쪽 정렬"),2)})
            yield return Menu(name,()=>{if(mark==null)align=index;else Change(mark with{Align=index});},(mark?.Align??align)==index);
    }
    void SetColor(Color c){color=c;colorDot.Background=B(c);if(selected>=0)Doc.Replace(selected,Doc.Marks[selected] with {Color=c});Refresh();}
    void SetWidth(int value){width=value;thickness.Text=width.ToString();if(selected>=0)Doc.Replace(selected,Doc.Marks[selected] with {Width=value});Refresh();}
    void PaletteMenu(){
        var pop=new Popup{PlacementTarget=colorDot,Placement=PlacementMode.Top,StaysOpen=false,AllowsTransparency=true};
        var swatches=Row();
        foreach(var hex in Palette){var b=Btn(Box(new Border{Width=21,Height=21},0,hex,6),()=>{SetColor(C(hex));pop.IsOpen=false;},hex,Dark,"#FFFFFF",31,32);swatches.Children.Add(b);}
        swatches.Children.Add(Btn("+",()=>{pop.IsOpen=false;using var d=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.Color.FromArgb(color.R,color.G,color.B)};if(d.ShowDialog()==Forms.DialogResult.OK)SetColor(Color.FromRgb(d.Color.R,d.Color.G,d.Color.B));},Tr("다른 색"),Slate,"#FFFFFF",32,32));
        pop.Child=Box(swatches,6,Dark,9);pop.IsOpen=true;
    }
    void ThicknessMenu()=>Pop(thickness,new[]{1,2,3,4,5,7,9,12,16,20,24}.Select(x=>Menu($"{x} px",()=>SetWidth(x),width==x)).ToArray());
    void Options(){
        var opts=new List<MenuItem>{Menu(Tr("선택 영역 다시 지정   C"),CropMode),Menu(Tr("크기를 숫자로 지정"),Dimensions),Menu(Tr("이미지 추가"),Insert),Menu(Tr("클립보드 이미지 추가   Ctrl + V"),Paste),
            Menu(Tr("밝기, 대비, 채도 조정   Ctrl + J"),AdjustImage),Menu(Tr("색상 반전"),()=>Effect(0)),
            Menu(Tr("좌우 뒤집기"),()=>Effect(4)),Menu(Tr("상하 뒤집기"),()=>Effect(6)),Menu(Tr("오른쪽으로 90° 회전"),()=>Effect(5)),Menu(Tr("모든 주석 지우기"),()=>{selected=-1;Doc.Set(Doc.State with{Marks=[]});Refresh();}),Menu(Tr("사용법   F1"),Help)};
        var ratioEntry=new MenuItem{Header=Tr("비율에 맞춰 자르기")};
        foreach(var p in new[]{(1,1),(4,3),(3,2),(16,10),(16,9),(9,16)})ratioEntry.Items.Add(Menu($"{p.Item1} × {p.Item2}",()=>Ratio(p.Item1,p.Item2)));
        opts.Insert(2,ratioEntry);
        opts.Insert(0,Menu(Tr("AI 배경 제거   Ctrl + Shift + B"),Cutout));
        opts.Insert(1,Menu(Tr("얼굴과 개인정보 자동 모자이크   Ctrl + M"),AutoMosaic));
        opts.Insert(3,Menu(Tr("QR 코드 읽기   Ctrl + Q"),()=>ReadCodesOrFaces(false)));
        opts.Insert(4,Menu(Tr("얼굴 가리기   Ctrl + G"),()=>ReadCodesOrFaces(true)));
        if(!ScreenMode)opts.Insert(3,Menu(Tr("화면에서 이미지 추가"),AddCapture));
        if(selected>=0)opts.Insert(0,Menu(Tr("선택한 주석 삭제   Del"),Delete));
        if(selected>=0&&Doc.Marks[selected] is {Kind:Tool.Arrow or Tool.Number or Tool.Rectangle or Tool.Ellipse or Tool.Text} m){
            var props=new MenuItem{Header=Tr("선택한 주석 모양")};
            foreach(var item in VariantMenu(m.Kind,m))props.Items.Add(item);
            opts.Insert(0,props);
        }
        Pop(tools,opts.ToArray());
    }
    void Undo(bool forward){if(forward)Doc.Redo();else Doc.Undo();selected=-1;Layout();}
    void Delete(){if(selected<0)return;Doc.Replace(selected,null);selected=-1;Refresh();}
    void Help()=>Msg(Tr("P 펜    L 선    A 화살표    R 사각형    O 타원    M 형광펜\nT 글자    N 번호    B 모자이크    K 검은색 가림    H 강조\nJ 돋보기    I 색 추출    G 기호    U 길이    S 주석 선택\n\n도구를 한 번 더 누르면 화살표, 채움, 글자 서식, 번호, 기호를 변경할 수 있습니다.\nS로 주석을 선택하고 끌어 이동합니다. 점을 끌면 크기가 바뀝니다. 글자는 두 번 클릭해 고칩니다.\n\nShift 정각과 정비율    Space + 드래그 영역 이동\nC 다시 자르기    Tab 도구 숨기기    F 고정    E 편집기\nCtrl + C 복사    Ctrl + S 저장    Ctrl + T 글자 추출\nCtrl + Q QR 코드    Ctrl + J 이미지 조정\nCtrl + B 연락처 등 가리기    Ctrl + G 얼굴 가리기\nCtrl + Z 취소    Ctrl + Y 다시 실행    Esc 닫기"),this);
    internal void Tell(string text,bool persist=false){
        timeout.Stop();tip.Text=text;tipBox.Visibility=Visibility.Visible;PositionTip();if(!persist)timeout.Start();
    }
    void PositionTip(){
        if(tipBox.Visibility!=Visibility.Visible)return;
        var r=SafeArea();tip.MaxWidth=Max(130,r.Width-55);tipBox.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        Canvas.SetLeft(tipBox,r.X+Max(0,(r.Width-tipBox.DesiredSize.Width)/2));Canvas.SetTop(tipBox,r.Y+14);
    }
    Rect SafeArea(){
        var full=new Rect(0,0,Max(1,root.ActualWidth),Max(1,root.ActualHeight));
        if(!ScreenMode||factor<=0||root.ActualWidth<1)return full;
        var mouse=Forms.Cursor.Position;
        if(!Doc.Region.IsEmpty)mouse=new((int)(desktop.X+Doc.Region.X+Doc.Region.Width/2),(int)(desktop.Y+Doc.Region.Y+Doc.Region.Height/2));
        var b=Forms.Screen.FromPoint(mouse).Bounds;
        var s=Rect.Intersect(full,new Rect((b.X-desktop.X)*factor,(b.Y-desktop.Y)*factor,b.Width*factor,b.Height*factor));return s.IsEmpty?full:s;
    }
    void ChangeZoom(double scale,Point center){
        var was=Viewport(center);Zoom=Clamp(Zoom*scale,.18,12);Layout();pan+=center-Surface(was);Layout();
        Tell(Trf("확대  {0}%",Round(factor*100)));
    }
    void ResetZoom(){Zoom=1;pan=new();Layout();}
    internal void Layout(){
        double w=root.ActualWidth,h=root.ActualHeight;if(w<=0||h<=0)return;
        if(ScreenMode){origin=new();factor=w/desktop.Width;}
        else {
            factor=Max(.001,Min((w-138)/Doc.Image.PixelWidth,(h-145)/Doc.Image.PixelHeight)*Zoom);
            var dx=(w-Doc.Image.PixelWidth*factor)/2-16;var dy=(h-Doc.Image.PixelHeight*factor)/2-10;
            origin=new Point(Clamp(dx+pan.X,60-Doc.Image.PixelWidth*factor,w-60),Clamp(dy+pan.Y,60-Doc.Image.PixelHeight*factor,h-60));
            pan=new(origin.X-dx,origin.Y-dy);
        }
        PositionTip();Refresh();
    }
    Point Surface(Point p)=>new(origin.X+p.X*factor,origin.Y+p.Y*factor);
    Point Viewport(Point p)=>new(Round((p.X-origin.X)/factor),Round((p.Y-origin.Y)/factor));
    Point Limit(Point p,Rect r)=>new(Clamp(p.X,r.Left,r.Right),Clamp(p.Y,r.Top,r.Bottom));
    Rect SurfaceRect=>new(Surface(Doc.Region.TopLeft),Surface(Doc.Region.BottomRight));
    void Refresh(){
        layer.InvalidateVisual();
        bool show=!Doc.Region.IsEmpty&&!hidden&&gesture is not (Gesture.NewArea or Gesture.MoveArea or Gesture.ResizeArea);
        tools.Visibility=commands.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        if(!show||root.ActualWidth<=1)return;
        var safe=SafeArea();var sr=SurfaceRect;
        void PlaceBar(Border b,bool side){
            b.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));var len=b.DesiredSize;
            double k=Max(.3,Min(1,Min((safe.Width-(side?20:58))/len.Width,(safe.Height-(side?80:20))/len.Height)));
            b.RenderTransform=new ScaleTransform(k,k);double w=len.Width*k,h=len.Height*k;
            double x=side?sr.Right+12:sr.X+(sr.Width-w)/2, y=side?sr.Top:sr.Bottom+13;
            if(side&&x+w+6>safe.Right&&sr.Left-w-12>=safe.Left)x=sr.Left-w-12;
            if(!side&&y+h+6>safe.Bottom&&sr.Top-h-12>=safe.Top)y=sr.Top-h-12;
            x=Clamp(x,safe.Left+6,Max(safe.Left+6,safe.Right-w-6-(side?0:21)));
            y=Clamp(y,safe.Top+6,Max(safe.Top+6,safe.Bottom-h-6-(side?55:0)));
            if(side && y+h>Canvas.GetTop(tools)-4 && y<Canvas.GetTop(tools)+tools.DesiredSize.Height+4 &&
                x<Canvas.GetLeft(tools)+tools.DesiredSize.Width*tools.RenderTransform.Value.M11 && x+w>Canvas.GetLeft(tools)){
                x=Max(safe.Left+4,safe.Right-w-6);
            }
            Canvas.SetLeft(b,Round(x));Canvas.SetTop(b,Round(y));
        }
        PlaceBar(tools,false);PlaceBar(commands,true);
    }
    sealed class Stage(Editor e) : FrameworkElement {
        protected override void OnRender(DrawingContext dc)=>e.PaintSurface(dc);
    }
    static Point[] Handles(Rect r)=>[r.TopLeft,new(r.X+r.Width/2,r.Top),r.TopRight,new(r.Right,r.Y+r.Height/2),r.BottomRight,new(r.X+r.Width/2,r.Bottom),r.BottomLeft,new(r.Left,r.Y+r.Height/2)];
    void PaintSurface(DrawingContext dc){
        var whole=new Rect(0,0,layer.ActualWidth,layer.ActualHeight);dc.DrawRectangle(B("#16171B"),null,whole);
        dc.PushTransform(new MatrixTransform(factor,0,0,factor,origin.X,origin.Y));
        Doc.Draw(dc,preview,gesture is Gesture.Move or Gesture.Resize?selected:-1);
        dc.Pop();
        if(Doc.Region.IsEmpty){
            dc.DrawRectangle(B("#5D040A14"),null,whole);
            if(snap&&!hover.IsEmpty){var s=new Rect(Surface(hover.TopLeft),Surface(hover.BottomRight));dc.DrawRectangle(B("#403B96FF"),Stroke(B("#69A8FF"),2),s);}
            else if(ScreenMode&&lastPointer!=default){
                var c=Stroke(B("#AFFFFFFF"));dc.DrawLine(c,new(lastPointer.X,0),new(lastPointer.X,whole.Height));dc.DrawLine(c,new(0,lastPointer.Y),new(whole.Width,lastPointer.Y));
            }
            return;
        }
        var r=SurfaceRect;
        dc.DrawGeometry(B("#90050B14"),null,new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(whole),new RectangleGeometry(r)));
        var blue=B("#4697FF");
        dc.DrawRectangle(null,Stroke(blue,1.4),r);
        if(!hidden){
            foreach(var h in Handles(r))dc.DrawEllipse(blue,Stroke(Brushes.White,1),h,4.5,4.5);
            var t=Letters($"{(int)Doc.Region.Width} × {(int)Doc.Region.Height}",13,Brushes.White,true);
            var p=new Point(Clamp(r.X+(r.Width-t.Width)/2-8,3,Max(3,whole.Width-t.Width-19)),Max(3,r.Top-34));
            dc.DrawRoundedRectangle(B("#E01B1C20"),null,new Rect(p,new Size(t.Width+16,t.Height+7)),6,6);dc.DrawText(t,p+new Vector(8,3));
        }
        if(selected>=0&&selected<Doc.Marks.Length){
            var v=preview??Doc.Marks[selected];var box=new Rect(Surface(v.Bounds.TopLeft),Surface(v.Bounds.BottomRight));box.Inflate(3,3);
            dc.DrawRectangle(null,new Pen(blue,1.6){DashStyle=DashStyles.Dash},box);dc.DrawEllipse(Brushes.White,Stroke(blue,2),Surface(v.Handle),5,5);
        }
    }
}
