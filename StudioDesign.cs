namespace Winshot;
using System.Windows.Shell;
using System.Windows.Markup;

// Native resizable frame keeps Snap layouts, the taskbar preview and system shortcuts.
sealed partial class ClipStudio {
    const string Base="#252527",Chrome="#313133",Purple="#7EB6F3",RuleColor="#454549";
    readonly TextBlock projectName=Txt(Tr("새 편집"),15,PInk,true),autosaved=Txt("",11,PSub);
    readonly TextBlock timelineTitle=Txt(Tr("타임라인"),13,Light,true),viewTitle=Txt(Tr("미리보기"),12,Gray,true);
    readonly TextBlock position=Txt("",13,Light,true);
    readonly Border editArea=new(){Background=B(Paper),BorderBrush=B(Line),BorderThickness=new Thickness(1,0,0,0)};
    static string[] PanelNames=>[Tr("클립"),Tr("자막"),Tr("가리기"),Tr("배경"),Tr("포인터"),Tr("줌"),Tr("키 표시"),Tr("카메라")];
    static readonly string[] PanelSymbols=["Cut","Captions","Shield","Picture","Cursor","Focus","Keys","Camera"];
    readonly StackPanel rail=new();
    readonly Border changes=new(),panelGlyph=new();
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(nint hwnd,int attr,ref int value,int length);
    internal static void NativeStyle(Window win){
        win.UseLayoutRounding=true;win.SnapsToDevicePixels=true;
        win.TaskbarItemInfo=new TaskbarItemInfo();
        win.SourceInitialized+=(_,_)=>{
            var handle=new WindowInteropHelper(win).Handle;
            int dark=win is ClipStudio?0:1,tint=win is ClipStudio?0xF0EEEE:0x1B1716;
            DwmSetWindowAttribute(handle,20,ref dark,4);DwmSetWindowAttribute(handle,35,ref tint,4);
        };
        var file=Path.Combine(AppContext.BaseDirectory,"Winshot.ico");
        if(File.Exists(file))win.Icon=BitmapFrame.Create(new Uri(file));
    }
    internal static void Theme(FrameworkElement host,bool pale=false){
        var xml="""
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
 <Style TargetType="Slider">
  <Setter Property="Height" Value="22"/>
  <Setter Property="Foreground" Value="#9074FC"/>
  <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Slider">
   <Grid Background="Transparent">
    <Border Background="#3B3D47" Height="4" CornerRadius="2"/>
    <Track x:Name="PART_Track">
     <Track.DecreaseRepeatButton><RepeatButton Command="Slider.DecreaseLarge" Focusable="False">
      <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="#9375FF" Height="4" CornerRadius="2"/></ControlTemplate></RepeatButton.Template>
     </RepeatButton></Track.DecreaseRepeatButton>
     <Track.IncreaseRepeatButton><RepeatButton Command="Slider.IncreaseLarge" Focusable="False"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
     <Track.Thumb><Thumb Width="14" Height="20" Cursor="Hand"><Thumb.Template><ControlTemplate TargetType="Thumb"><Grid Background="Transparent"><Ellipse Fill="#F8F7FF" Height="12" Width="12" Stroke="#CBBFFF"/></Grid></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
    </Track>
   </Grid>
  </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style TargetType="ScrollBar">
  <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ScrollBar">
   <Grid Background="Transparent" Width="9" x:Name="rail">
    <Track x:Name="PART_Track" IsDirectionReversed="True" Focusable="false">
     <Track.Thumb><Thumb Background="#53535F" Cursor="Hand"><Thumb.Template><ControlTemplate TargetType="Thumb"><Border Background="{TemplateBinding Background}" Margin="2" CornerRadius="3"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
    </Track>
   </Grid>
   <ControlTemplate.Triggers><Trigger Property="Orientation" Value="Horizontal">
    <Setter TargetName="rail" Property="Width" Value="Auto"/><Setter TargetName="rail" Property="Height" Value="9"/>
    <Setter TargetName="PART_Track" Property="IsDirectionReversed" Value="False"/>
   </Trigger></ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style TargetType="CheckBox">
  <Setter Property="Cursor" Value="Hand"/>
  <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="CheckBox">
   <DockPanel LastChildFill="True" Background="Transparent" MinHeight="23">
    <Border DockPanel.Dock="Right" Width="33" Height="18" Margin="6,0,0,0" CornerRadius="10" Background="#454651" Name="Track">
      <Ellipse x:Name="Dot" Fill="#F9FAFF" Width="12" Height="12" HorizontalAlignment="Left" Margin="3,0"/>
    </Border>
    <ContentPresenter ContentSource="Content" VerticalAlignment="Center"/>
   </DockPanel>
   <ControlTemplate.Triggers>
    <Trigger Property="IsChecked" Value="True"><Setter TargetName="Track" Property="Background" Value="#7A5CF2"/><Setter TargetName="Dot" Property="HorizontalAlignment" Value="Right"/></Trigger>
    <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value=".38"/></Trigger>
   </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style TargetType="TextBox">
  <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="TextBox">
   <Border x:Name="shell" Background="{TemplateBinding Background}" BorderThickness="1" BorderBrush="{TemplateBinding BorderBrush}" CornerRadius="6" SnapsToDevicePixels="True">
    <ScrollViewer x:Name="PART_ContentHost" VerticalAlignment="{TemplateBinding VerticalContentAlignment}" Padding="{TemplateBinding Padding}"/>
   </Border>
   <ControlTemplate.Triggers><Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="shell" Property="BorderBrush" Value="#4085EA"/></Trigger></ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
 </Style>
</ResourceDictionary>
""";
        if(pale)xml=xml.Replace("#3B3D47","#D2D3D7").Replace("#9074FC",Blue).Replace("#9375FF",Blue)
            .Replace("#7A5CF2",Blue).Replace("#53535F","#C4C4C9").Replace("#454651","#B6B8C0")
            .Replace("#CBBFFF","#BFC0C7").Replace("#F8F7FF","#FFFFFF").Replace("Height=\"4\" CornerRadius=\"2\"","Height=\"3\" CornerRadius=\"2\"")
            .Replace("Height=\"22\"","Height=\"19\"");
        host.Resources=(ResourceDictionary)XamlReader.Parse(xml);
    }
    static FrameworkElement Symbol(string key,string color=Light,double size=18){
        var d=key switch{
            "Loop"=>"M4,12 V9 Q4,6 7,6 H20 M16,2 L20,6 16,10 M20,12 V15 Q20,18 17,18 H4 M8,14 L4,18 8,22",
            "Close"=>"M5,5 L19,19 M19,5 L5,19","Max"=>"M5,5 H19 V19 H5Z",
            "Restore"=>"M5,9 H15 V19 H5Z M9,9 V5 H19 V15 H16",
            "Cursor"=>"M4,2 L20,13 13,14 17,21 14,22 10,15 5,20 Z M15,3 L17,1 M19,7 H22",
            "Focus"=>"M3,9 V4 H8 M16,4 H21 V9 M21,15 V20 H16 M3,15 V20 H8 M8,12 A4,4 0 1 1 16,12 A4,4 0 1 1 8,12 M12,10 V14 M10,12 H14",
            "Captions"=>"M2,5 Q2,4 4,4 H20 Q22,4 22,6 V18 Q22,20 20,20 H4 Q2,20 2,18Z M10,10 C5,6 4,18 10,14 M18,10 C13,6 12,18 18,14",
            "Shield"=>"M12,2 L21,5 V11 Q21,18 12,22 Q3,18 3,11 V5 Z M9,11 L11,14 16,9",
            "Keys"=>"M2,6 H22 V19 H2 Z M5,10 H6 M9,10 H10 M13,10 H14 M17,10 H18 M5,13 H6 M9,13 H10 M13,13 H14 M17,13 H18 M8,16 H16",
            "Camera"=>"M2,7 H6 L8,4 H16 L18,7 H22 V20 H2 Z M8,13 A4,4 0 1 1 16,13 A4,4 0 1 1 8,13",
            "Cut"=>"M5,3 A3,3 0 1 1 5,9 A3,3 0 1 1 5,3 M5,15 A3,3 0 1 1 5,21 A3,3 0 1 1 5,15 M7,8 L21,20 M7,16 L21,4",
            "Picture"=>"M3,4 H21 V20 H3 Z M3,16 L9,10 15,16 18,13 21,16 M15,9 A1,1 0 1 0 17,9 A1,1 0 1 0 15,9",
            "Play"=>"M7,4 L20,12 7,20 Z","Pause"=>"M6,4 H10 V20 H6Z M14,4 H18 V20 H14 Z",
            "Next"=>"M5,5 L15,12 5,19 Z M19,5 V19","Prev"=>"M19,5 L9,12 19,19 Z M5,5 V19",
            "Wave"=>"M2,10 V14 M6,5 V19 M10,8 V16 M14,2 V22 M18,6 V18 M22,10 V14",
            "Export"=>"M12,16 V2 M7,7 L12,2 17,7 M4,11 V21 H20 V11",
            "Save"=>"M4,3 H17 L21,7 V21 H4 Z M8,3 V9 H16 V3 M8,21 V14 H17 V21",
            "Import"=>"M4,7 H20 V21 H4 Z M12,2 V14 M8,10 L12,14 16,10",
            "Undo"=>"M8,4 L3,9 8,14 M3,9 H15 Q21,9 21,15 Q21,20 15,20 H11",
            "Redo"=>"M16,4 L21,9 16,14 M21,9 H9 Q3,9 3,15 Q3,20 9,20 H13",
            "Trash"=>"M3,6 H21 M9,6 V3 H15 V6 M5,6 L6,21 H18 L19,6 M10,10 V17 M14,10 V17",
            "Clone"=>"M4,5 H15 V16 H4Z M9,16 V20 H20 V9 H15",
            "Auto"=>"M10,4 L12,10 18,12 12,14 10,20 8,14 2,12 8,10Z M19,2 V8 M16,5 H22 M19,17 V21 M17,19 H21",
            "Preview"=>"M2,4 H22 V19 H2 Z M10,8 L16,12 10,16Z M9,22 H15",
            "Left"=>"M20,12 H4 M10,6 L4,12 10,18","Right"=>"M4,12 H20 M14,6 L20,12 14,18",
            "Plus"=>"M4,12 H20 M12,4 V20","Minus"=>"M4,12 H20",
            "Fit"=>"M3,9 V4 H9 M15,4 H21 V10 M21,14 V20 H15 M3,14 V20 H9",
            "Film"=>"M3,4 H21 V20 H3 Z M3,9 H21 M3,15 H21 M9,4 V9 M15,4 V9 M9,15 V20 M15,15 V20",
            "Snap"=>"M4,4 H9 V14 A3,3 0 0 0 15,14 V4 H20 V14 A8,8 0 0 1 4,14Z M4,9 H9 M15,9 H20",
            _=>"M4,12 H20"};
        var p=new System.Windows.Shapes.Path{Data=Geometry.Parse(d),Stroke=B(color),StrokeThickness=key is "Play" or "Pause"?1:1.7,
            StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
            Fill=key is "Play" or "Pause"?B(color):null};
        var svg=new Canvas{Width=24,Height=24};svg.Children.Add(p);
        return new Viewbox{Child=svg,Width=size,Height=size,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    }
    static Border VRule()=>Gap(new Border{Width=1,Height=18,Background=B("#373840"),VerticalAlignment=VerticalAlignment.Center},8,0,8);
    static Button IconButton(string symbol,string tip,Action run,int n=33){
        var b=Btn(Symbol(symbol,Light,18),run,tip,"#00000000",Light,n,n);b.Padding=new Thickness(0);return b;
    }
    static void LightChoices(params ComboBox[] list){
        DarkChoices(list);
        foreach(var box in list){box.Background=B("#FBFBFD");box.BorderBrush=B("#D5D6DA");box.Foreground=B("#292A2F");}
    }
    static Button SurfaceButton(string label,Action run,string tip,int width,bool main=false){
        var button=Btn(label,run,tip,main?Blue:"#FDFDFE",main?Light:PInk,width,31);
        button.FontWeight=FontWeights.Medium;button.FontSize=12.5;
        if(!main)button.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=3,Direction=270,ShadowDepth=1,Opacity=.15};
        return button;
    }
    static FrameworkElement TransportIcon(bool pause){
        var icon=Box(Symbol(pause?"Pause":"Play","#1C1D23",18),0,"#F1F1F5",24);
        icon.Width=icon.Height=34;return icon;
    }
    static Button HeaderIcon(string symbol,string tip,Action run,int n=32){
        var b=IconButton(symbol,tip,run,n);b.Content=Symbol(symbol,"#43454C",17);return b;
    }
    static Button CommandButton(string symbol,string text,Action run,bool main=false){
        bool light=symbol=="Import";
        string fg=light?PInk:Light;
        var button=Btn(Row(Symbol(symbol,fg,16),Gap(Txt(text,13,fg,true),7)),run,text,main?Blue:light?"#FCFCFD":Inner,fg,0,35);
        if(light)button.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=4,ShadowDepth=1,Opacity=.15};
        return button;
    }
    static void DockIn(DockPanel root,FrameworkElement item,Dock side){DockPanel.SetDock(item,side);root.Children.Add(item);}
    static Border Pane(UIElement content,string fill,Thickness line)=>new(){Child=content,BorderThickness=line,BorderBrush=B(RuleColor),Background=B(fill)};
    void BuildWorkspace(){
        WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=50,ResizeBorderThickness=new Thickness(6),
            GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(10),UseAeroCaptionButtons=false});
        StateChanged+=(_,_)=>surface.Margin=WindowState==WindowState.Maximized?new Thickness(7):new Thickness(0);
        var undoRow=Box(Row(undo,redo),1,"#E3E3E7",8);
        WindowChrome.SetIsHitTestVisibleInChrome(undoRow,true);
        var brandName=Txt("Winshot Studio",15,PInk,true);
        var brand=Row(Logo(29),Gap(brandName,9),Gap(undoRow,17));brand.HorizontalAlignment=HorizontalAlignment.Left;
        var header=new Grid{Margin=new Thickness(17,11,9,11)};
        var addVideo=CommandButton("Import",Tr("영상 추가"),Append);
        var saveRow=Box(Row(save,peek),1,"#E3E3E7",8);
        foreach(var part in new FrameworkElement[]{addVideo,Gap(saveRow,9,0,10),export})commands.Children.Add(part);
        var maximize=HeaderIcon("Max",Tr("최대화 · 이전 크기"),()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized,29);
        StateChanged+=(_,_)=>maximize.Content=Symbol(WindowState==WindowState.Maximized?"Restore":"Max",PInk,16);
        var sys=Row(HeaderIcon("Minus",Tr("최소화"),()=>WindowState=WindowState.Minimized,29),maximize,HeaderIcon("Close",Tr("창 닫기"),Close,29));
        var rightHeader=Row(commands,Gap(sys,8));rightHeader.HorizontalAlignment=HorizontalAlignment.Right;
        WindowChrome.SetIsHitTestVisibleInChrome(rightHeader,true);
        projectName.TextTrimming=TextTrimming.CharacterEllipsis;projectName.TextWrapping=TextWrapping.NoWrap;
        projectName.TextAlignment=autosaved.TextAlignment=TextAlignment.Center;
        var doc=Col(projectName,autosaved);doc.HorizontalAlignment=HorizontalAlignment.Center;doc.VerticalAlignment=VerticalAlignment.Center;
        header.Children.Add(doc);header.Children.Add(brand);header.Children.Add(rightHeader);
        var top=Pane(header,"#ECECEE",new Thickness(0,0,0,1));top.BorderBrush=B(Line);DockIn(workspace,top,Dock.Top);
        status.TextWrapping=TextWrapping.NoWrap;status.TextTrimming=TextTrimming.CharacterEllipsis;
        var settings=Row(mute,Gap(size,17),Gap(quality,6),Gap(codec,6));
        var foot=new DockPanel();
        DockIn(foot,settings,Dock.Right);
        DockIn(foot,Gap(new Border{Width=7,Height=7,CornerRadius=new CornerRadius(4),Background=B(Blue),VerticalAlignment=VerticalAlignment.Center},1,0,9),Dock.Left);
        foot.Children.Add(status);DockIn(workspace,Pane(Gap(foot,16,7,15,7),"#EFEFF1",new Thickness(0)),Dock.Bottom);
        DockIn(workspace,BuildTracks(),Dock.Bottom);
        rail.Width=68;rail.Margin=new Thickness(5,10,5,4);
        foreach(int n in Enumerable.Range(0,PanelNames.Length)){
            var b=Btn("",()=>SelectTool(n),PanelNames[n]+"   "+(n+1),Card,Light,64,57);
            panels.Add(b);rail.Children.Add(Gap(b,0,0,0,3));
        }
        DockIn(workspace,Pane(new ScrollViewer{Content=rail,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Width=80},Paper,new Thickness(0)),Dock.Left);
        var details=new DockPanel();editArea.Width=313;
        var reset=HeaderIcon("Undo",Tr("이 패널 초기화"),ResetPanel,26);
        var heading=Sides(Row(panelGlyph,Gap(inspector,9)),Row(Gap(Txt(Tr("초기화"),11,PSub),6),reset));heading.Margin=new Thickness(16,13,15,10);
        DockIn(details,Pane(heading,Paper,new Thickness(0)),Dock.Top);
        changes.Child=apply;changes.Margin=new Thickness(18,8,18,12);DockIn(details,changes,Dock.Bottom);
        body.Padding=new Thickness(4,2,2,12);
        details.Children.Add(body);editArea.Child=details;
        DockIn(workspace,editArea,Dock.Right);
        var area=new DockPanel{Margin=new Thickness(21,12,20,0)};
        var left=Row(Symbol("Preview",Gray,16),Gap(viewTitle,8),Gap(summary,15));
        var right=Row(IconButton("Minus",Tr("보기 축소"),()=>ScaleStage(.8),29),viewScale,IconButton("Plus",Tr("보기 확대"),()=>ScaleStage(1.25),29));
        viewScale.Click+=(_,_)=>ScaleStage(0);
        DockIn(area,Gap(Sides(left,right),0,0,0,9),Dock.Top);
        viewTitle.Foreground=B(Light);summary.FontSize=11.5;viewScale.Background=B(Inner);viewScale.Foreground=B(Light);viewScale.Effect=null;
        time.FontFamily=position.FontFamily=new FontFamily("Cascadia Mono,Consolas");time.Foreground=B(Gray);time.FontSize=12;
        var transport=new Grid{Height=58};
        var counter=Row(position,Gap(time,8));counter.HorizontalAlignment=HorizontalAlignment.Left;transport.Children.Add(counter);
        var controls=Row(IconButton("Prev",Tr("이전 프레임   ←"),()=>Step(-1)),Gap(play,10,0,10),IconButton("Next",Tr("다음 프레임   →"),()=>Step(1)));
        var shuttle=Box(controls,0,"#38383B",22);shuttle.VerticalAlignment=VerticalAlignment.Center;
        shuttle.HorizontalAlignment=HorizontalAlignment.Center;transport.Children.Add(shuttle);
        var toggle=CommandButton("Auto",Tr("자동 줌"),Suggest);toggle.HorizontalAlignment=HorizontalAlignment.Right;toggle.Background=B("#3C3C40");transport.Children.Add(toggle);
        DockIn(area,transport,Dock.Bottom);
        viewport.Background=B("#232325");
        viewport.SizeChanged+=(_,_)=>viewport.Clip=new RectangleGeometry(new Rect(0,0,viewport.ActualWidth,viewport.ActualHeight),10,10);
        var stage=Box(viewport,1,"#444447",11);area.Children.Add(stage);
        workspace.Children.Add(area);
        surface.SizeChanged+=(_,_)=>{
            var h=surface.ActualHeight;var width=surface.ActualWidth;
            bool slim=h<805;
            doc.MaxWidth=Max(90,Min(410,width-830));doc.Margin=width<1000?new Thickness(0,0,150,0):new Thickness(0);
            addVideo.Visibility=width<860?Visibility.Collapsed:Visibility.Visible;
            brandName.Visibility=width<790?Visibility.Collapsed:Visibility.Visible;
            editArea.Width=width<925?294:313;
            for(int i=0;i<panels.Count;i++)panels[i].Height=slim?44:Clamp((h-384)/8-3,46,65);
            rail.Margin=new Thickness(5,slim?4:10,5,4);
            compactTimeline=slim;
            time.Visibility=summary.Visibility=width<870?Visibility.Collapsed:Visibility.Visible;
            toggle.Visibility=width<870?Visibility.Collapsed:Visibility.Visible;
            if(width<1020){transport.Height=48;viewTitle.Text=Tr("보기");}else{transport.Height=58;viewTitle.Text=Tr("미리보기");}
            if(Has)Ruler();
            autosaved.Visibility=width<1100?Visibility.Collapsed:Visibility.Visible;
        };
        WireWindows();
    }
    void SelectTool(int n){
        if(tabIndex==n&&editArea.Visibility==Visibility.Visible){HideTools();return;}
        ShowPanel(n);
    }
    void HideTools(){
        editArea.Visibility=Visibility.Collapsed;
        foreach(var b in panels)b.Background=B(Paper);
        Note(Tr("도구를 누르면 설정이 다시 열립니다.   ·   Tab으로 패널 전환"));
    }
    void RailSelection(int which){
        editArea.Visibility=Visibility.Visible;
        for(int i=0;i<panels.Count;i++){
            bool active=i==which;string ink=active?"#065FAF":"#45464B";
            var text=Txt(PanelNames[i],11.5,ink,active);text.HorizontalAlignment=HorizontalAlignment.Center;
            panels[i].Content=Col(Symbol(PanelSymbols[i],ink,20),Gap(text,0,4));
            panels[i].Background=B(active?"#D7E9FF":"#00FFFFFF");
        }
        panelGlyph.Child=Symbol(PanelSymbols[which],PLink,19);
        inspector.Text=PanelNames[which];
        if(which==5)inspector.Text=Tr("줌 및 모션");
        if(which==6)inspector.Text=Tr("키스트로크");
        if(which==1)inspector.Text=Tr("자막 및 화면");
        changes.Visibility=changed?Visibility.Visible:Visibility.Collapsed;
    }
}
