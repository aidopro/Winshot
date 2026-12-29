namespace Winshot;

sealed partial class Editor {
    public void Export(int op){
        if(reading||Doc.Region.IsEmpty)return; Commit();
        try{
            var snapshot=Doc.Output();
            if(op==1){if(!Pixels.SaveAs(this,snapshot))return;}
            else if(op==2){var pin=new Pin(app,snapshot);pin.Show();}
            else Pixels.Copy(snapshot);
            var state=Doc.State.Redacted?new Snapshot(snapshot,Pixels.Extent(snapshot),[]):Doc.Extract();
            app.Remember(state);if(ScreenMode)app.Last=Doc.Region;
            if(ScreenMode){Redirect=true;Close();app.Preview(state,snapshot,op);}
            else Tell(op switch{1=>Tr("파일을 저장했습니다."),2=>Tr("다른 창 위에 고정했습니다."),_=>Tr("클립보드에 복사했습니다.")});
        }catch(Exception e){Msg(e.Message,this);}
    }
    void Detach(){
        var cropped=Doc.Extract();
        Redirect=true;Close();app.ShowEditor(new Document(cropped));
    }
    void Paste(){if(Clipboard.GetImage() is BitmapSource b)Place(Pixels.From(Pixels.Read(b),b.PixelWidth,b.PixelHeight));else Tell(Tr("클립보드에 이미지가 없습니다."));}
    void Insert(){
        var dlg=new Microsoft.Win32.OpenFileDialog{Filter=Tr("그림 파일|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tiff;*.webp")};
        if(dlg.ShowDialog(this)==true)Place(Pixels.Load(dlg.FileName));
    }
    void Ratio(int w,int h){
        var r=Doc.Region;var n=Floor(Min(r.Width/w,r.Height/h));
        if(n<1){Tell(Tr("이 비율을 적용하려면 선택을 더 크게 하세요."));return;}
        var next=new Rect(Floor(r.X+(r.Width-n*w)/2),Floor(r.Y+(r.Height-n*h)/2),n*w,n*h);
        Doc.Set(Doc.State with{Region=next});selected=-1;Refresh();
    }
    async void AddCapture(){
        if(ScreenMode||reading)return;
        reading=true;Hide();
        try{
            await Task.Delay(240);
            var bounds=Desktop.Screens;var image=Desktop.Capture(bounds);
            var picker=new Editor(app,new Document(image),bounds,Desktop.Windows(bounds),CaptureKind.Add);
            app.Active=picker;picker.ShowDialog();
            if(picker.Added!=null)Place(picker.Added);
        }catch(Exception ex){Msg(ex.Message);}
        finally{app.Active=this;reading=false;Show();Activate();layer.Focus();Refresh();}
    }
    void Place(BitmapSource b){
        if(Doc.Region.IsEmpty)return;Pixels.Check(b.PixelWidth,b.PixelHeight);
        var r=Doc.Region;double scale=Min(1,Min(r.Width*.75/b.PixelWidth,r.Height*.75/b.PixelHeight));
        var size=new Size(b.PixelWidth*scale,b.PixelHeight*scale);
        Point pos=new(r.X+(r.Width-size.Width)/2,r.Y+(r.Height-size.Height)/2);
        Doc.Add(new Mark(Tool.Picture,pos,new Point(pos.X+size.Width,pos.Y+size.Height),Colors.White,1,Picture:b));
        Choose(Tool.Select);selected=Doc.Marks.Length-1;Refresh();
    }
    new void Effect(int op){
        if(ScreenMode){var copy=Doc.Extract();Redirect=true;Close();app.ShowEditor(new Document(copy));app.Active?.Effect(op);return;}
        var b=Doc.Output(false);
        var next=op<=3?Pixels.Adjust(b,op):new TransformedBitmap(b,op==4?new ScaleTransform(-1,1):op==6?new ScaleTransform(1,-1):new RotateTransform(90));
        next.Freeze();Doc.Set(Doc.State with {Image=next,Region=Pixels.Extent(next),Marks=[],Original=null,Tone=default});selected=-1;ResetZoom();
        Tell(Tr("보이는 주석을 합쳐 효과를 적용했습니다. Ctrl + Z로 되돌릴 수 있습니다."));
    }
    void Decorate(){
        if(reading)return;var current=Doc.Output(false);int style=Doc.State.Style,pad=Doc.State.Margin;
        var win=Dialog(Tr("배경 꾸미기"),626);
        var previewImage=new Image{Height=Clamp(SystemParameters.WorkArea.Height-440,130,282),Stretch=Stretch.Uniform};
        var swatches=new WrapPanel();var controls=new List<Button>();
        var backdrop=Doc.State.Backdrop;
        var slider=new Slider{Minimum=0,Maximum=320,Value=pad,TickFrequency=2,IsSnapToTickEnabled=true,Width=181,VerticalAlignment=VerticalAlignment.Center};
        var radius=new Slider{Minimum=0,Maximum=48,Value=Doc.State.Corner,TickFrequency=2,IsSnapToTickEnabled=true,Width=166,VerticalAlignment=VerticalAlignment.Center};
        var shadow=new CheckBox{Content=Tr("그림자"),IsChecked=Doc.State.Shadow};
        var title=new CheckBox{Content=Tr("창 제목 표시줄"),IsChecked=Doc.State.Titlebar};
        var lbl=Txt("",13);
        var small=current;
        if(current.PixelWidth>960||current.PixelHeight>640){var ratio=Min(960.0/current.PixelWidth,640.0/current.PixelHeight);small=new TransformedBitmap(current,new ScaleTransform(ratio,ratio));small.Freeze();}
        void RefreshStyle(){
            lbl.Text=(backdrop==null?Tr(Pixels.Styles[style].name):Tr("사용자 이미지"))+"   "+(style==0?"":Trf("여백 {0} px  ·  모서리 {1} px",pad,(int)radius.Value));
            double k=(double)small.PixelWidth/current.PixelWidth;
            previewImage.Source=Pixels.Frame(small,style,(int)Round(pad*k),(int)radius.Value,shadow.IsChecked==true,title.IsChecked==true,k,backdrop);
            for(int i=0;i<controls.Count;i++)controls[i].Background=B(style==i&&backdrop==null?Accent:Lt);
        }
        for(int i=0;i<Pixels.Styles.Length;i++){
            int pick=i;var row=Box(new Border{Width=44,Height=23},0,Lt,4);
            if(i!=0)row.Background=Pixels.Background(i);else row.Child=Txt(Tr("없음"),12,Muted,true);
            var button=Btn(row,()=>{style=pick;backdrop=null;RefreshStyle();},Tr(Pixels.Styles[i].name),Lt,Ink,52,31);
            if(i>0)swatches.Children.Add(Gap(button,0,0,5,4));
            controls.Add(button);
        }
        var custom=Btn(Tr("배경 이미지…"),()=>{
            var dlg=new Microsoft.Win32.OpenFileDialog{Filter=Tr("배경 이미지|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff")};
            if(dlg.ShowDialog(win)!=true)return;
            try{backdrop=Pixels.Load(dlg.FileName);style=1;RefreshStyle();}catch(Exception e){Msg(e.Message,win);}
        });
        slider.ValueChanged+=(_,_)=>{pad=(int)slider.Value;if(style==0)style=1;RefreshStyle();};
        radius.ValueChanged+=(_,_)=>RefreshStyle();shadow.Click+=(_,_)=>RefreshStyle();title.Click+=(_,_)=>RefreshStyle();
        var apply=Btn(Tr("적용"),()=>{Doc.Set(Doc.State with {Style=style,Margin=pad,Corner=(int)radius.Value,Shadow=shadow.IsChecked==true,Titlebar=title.IsChecked==true,Backdrop=backdrop});win.DialogResult=true;},"",Accent,"#FFFFFF",88);
        var bar=Row(Txt(Tr("여백"),13,Ink,true),Gap(slider,12,0,20),Txt(Tr("모서리"),13,Ink,true),Gap(radius,12));
        var last=new DockPanel();
        var actionRow=Row(Btn(Tr("취소"),()=>win.Close()),Gap(apply,8));DockPanel.SetDock(actionRow,Dock.Right);
        last.Children.Add(actionRow);last.Children.Add(lbl);
        title.VerticalAlignment=shadow.VerticalAlignment=VerticalAlignment.Center;
        win.Content=Box(Col(Box(previewImage,6,"#E9EEF6",8),Gap(swatches,0,12,0,8),bar,Gap(Row(controls[0],Gap(custom,10),Gap(shadow,20),Gap(title,20)),0,12),Gap(last,0,10)),14,"#FFFFFF");
        RefreshStyle();if(win.ShowDialog()==true)Tell(style==0?Tr("배경을 제거했습니다."):Tr("복사, 저장, 고정할 때 배경이 함께 적용됩니다."));
    }
    Window Dialog(string name,double width){
        var dlg=new Window{Title="Winshot  ·  "+name,Width=Min(SystemParameters.WorkArea.Width*.95,width),Owner=this,
            SizeToContent=SizeToContent.Height,WindowStartupLocation=ScreenMode?WindowStartupLocation.Manual:WindowStartupLocation.CenterOwner,
            ResizeMode=ResizeMode.NoResize,FontFamily=Korean,Background=Brushes.White,ShowInTaskbar=false};
        // Center over the selection's monitor instead of straddling the virtual desktop.
        if(ScreenMode)dlg.Loaded+=(_,_)=>{
            var safe=SafeArea();
            var p=root.PointToScreen(new Point(safe.X+safe.Width/2,safe.Y+safe.Height/2));
            var dpi=VisualTreeHelper.GetDpi(dlg);
            Desktop.SetWindowPos(new WindowInteropHelper(dlg).Handle,0,
                (int)(p.X-dlg.ActualWidth*dpi.DpiScaleX*.5),(int)(p.Y-dlg.ActualHeight*dpi.DpiScaleY*.5),0,0,0x0005);
        };
        dlg.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;dlg.Close();}};
        return dlg;
    }
    void Dimensions(){
        var win=Dialog(Tr("영역 크기"),350);var x=new TextBox{Width=75,Text=Doc.Region.Width.ToString(),Padding=new Thickness(6)};var y=new TextBox{Width=75,Text=Doc.Region.Height.ToString(),Padding=new Thickness(6)};
        var btn=Btn(Tr("적용"),()=>{
            if(!int.TryParse(x.Text,out int w)||!int.TryParse(y.Text,out int h)||w<2||h<2||w>Doc.Image.PixelWidth||h>Doc.Image.PixelHeight){Msg(Tr("이미지 안에 들어가는 크기를 픽셀로 입력하세요."),win);return;}
            Doc.Set(Doc.State with{Region=new Rect(Min(Doc.Region.X,Doc.Image.PixelWidth-w),Min(Doc.Region.Y,Doc.Image.PixelHeight-h),w,h)});Refresh();win.Close();
        },"",Accent,"#FFFFFF",66);btn.IsDefault=true;
        win.Content=Box(Row(x,Gap(Txt("×"),8,0,8),y,Gap(Txt("px"),6,0,16),btn),20,"#FFFFFF");win.ShowDialog();
    }
    internal static Uri TranslationPage(string text,string language){
        if(!Regex.IsMatch(language,@"^[A-Za-z-]{2,9}$"))throw new ArgumentException(Tr("올바른 번역 언어를 선택하세요."));
        return new Uri("https://translate.google.com/?sl=auto&tl="+language+"&text="+Uri.EscapeDataString(text)+"&op=translate");
    }
    async void Recognize(bool mask){
        if(mask){ChoosePrivate(true);return;}
        if(reading||Doc.Region.IsEmpty)return;
        reading=true;tools.IsEnabled=commands.IsEnabled=false;string lang=app.Lang;
        try{
            var b=Doc.Output(false);var state=Doc.State;
            Tell(Tr("Windows에서 글자를 읽는 중…"),true);
            var r=await LocalOcr.Run(b,lang);if(!IsVisible||Doc.State!=state)return;
            tipBox.Visibility=Visibility.Collapsed;

            var win=Dialog(Tr("텍스트 추출"),560);
            var source=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontFamily=Korean,FontSize=16,Height=235,
                Padding=new Thickness(11),BorderBrush=B("#CAD4E3"),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Text=r.Text};
            var status=Txt("",13,Muted);
            var language=new ComboBox{Width=130,Height=32,VerticalContentAlignment=VerticalAlignment.Center};
            string[] tags=["","ko","en-US","ja","zh-Hans-CN"];
            language.ItemsSource=new[]{Tr("Windows 기본"),Tr("한국어"),"English","日本語","简体中文"};language.SelectedIndex=Max(0,Array.IndexOf(tags,lang));
            void Info(Scan s){status.Text=s.Text.Length==0?Tr("글자를 찾지 못했습니다. 언어를 바꿔 보세요."):Trf("{0}  ·  {1}줄  ·  {2}자",s.Language,s.Lines.Count,s.Text.Length);source.Text=s.Text;}
            Info(r);
            var copy=Btn(Tr("텍스트 복사"),()=>{if(!string.IsNullOrWhiteSpace(source.Text)){Clipboard.SetText(source.Text);win.DialogResult=true;}},"",Accent,"#FFFFFF");
            language.SelectionChanged+=async(_,_)=>{
                language.IsEnabled=copy.IsEnabled=false;status.Text=Tr("인식하는 중…");
                try{var k=tags[language.SelectedIndex];Info(await LocalOcr.Run(b,k));app.Lang=k;}
                catch(Exception ex){status.Text=ex.Message;source.Text="";}
                finally{language.IsEnabled=copy.IsEnabled=true;}
            };
            var targets=new (string tag,string name)[]{("ko",Tr("한국어")),("en",Tr("영어")),("ja",Tr("일본어")),("zh-CN",Tr("중국어 간체")),("zh-TW",Tr("중국어 번체")),
                ("vi",Tr("베트남어")),("th",Tr("태국어")),("id",Tr("인도네시아어")),("ms",Tr("말레이어")),("fil",Tr("필리핀어")),("fr",Tr("프랑스어")),("es",Tr("스페인어")),
                ("de",Tr("독일어")),("ru",Tr("러시아어")),("it",Tr("이탈리아어")),("pt",Tr("포르투갈어")),("nl",Tr("네덜란드어")),("ar",Tr("아랍어")),("hi",Tr("힌디어")),
                ("mn",Tr("몽골어")),("tr",Tr("튀르키예어")),("uz",Tr("우즈베크어")),("kk",Tr("카자흐어")),("pl",Tr("폴란드어")),("sv",Tr("스웨덴어")),("no",Tr("노르웨이어")),
                ("da",Tr("덴마크어")),("fi",Tr("핀란드어")),("uk",Tr("우크라이나어")),("el",Tr("그리스어")),("cs",Tr("체코어")),("hu",Tr("헝가리어"))};
            var translate=Btn(Tr("웹 번역  ↗"),()=>{
                string text=(source.SelectionLength>0?source.SelectedText:source.Text).Trim();
                if(!language.IsEnabled||text.Length==0)return;
                void OpenTranslation(string tag,string label){
                    if(text.Length>2000){Msg(Tr("번역할 부분을 선택해 다시 시도하세요. 한 번에 2,000자까지 가능합니다."),win);return;}
                    var page=TranslationPage(text,tag);
                    bool paste=page.AbsoluteUri.Length>1950;
                    var note=paste?Tr("글이 길어 클립보드에 복사하고 빈 Google 번역 페이지를 엽니다. 확인한 뒤 직접 붙여넣으세요."):
                        Tr("아래 글을 Google 번역으로 보냅니다. 글이 브라우저 방문 기록에 남을 수 있습니다. 민감한 내용은 먼저 지워 주세요.");
                    string brief=text.Length>230?text[..230]+"…":text;
                    if(MessageBox.Show(win,Trf("{0}로 번역  ·  {1}자\n\n{2}\n\n{3}\n\n계속할까요?",label,text.Length,note,brief),
                        Tr("Winshot  ·  웹 번역 확인"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    if(paste){Clipboard.SetText(text);page=TranslationPage("",tag);}
                    Process.Start(new ProcessStartInfo(page.AbsoluteUri){UseShellExecute=true});
                    if(ScreenMode&&kind==CaptureKind.OCR){win.DialogResult=true;return;}
                    win.Close();
                    if(ScreenMode){ShowInTaskbar=true;WindowState=WindowState.Minimized;}
                }
                Pop(source,targets.Select(t=>Menu(t.name,()=>OpenTranslation(t.tag,t.name))).ToArray());
            },Tr("선택한 글 또는 전체 글을 Google 번역으로 열기"));
            var buttons=Row(translate,Gap(Btn(Tr("닫기"),()=>win.Close()),9),Gap(copy,9));buttons.HorizontalAlignment=HorizontalAlignment.Right;
            win.Content=Box(Col(Row(language,Gap(status,14)),Gap(source,0,14,0,13),buttons),20,"#FFFFFF");
            if(win.ShowDialog()==true){if(ScreenMode&&kind==CaptureKind.OCR){Redirect=true;Close();}else Tell(Tr("텍스트를 복사했습니다."));}
        }catch(Exception ex){if(IsVisible){tipBox.Visibility=Visibility.Collapsed;Msg(ex.Message,this);}}
        finally{reading=false;tools.IsEnabled=commands.IsEnabled=true;}
    }
    DRect LiveArea()=>new(desktop.X+(int)Doc.Region.X,desktop.Y+(int)Doc.Region.Y,(int)Doc.Region.Width,(int)Doc.Region.Height);
    void Scroll(){
        if(!ScreenMode)return;
        if(Doc.Region.Width<80||Doc.Region.Height<120){Tell(Tr("스크롤 영역을 80 × 120 px 이상으로 선택하세요."));return;}
        if(Doc.Marks.Length!=0){Tell(Tr("스크롤을 먼저 완료한 뒤 주석을 추가해 주세요."));return;}
        var rect=LiveArea();app.Last=Doc.Region;
        var w=new ScrollWindow(app,rect);Redirect=true;Close();app.Joining=w;w.Show();
    }
    void Record(){
        if(!ScreenMode)return;
        if(Doc.Region.Width<32||Doc.Region.Height<32){Tell(Tr("녹화 영역을 32 × 32 px 이상으로 선택하세요."));return;}
        if(Doc.Marks.Length!=0){Tell(Tr("표시한 주석은 녹화에 포함되지 않습니다. 주석을 지우고 시작하세요."));return;}
        var rect=LiveArea();app.Last=Doc.Region;
        if(!Media.Available){Msg(Media.Missing,this);return;}
        var w=new Recorder(app,rect);Redirect=true;Close();app.Recorder=w;w.Show();
    }
}
sealed class Pin : Window {
    readonly BitmapSource shot;
    double scale;
    internal Pin(Hub hub,BitmapSource bitmap){
        shot=bitmap;Title=Tr("Winshot  ·  화면 고정");WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;ShowInTaskbar=false;Topmost=true;
        var view=new Image{Source=shot,Stretch=Stretch.Uniform};
        var panel=new Grid();panel.Children.Add(view);
        var exit=Btn(Glyph("Close","#FFFFFF",15),Close,Tr("고정 해제  Esc"),Dark,"#FFFFFF",27,27);
        exit.HorizontalAlignment=HorizontalAlignment.Right;exit.VerticalAlignment=VerticalAlignment.Top;
        exit.Visibility=Visibility.Hidden;panel.Children.Add(Gap(exit,0,5,5));MouseEnter+=(_,_)=>exit.Visibility=Visibility.Visible;MouseLeave+=(_,_)=>exit.Visibility=Visibility.Hidden;
        Content=new Border{BorderBrush=B(Accent),BorderThickness=new Thickness(1),Child=panel,Background=Brushes.White};
        void Zoom(double n){scale=Clamp(n,.025,5);Width=Max(40,bitmap.PixelWidth*scale+2);Height=Max(30,bitmap.PixelHeight*scale+2);}
        Zoom(Min(1,Min(.75*SystemParameters.WorkArea.Width/shot.PixelWidth,.75*SystemParameters.WorkArea.Height/shot.PixelHeight)));
        void Edit(){if(hub.Active==null&&hub.Recorder==null&&hub.Joining==null)hub.ShowEditor(new Document(shot,true));else hub.Bring();}
        view.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2)Edit();else if(e.ButtonState==MouseButtonState.Pressed)DragMove();};
        MouseWheel+=(_,e)=>{if(Keyboard.Modifiers==ModifierKeys.Control)Opacity=Clamp(Opacity+Sign(e.Delta)*.1,.25,1);else Zoom(scale*(e.Delta>0?1.1:1/1.1));};
        var menu=new ContextMenu();
        foreach(var m in new[]{Menu(Tr("복사   Ctrl + C"),()=>Pixels.Copy(shot)),Menu(Tr("저장   Ctrl + S"),()=>Pixels.SaveAs(this,shot)),Menu(Tr("편집기 열기"),Edit),
            Menu(Tr("크기 초기화"),()=>Zoom(1)),Menu(Tr("투명도 초기화"),()=>Opacity=1),Menu(Tr("고정 해제   Esc"),Close)})menu.Items.Add(m);ContextMenu=menu;
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape)Close();if(Keyboard.Modifiers==ModifierKeys.Control){if(e.Key==Key.C)Pixels.Copy(shot);if(e.Key==Key.S)Pixels.SaveAs(this,shot);}};
    }
}
