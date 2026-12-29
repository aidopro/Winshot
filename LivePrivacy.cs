namespace Winshot;

// A preflight image and text live only in this dialog. The recorder receives
// normalized coordinates, and paints them before the preview, MP4 and relay.
internal sealed class PrivacyReview:Window {
    readonly BitmapSource picture;
    readonly Canvas masks=new(){ClipToBounds=true,Background=Brushes.Transparent,Cursor=Cursors.Cross};
    readonly TextBlock status=Txt("",12,"#3F577B",true),count=Txt("",13,Ink,true);
    readonly Button scan,apply;
    readonly StackPanel options;
    readonly string lang;
    readonly List<FrameBox> manual;
    readonly List<FrameBox> detected=[];
    readonly CheckBox face;
    readonly ComboBox layout=Identity.Picker();
    Point? down;
    bool working,closed;
    internal PrivateField Fields{get;private set;}
    internal bool Faces=>face.IsChecked==true;
    internal FrameBox[] Result=>manual.Concat(detected).Distinct().ToArray();
    internal PrivacyReview(BitmapSource sample,FrameBox[] prior,PrivateField fields,bool faces,string lang){
        picture=sample;manual=prior.ToList();this.lang=lang;Fields=fields;
        Title=Tr("Winshot  ·  고정 모자이크");FontFamily=Korean;Background=B("#F1F3F8");
        Width=Min(1070,SystemParameters.WorkArea.Width*.96);Height=Min(766,SystemParameters.WorkArea.Height*.94);
        MinWidth=Min(740,Width);MinHeight=Min(470,Height);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;UseLayoutRounding=true;
        var image=new Image{Source=sample,Stretch=Stretch.Fill,Width=sample.PixelWidth,Height=sample.PixelHeight};
        var layers=new Grid{Width=sample.PixelWidth,Height=sample.PixelHeight};layers.Children.Add(image);
        masks.Width=sample.PixelWidth;masks.Height=sample.PixelHeight;layers.Children.Add(masks);
        var outer=new Grid{Margin=new Thickness(16)};
        outer.ColumnDefinitions.Add(new());outer.ColumnDefinitions.Add(new(){Width=new GridLength(300)});
        var panel=new DockPanel{Margin=new Thickness(0,0,14,0)};
        void Add(DockPanel dock,FrameworkElement child,Dock side){DockPanel.SetDock(child,side);dock.Children.Add(child);}
        Add(panel,Gap(Txt(Tr("고정 모자이크"),21,Ink,true),3,1,0,6),Dock.Top);
        Add(panel,Gap(Txt(Tr("드래그하면 고정 모자이크가 추가됩니다. 누르면 지워집니다."),12,Muted),3,1,0,15),Dock.Top);
        Add(panel,Gap(status,3,10,0,3),Dock.Bottom);
        panel.Children.Add(Box(new Viewbox{Child=layers,Stretch=Stretch.Uniform},10,"#202126",12));outer.Children.Add(panel);
        face=new CheckBox{Content=Tr("얼굴도 찾기"),IsChecked=faces,VerticalContentAlignment=VerticalAlignment.Center,FontSize=13};
        var selected=PrivateData.Choices(fields,v=>Fields=v,252);
        scan=Btn(Tr("선택한 정보 찾기"),async()=>await Find(),Tr("이 PC에서 현재 화면의 개인정보를 찾습니다."),"#DFECFF","#0B5DC2",250);
        apply=Btn(Tr("적용"),()=>DialogResult=true,Tr("고정 모자이크를 녹화와 방송에 적용"),"#0B6CDA","#FFFFFF",133);
        var reset=Btn(Tr("모두 지우기"),()=>{detected.Clear();manual.Clear();Redraw();},Tr("이 창에 표시한 가림을 모두 제거합니다."),"#EEF1F6",Ink,96,28);
        var stats=new DockPanel();DockPanel.SetDock(reset,Dock.Right);stats.Children.Add(reset);stats.Children.Add(count);
        var note=Txt(Tr("고정 모자이크는 화면을 따라가지 않습니다. 스크롤할 때는 녹화 설정에서 실시간 자동 모자이크를 켜세요."),12,"#93501C");note.LineHeight=18;
        options=Col(Txt(Tr("신분증 서식"),12,Ink,true),Gap(layout,2,5,2,5),Gap(Txt(Identity.Guidance,11.5,Muted),2,0,2,10),selected,Gap(face,3,12),Gap(scan,2,14),Gap(stats,3,14,2,10),Box(note,10,"#FFF3DF",8),
            Gap(Row(Btn(Tr("취소"),Close,"",Lt,Ink,105),Gap(apply,10)),3,14));
        var side=Box(new ScrollViewer{Content=options,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled},15,"#FFFFFF",13);
        Grid.SetColumn(side,1);outer.Children.Add(side);Content=new Border{Background=Background,Child=outer};
        masks.MouseLeftButtonDown+=(_,e)=>{
            if(working)return;
            var pt=e.GetPosition(masks);
            var hit=Result.LastOrDefault(b=>b.Pixels(sample.PixelWidth,sample.PixelHeight).Contains((int)pt.X,(int)pt.Y));
            if(hit!=null){detected.Remove(hit);manual.Remove(hit);Redraw();return;}
            down=pt;masks.CaptureMouse();e.Handled=true;
        };
        masks.MouseMove+=(_,e)=>{if(down.HasValue&&masks.IsMouseCaptured)Redraw(DragBox(e.GetPosition(masks)));};
        masks.MouseLeftButtonUp+=(_,e)=>{
            if(!down.HasValue)return;
            var box=DragBox(e.GetPosition(masks));down=null;masks.ReleaseMouseCapture();
            if(box.Valid()&&box.Width*sample.PixelWidth>3&&box.Height*sample.PixelHeight>3)manual.Add(box);
            Redraw();
        };
        masks.LostMouseCapture+=(_,_)=>{down=null;Redraw();};
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};
        Closed+=(_,_)=>closed=true;
        status.Text=Tr("미리보기는 현재 한 장면입니다. 인식이 빠진 정보는 직접 가려 주세요.");
        Redraw();
    }
    FrameBox DragBox(Point end){
        var start=down!.Value;
        double a=Clamp(end.X,0,masks.Width),b=Clamp(end.Y,0,masks.Height);
        return new(Min(start.X,a)/masks.Width,Min(start.Y,b)/masks.Height,Abs(a-start.X)/masks.Width,Abs(b-start.Y)/masks.Height);
    }
    void Redraw(FrameBox? extra=null){
        masks.Children.Clear();
        count.Text=Trf("고정 가림  {0}곳",Result.Length);
        void Show(FrameBox b,bool draft){
            var cover=new Border{Width=b.Width*masks.Width,Height=b.Height*masks.Height,Background=draft?B("#773C9BEC"):
                new ImageBrush(Pixels.Filter(picture,Pixels.CropRect(picture,new Rect(b.X*picture.PixelWidth,b.Y*picture.PixelHeight,b.Width*picture.PixelWidth,b.Height*picture.PixelHeight)),14,false)){Stretch=Stretch.Fill},
                BorderBrush=B("#30BDFF"),BorderThickness=new Thickness(Max(1,picture.PixelWidth/850.0)),Cursor=Cursors.Hand};
            Canvas.SetLeft(cover,b.X*masks.Width);Canvas.SetTop(cover,b.Y*masks.Height);masks.Children.Add(cover);
        }
        foreach(var b in Result)Show(b,false);if(extra!=null)Show(extra,true);
    }
    internal async Task Find(){
        if(working)return;
        if(!Faces&&Fields==0){status.Text=Tr("얼굴이나 개인정보 항목을 하나 이상 선택하세요.");return;}
        working=true;options.IsEnabled=masks.IsEnabled=false;status.Text=Tr("현재 장면을 이 PC에서 분석하는 중…");
        try{
            bool faces=Faces;var format=(CardLayout)layout.SelectedIndex;
            var found=await Task.Run(()=>Privacy.Detect(picture,faces,Fields,lang,format));
            if(closed)return;
            if(found.Length==0){status.Text=Tr("찾은 항목이 없어 기존 가림을 유지했습니다. 누락된 곳은 직접 가려 주세요.");return;}
            detected.Clear();detected.AddRange(found.Select(b=>b.Area));Redraw();
            status.Text=Trf("자동 감지 {0}곳   ·   창을 움직이거나 스크롤하면 위치를 다시 확인하세요.",found.Length);
        }catch(Exception e){status.Text=Tr("인식 실패 · 직접 드래그로 가릴 수 있습니다. ")+e.Message;}
        finally{working=false;options.IsEnabled=masks.IsEnabled=true;}
    }
}

sealed partial class Recorder {
    async void SetShields(){
        if(stop!=null)return;
        var prior=hub.SuspendLive();
        try{
            Hide();await Task.Delay(260);
            if(!Desktop.Screens.Contains(region))throw new IOException(Tr("모니터 배치가 바뀌었습니다. 녹화 영역을 다시 고르세요."));
            var snap=Desktop.Capture(region);
            var review=new PrivacyReview(snap,fixedMasks,preFields,preFaces,hub.Lang){Topmost=true};
            if(review.ShowDialog()==true){
                preFields=review.Fields;preFaces=review.Faces;fixedMasks=review.Result;RefreshMasks();
                help.Text=fixedMasks.Length>0?Tr("고정 가림을 적용합니다. 창 이동이나 스크롤에 주의하세요."):Tr("고정 가림이 없습니다.");
            }
        }catch(Exception e){help.Text=Tr("미리보기를 가져올 수 없습니다. ")+e.Message;}
        finally{hub.ResumeLive(prior);if(hub.Recorder==this){Show();Activate();}}
    }
}
