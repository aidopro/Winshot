namespace Winshot;

sealed partial class Editor {
    internal async void Cutout(){
        if(reading||Doc.Region.IsEmpty)return;
        Commit();
        if(ScreenMode){Detach();app.Active?.Cutout();return;}
        var before=Doc.State;reading=true;tools.IsEnabled=commands.IsEnabled=false;
        try{
            var baseLayer=Doc.Extract();
            Tell(Tr("이 PC에서 AI가 피사체를 찾고 있습니다…"),true);
            var mask=await LocalOcr.Segment(baseLayer.Image);
            if(!IsVisible||before!=Doc.State)return;
            tipBox.Visibility=Visibility.Collapsed;
            var win=Dialog(Tr("AI 배경 제거"),800);
            var panel=new CutoutPanel(win,baseLayer.Image,mask);
            win.Content=panel;
            if(win.ShowDialog()!=true)return;
            Tell(Tr("원본 크기로 적용 중…"),true);
            var next=await panel.Finish();
            if(!IsVisible||before!=Doc.State)return;
            Doc.Set(baseLayer with{Image=next,Style=0,Original=null,Tone=default});
            selected=-1;ResetZoom();
            Tell(Tr("배경을 제거했습니다. 투명하게 보관하려면 PNG로 저장하세요."));
        }catch(Exception e){if(IsVisible){tipBox.Visibility=Visibility.Collapsed;Msg(Tr("배경을 제거하지 못했습니다.\n")+e.Message,this);}}
        finally{reading=false;tools.IsEnabled=commands.IsEnabled=true;}
    }
}

