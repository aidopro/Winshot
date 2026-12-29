namespace Winshot;

internal static class UI {
    internal static FrameworkElement Logo(int size){
        var path=Path.Combine(AppContext.BaseDirectory,"Winshot.ico");
        if(!File.Exists(path))return Box(Glyph("Capture","#FFFFFF",size*.63),6,Accent,8);
        using var stream=File.OpenRead(path);
        var icons=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        var image=new Image{Source=icons.Frames.OrderBy(f=>Abs(f.PixelWidth-size*2)).First(),Width=size,Height=size};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        return image;
    }
    internal const string Dark="#202125",Slate="#303137",Accent="#2477F1",Lt="#F3F6FA",Ink="#172235",Muted="#64748B";
    internal static FontFamily Korean=>I18n.TypefaceFamily;
    internal static Color C(string color)=>(Color)ColorConverter.ConvertFromString(color);
    internal static SolidColorBrush B(string color)=>B(C(color));
    internal static SolidColorBrush B(Color c){var v=new SolidColorBrush(c);v.Freeze();return v;}
    internal static Pen Stroke(Brush b,double w=1) => new (b,w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
    internal static Typeface Face(bool bold=false)=>new(Korean,FontStyles.Normal,bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal);
    internal static FormattedText Letters(string text,double size,Brush brush,bool bold=false)=>
        new(text,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,Face(bold),size,brush,1);
    internal static TextBlock Txt(string label,double size=14,string color=Ink,bool bold=false)=>new(){
        Text=label,FontSize=size,FontFamily=Korean,Foreground=B(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
        VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
    internal static StackPanel Row(params UIElement[] items){var p=new StackPanel{Orientation=Orientation.Horizontal};foreach(var a in items)p.Children.Add(a);return p;}
    internal static StackPanel Col(params UIElement[] items){var p=new StackPanel();foreach(var a in items)p.Children.Add(a);return p;}
    internal static Border Box(UIElement child,double pad=0,string fill="#00FFFFFF",double radius=0)=>
        new(){Background=B(fill),Padding=new Thickness(pad),CornerRadius=new CornerRadius(radius),Child=child};
    internal static T Gap<T>(T e,double l,double t=0,double r=0,double b=0) where T:FrameworkElement {e.Margin=new Thickness(l,t,r,b);return e;}
    private static ControlTemplate? template;
    static ControlTemplate? darkChoice;
    internal static void DarkChoices(params ComboBox[] controls){
        darkChoice??=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ComboBox">
          <Grid>
            <Border x:Name="shell" BorderThickness="1" CornerRadius="6" BorderBrush="{TemplateBinding BorderBrush}" Background="{TemplateBinding Background}">
              <Grid Margin="8,0">
                <ContentPresenter Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}" VerticalAlignment="Center" Margin="0,0,10,0"/>
                <Path HorizontalAlignment="Right" VerticalAlignment="Center" Stroke="{TemplateBinding Foreground}" StrokeThickness="1.3" Data="M 0 0 L 4 4 L 8 0"/>
              </Grid>
            </Border>
            <ToggleButton Focusable="False" ClickMode="Press" IsChecked="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}">
              <ToggleButton.Template><ControlTemplate TargetType="ToggleButton"><Border Background="Transparent"/></ControlTemplate></ToggleButton.Template>
            </ToggleButton>
            <Popup x:Name="PART_Popup" Placement="Bottom" IsOpen="{TemplateBinding IsDropDownOpen}" AllowsTransparency="True" Focusable="False">
              <Border MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}" Background="#F4F7FC" BorderBrush="#8393A8" BorderThickness="1" Padding="3" CornerRadius="5">
                <ScrollViewer MaxHeight="240" CanContentScroll="True"><ItemsPresenter KeyboardNavigation.DirectionalNavigation="Contained"/></ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="shell" Property="BorderBrush" Value="#78A5FF"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="shell" Property="Opacity" Value="0.48"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
        foreach(var box in controls){
            box.Template=darkChoice;box.Foreground=B("#F0F4FB");box.Background=B("#272E3C");box.BorderBrush=B("#424C62");
            var items=new Style(typeof(ComboBoxItem));
            items.Setters.Add(new Setter(Control.ForegroundProperty,B("#112541")));
            items.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(6,5,6,5)));
            box.ItemContainerStyle=items;
        }
    }
    internal static Button Btn(object label,Action handler,string tip="",string fill=Lt,string color=Ink,double w=0,double h=36){
        template??=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Grid><Border x:Name="bg" CornerRadius="7" Background="{TemplateBinding Background}" Padding="{TemplateBinding Padding}">
           <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center" /></Border>
           <Border x:Name="state" IsHitTestVisible="False" CornerRadius="7" /></Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="state" Property="Background" Value="#283E90FF"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="state" Property="BorderBrush" Value="#609CF8"/><Setter TargetName="state" Property="BorderThickness" Value="1"/></Trigger>
            <Trigger Property="IsPressed" Value="True"><Setter TargetName="state" Property="Background" Value="#442876F0"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="bg" Property="Opacity" Value="0.37"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
        var btn=new Button { Content=label,Background=B(fill),Foreground=B(color),FontSize=13,FontWeight=FontWeights.SemiBold,
            FontFamily=Korean,Cursor=Cursors.Hand,Height=h,Padding=new Thickness(w>0?2:12,0,w>0?2:12,0),Template=template };
        if(w>0)btn.Width=w;
        if(!string.IsNullOrEmpty(tip)){
            btn.ToolTip=tip; ToolTipService.SetInitialShowDelay(btn,180);
            System.Windows.Automation.AutomationProperties.SetName(btn,tip);
        }
        btn.Click+=(_,_)=>handler();return btn;
    }
    internal static void Msg(string msg, Window? owner=null){
        if(owner?.IsVisible==true)MessageBox.Show(owner,msg,"Winshot",MessageBoxButton.OK,MessageBoxImage.Information);
        else MessageBox.Show(msg,"Winshot",MessageBoxButton.OK,MessageBoxImage.Information);
    }
    internal static MenuItem Menu(string label,Action handler,bool active=false){
        var m=new MenuItem{Header=label,IsChecked=active,Padding=new Thickness(8,5,14,5),FontFamily=Korean,FontSize=13};
        m.Click+=(_,_)=>handler();return m;
    }
    internal static void Pop(FrameworkElement anchor,params MenuItem[] items){
        var cm=new ContextMenu{PlacementTarget=anchor,Placement=PlacementMode.Bottom};
        foreach(var m in items)cm.Items.Add(m);cm.IsOpen=true;
    }
    internal static UIElement Glyph(string key,string color="#FFFFFF",double size=20) {
        var path=key switch {
            "Select"=>"M5,3 L6,20 11,15 15,22 18,20 14,13 21,12 Z",
            "Pen"=>"M2,18 C4,12 7,4 10,5 C15,7 4,19 8,19 C11,20 14,10 16,12 S16,24 22,16",
            "Line"=>"M4,20 L20,4",
            "Arrow"=>"M4,20 L19,5 M8,5 L19,5 19,16",
            "Rectangle"=>"M5,4 H19 Q21,4 21,6 V18 Q21,20 19,20 H5 Q3,20 3,18 V6 Q3,4 5,4Z",
            "Ellipse"=>"M2,12 A10,8 0 1 1 22,12 A10,8 0 1 1 2,12Z",
            "Marker"=>"M4,16 L16,4 21,9 9,21 4,16 M13,7 L18,12 M3,18 L6,21 M2,22 H19",
            "Number"=>"M2,12 A10,10 0 1 1 22,12 A10,10 0 1 1 2,12 M10,9 L12.5,7 V17 M10,17 H15",
            "Mosaic"=>"M3,3 H21 V21 H3Z M9,3 V21 M15,3 V21 M3,9 H21 M3,15 H21",
            "Blur"=>"M3,13 Q4,9 12,2 Q20,10 20,14 A8.5,8.5 0 1 1 3,13 M7,14 Q7,17 10,18",
            "Mask"=>"M6,10 V8 A6,6 0 0 1 18,8 V10 M4,10 H20 V21 H4Z M12,14 V17",
            "Spot"=>"M12,2 A10,10 0 1 1 11.99,2 M7,12 A5,5 0 1 0 17,12 A5,5 0 1 0 7,12",
            "Loupe"=>"M16,16 L22,22 M2,10 A8,8 0 1 1 18,10 A8,8 0 1 1 2,10 M6,10 H14 M10,6 V14",
            "Pick"=>"M4,17 L15,6 18,9 7,20 3,21 Z M12,5 L19,12 M16,7 L20,3 22,5 18,9",
            "Measure"=>"M2,7 H22 V17 H2Z M6,7 V12 M10,7 V10 M14,7 V12 M18,7 V10",
            "Undo"=>"M9,4 L3,10 9,16 M4,10 H15 Q21,10 21,16 Q21,21 15,21 H11",
            "Redo"=>"M15,4 L21,10 15,16 M20,10 H9 Q3,10 3,16 Q3,21 9,21 H13",
            "Copy"=>"M8,9 H20 V22 H8Z M4,16 H2 V2 H14 V5",
            "Save"=>"M12,2 V15 M7,10 L12,15 17,10 M3,14 V21 H21 V14",
            "Open"=>"M2,18 V4 H9 L11,7 H21 V10 M2,20 L6,10 H23 L19,20 Z",
            "Pin"=>"M6,3 H18 M8,3 V10 L4,14 H20 L16,10 V3 M12,14 V22",
            "Close"=>"M5,5 L19,19 M5,19 L19,5",
            "Move"=>"M12,2 V22 M2,12 H22 M9,5 L12,2 15,5 M9,19 L12,22 15,19 M5,9 L2,12 5,15 M19,9 L22,12 19,15",
            "Capture"=>"M3,9 V3 H9 M15,3 H21 V9 M21,15 V21 H15 M3,15 V21 H9 M8,12 A4,4 0 1 1 16,12 A4,4 0 1 1 8,12",
            "OCR"=>"M3,8 V3 H8 M16,3 H21 V8 M21,16 V21 H16 M3,16 V21 H8 M8,8 H16 M12,8 V16 M10,16 H14",
            "Edit"=>"M12,4 H4 V20 H20 V12 M10,11 L19,2 22,5 13,14 9,15Z",
            "Scroll"=>"M5,5 V2 H19 V5 M5,19 V22 H19 V19 M12,6 V18 M8,14 L12,18 16,14",
            "Video"=>"M2,6 H15 V19 H2Z M15,10 L22,6 V19 L15,15",
            "Frame"=>"M11,3 L13,9 20,11 13,13 11,20 9,13 2,11 9,9 Z M19,2 V6 M17,4 H21 M19,17 V21 M17,19 H21",
            "Options"=>"M2,6 H9 M13,6 H22 M2,17 H13 M17,17 H22 M9,3 H13 V9 H9Z M13,14 H17 V20 H13Z",
            "Full"=>"M2,4 H22 V17 H2Z M8,21 H16 M12,17 V21",
            "History"=>"M3,5 V11 H9 M3,11 A9,9 0 1 1 5,18 M12,7 V12 L16,15",
            "Window"=>"M2,4 H22 V20 H2Z M2,9 H22 M5,6.5 H6",
            "Cutout"=>"M3,10 V4 H9 M3,14 V20 H9 M21,14 V20 H16 M6,17 L12,9 16,14 M17,2 L18.5,6.5 23,8 18.5,9.5 17,14 15.5,9.5 11,8 15.5,6.5Z",
            "Studio"=>"M3,3 H21 V21 H3Z M3,8 H21 M3,16 H21 M8,3 V8 M16,3 V8 M8,16 V21 M16,16 V21",
            "Stamp"=>"M2,12 A10,10 0 1 1 22,12 A10,10 0 1 1 2,12 M8,9 H8.5 M15,9 H15.5 M7,14 Q12,20 17,14",
            "Flip"=>"M3,12 H21 M6,8 L2,12 6,16 M18,8 L22,12 18,16",
            _=>""};
        if(path=="")return Txt(key=="Text"?"Aa":key,15,color,true);
        var surface=new Canvas{Width=24,Height=24};
        surface.Children.Add(new System.Windows.Shapes.Path {Data=Geometry.Parse(path),Stroke=B(color),StrokeThickness=1.9,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
        return new Viewbox{Child=surface,Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
    }
    internal static void Drag(Window window,FrameworkElement header){
        header.MouseLeftButtonDown+=(_,e)=>{if(e.ButtonState==MouseButtonState.Pressed)window.DragMove();};
    }
}