internal sealed class CutoutPanel:Border {
    readonly BitmapSource source,mask,working;
    readonly Image view;
    readonly byte[] painted=new byte[512*512];
    readonly Stack<byte[]> undo=new();
    readonly Slider edge=Slide(15,85,50),soft=Slide(3,100,78),radius=Slide(4,90,26);
    readonly Button erase,restore;
    readonly DispatcherTimer throttle=new(){Interval=TimeSpan.FromMilliseconds(40)};
    bool remove=true,original;
    Point? last;
    static Slider Slide(int min,int max,int value)=>new(){Minimum=min,Maximum=max,Value=value,TickFrequency=1,IsSnapToTickEnabled=true,Height=25,Width=148};
    static Brush Checker(){
        var group=new DrawingGroup();
        using(var dc=group.Open()){
            dc.DrawRectangle(B("#F7F9FD"),null,new(0,0,24,24));
            dc.DrawRectangle(B("#E1E6EF"),null,new(0,0,12,12));dc.DrawRectangle(B("#E1E6EF"),null,new(12,12,12,12));
        }
        return new DrawingBrush(group){Viewport=new Rect(0,0,24,24),ViewportUnits=BrushMappingMode.Absolute,TileMode=TileMode.Tile};
    }
    internal CutoutPanel(Window win,BitmapSource image,BitmapSource alpha){
        source=image;mask=alpha;Background=Brushes.White;Padding=new Thickness(17);
        int height=(int)Clamp(SystemParameters.WorkArea.Height-270,180,435);int width=(int)Max(230,Min(509,win.Width-275));
        double fit=Min((double)width/image.PixelWidth,(double)height/image.PixelHeight);
        var scale=Min(1,fit*1.6);
        working=scale<1?new TransformedBitmap(image,new ScaleTransform(scale,scale)):image;
        working.Freeze();
        view=new Image{Width=image.PixelWidth*fit,Height=image.PixelHeight*fit,Stretch=Stretch.Fill,Cursor=Cursors.Cross};
        var background=Box(view,0,"#F7F9FD",7);background.Width=width;background.Height=height;background.Background=Checker();
        var tools=Col();tools.Width=198;
        void AddSlider(string name,Slider s,int gap=10){
            var count=Txt("",12,Muted,true);count.Width=43;count.TextAlignment=TextAlignment.Right;
            void Update(){count.Text=s.Value.ToString("0")+(s==radius?" px":"%");}
            s.ValueChanged+=(_,_)=>{Update();if(s!=radius)Request();};Update();
            tools.Children.Add(Gap(Txt(name,13,Ink,true),0,gap,0,5));
            tools.Children.Add(Row(s,count));
        }
        tools.Children.Add(Txt(Tr("피사체 조정"),17,Ink,true));
        AddSlider(Tr("제거 강도"),edge,15);AddSlider(Tr("가장자리 부드럽게"),soft);
        tools.Children.Add(Gap(new Border{Height=1,Background=B("#E8ECF4")},0,12,0,13));
        tools.Children.Add(Txt(Tr("브러시"),14,Ink,true));
        erase=Btn(Tr("지우기"),()=>Mode(true),"",Accent,"#FFFFFF",94,32);
        restore=Btn(Tr("복원"),()=>Mode(false),"",Lt,Ink,94,32);
        tools.Children.Add(Gap(Row(erase,Gap(restore,8)),0,9));
        AddSlider(Tr("크기"),radius);
        tools.Children.Add(Gap(Row(Btn(Tr("한 단계 취소"),Undo,"Ctrl + Z",Lt,Ink,94,31),Gap(Btn(Tr("다시 시작"),()=>{
            if(painted.Any(b=>b!=0))Remember();
            Array.Clear(painted);edge.Value=50;soft.Value=78;Render();
        },"",Lt,Ink,94,31),8)),0,12));
        tools.Children.Add(Gap(Txt(Tr("사진 위를 드래그해 수정하세요.\nAI 처리는 이 PC에서 실행됩니다."),12,Muted),0,12));
        var compare=new CheckBox{Content=Tr("원본 보기"),VerticalContentAlignment=VerticalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        compare.Click+=(_,_)=>{original=compare.IsChecked==true;Render();};
        var swatch=Choice();
        ComboBox Choice(){
            var choice=new ComboBox{ItemsSource=new[]{Tr("투명 격자"),Tr("흰색"),Tr("검은색"),Tr("파란색")},SelectedIndex=0,Width=106,Height=30,VerticalContentAlignment=VerticalAlignment.Center};
            choice.SelectionChanged+=(_,_)=>background.Background=choice.SelectedIndex switch{1=>Brushes.White,2=>B("#111217"),3=>B("#3C75F7"),_=>Checker()};
            return choice;
        }
        var bar=new DockPanel();
        var finish=Row(Btn(Tr("취소"),win.Close),Gap(Btn(Tr("적용"),()=>win.DialogResult=true,"",Accent,"#FFFFFF",90),8));
        DockPanel.SetDock(finish,Dock.Right);bar.Children.Add(finish);bar.Children.Add(Row(Txt(Tr("미리보기"),13,Muted,true),Gap(swatch,9),Gap(compare,18)));
        var scroll=new ScrollViewer{Content=tools,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=height,Width=222};
        Child=Col(Row(background,Gap(scroll,12)),Gap(bar,0,15));
        view.MouseLeftButtonDown+=(_,e)=>{if(original)return;Remember();view.CaptureMouse();Paint(e.GetPosition(view));};
        view.MouseMove+=(_,e)=>{if(view.IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed)Paint(e.GetPosition(view));};
        view.MouseLeftButtonUp+=(_,_)=>{last=null;view.ReleaseMouseCapture();Render();};
        view.LostMouseCapture+=(_,_)=>last=null;
        win.PreviewKeyDown+=(_,e)=>{if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.Z){Undo();e.Handled=true;}};
        win.Closed+=(_,_)=>throttle.Stop();
        throttle.Tick+=(_,_)=>Render();Render();
    }
    void Remember(){if(undo.Count>=26){var latest=undo.Take(24).Reverse().ToArray();undo.Clear();foreach(var item in latest)undo.Push(item);}undo.Push((byte[])painted.Clone());}
    void Undo(){if(undo.TryPop(out var previous)){previous.CopyTo(painted,0);Render();}}
    void Mode(bool deleting){
        remove=deleting;erase.Background=B(deleting?Accent:Lt);
        restore.Background=B(deleting?Lt:Accent);erase.Foreground=B(deleting?"#FFFFFF":Ink);
        restore.Foreground=B(deleting?Ink:"#FFFFFF");
    }
    void Paint(Point p){
        var a=last??p;var v=p-a;int n=Max(1,(int)Ceiling(v.Length/(radius.Value*.25)));
        double sx=512/view.Width,sy=512/view.Height,rx=Max(1,radius.Value*sx/2),ry=Max(1,radius.Value*sy/2);
        for(int j=1;j<=n;j++){
            Point b=a+v*(j/(double)n);var x=b.X*sx;var y=b.Y*sy;
            for(int iy=Max(0,(int)(y-ry));iy<=Min(511,y+ry);iy++)for(int ix=Max(0,(int)(x-rx));ix<=Min(511,x+rx);ix++){
                double xx=(ix-x)/rx,yy=(iy-y)/ry;
                if(xx*xx+yy*yy<=1)painted[iy*512+ix]=(byte)(remove?1:2);
            }
        }
        last=p;Request();
    }
    void Request(){if(!throttle.IsEnabled)throttle.Start();}
    void Render(){
        throttle.Stop();
        view.Source=original?working:LocalOcr.ApplyMask(working,mask,edge.Value*.01,soft.Value*.01,painted);
    }
    internal Task<BitmapSource> Finish(){
        double limit=edge.Value*.01,width=soft.Value*.01;
        return Task.Run(()=>LocalOcr.ApplyMask(source,mask,limit,width,painted));
    }
}
