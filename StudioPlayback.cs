namespace Winshot;

sealed partial class ClipStudio {
    // A single clock starts at the first decoded frame. It never depends on
    // Windows MediaElement re-opening an earlier clip after a fast seek.
    readonly Stopwatch transportClock=new();
    double originSeconds,playRate;
    double TransportTime=>Min(Active.End,originSeconds+transportClock.Elapsed.TotalSeconds*playRate);
    void Wire(){
        viewport.SizeChanged+=(_,_)=>Fit();
        tick.Tick+=(_,_)=>{
            if(!playing||!Has)return;
            if(ReachedOut(ProjectTime(lastFrame.IsRunning?Active.End:TransportTime)))return;
            if(lastFrame.IsRunning){
                if(heldAt+lastFrame.Elapsed.TotalSeconds>=Active.Hold){NextClip();return;}
                ClockLabel();return;
            }
            if(TransportTime>=Active.End){ReachEnd();return;}
            binding=true;seek.Value=TransportTime;binding=false;ClockLabel();
        };
        seek.ValueChanged+=(_,_)=>{
            if(!Has||binding)return;
            Pause();heldAt=0;ClockLabel();waiting.Stop();waiting.Start();QueuePreview();
        };
        waiting.Tick+=(_,_)=>{waiting.Stop();if(!closed&&!playing)RequestFrame();};
        foreach(var t in new[]{start,end,hold,caption})t.TextChanged+=(_,_)=>{if(binding)return;MarkDirty();if(t==caption)RefreshOverlay();};
        volume.ValueChanged+=(_,_)=>{volValue.Text=$"{volume.Value:0}%";if(!binding)MarkDirty();};
        foreach(var c in new[]{size,speed,quality,mix,codec})c.SelectionChanged+=(_,_)=>{
            if(binding)return;
            MarkDirty();mute.IsEnabled=quality.IsEnabled=codec.SelectedIndex==0;
            if(codec.SelectedIndex==1)Note(Tr("GIF는 소리 없이 12fps로 내보냅니다."));
        };
        fade.Click+=(_,_)=>MarkDirty();mute.Click+=(_,_)=>MarkDirty();
        marks.MouseLeftButtonDown+=(_,e)=>{
            if(draw==0||!Has)return;
            mouse=e.GetPosition(marks);marks.CaptureMouse();e.Handled=true;
        };
        marks.MouseMove+=(_,e)=>{
            if(mouse is not Point a||!marks.IsMouseCaptured)return;
            RefreshOverlay();Outline(Selection(a,e.GetPosition(marks)),draw==1||draw==3?Aqua:"#FF837B",false);
        };
        marks.MouseLeftButtonUp+=(_,e)=>{
            if(mouse is not Point a)return;var r=Selection(a,e.GetPosition(marks));mouse=null;marks.ReleaseMouseCapture();
            if(draw>=3){FinishDrawing(draw,r,a);return;}
            if(r.Width>.012&&r.Height>.012){
                if(draw==1)focus=r;else cover=r;
                MarkDirty();DrawMode(0);Note(Tr("영역을 지정했습니다. 결과 미리보기에서 확인하세요."));
            }else RefreshOverlay();
        };
        marks.LostMouseCapture+=(_,_)=>{mouse=null;RefreshOverlay();};
        PreviewKeyDown+=(_,e)=>{
            if(scanning!=null){if(e.Key==Key.Escape)scanning.Cancel();return;}
            if(render!=null){if(e.Key==Key.Escape)render.Cancel();return;}
            if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.S){SaveProject(false);e.Handled=true;return;}
            if(Keyboard.FocusedElement is TextBox)return;
            if(e.Key==Key.Escape){DrawMode(0);return;}
            if(e.Key==Key.Space){if(Keyboard.Modifiers==ModifierKeys.Shift&&plan.Region!=null)PlaySelection();else Toggle();e.Handled=true;return;}
            if(Keyboard.Modifiers==ModifierKeys.Alt&&e.SystemKey==Key.X){SetRange(null);e.Handled=true;return;}
            if(Keyboard.Modifiers==ModifierKeys.None&&Has){
                switch(e.Key==Key.ImeProcessed?e.ImeProcessedKey:e.Key){
                    case Key.I:MarkRange(true);break;case Key.O:MarkRange(false);break;
                    case Key.R:ToggleLoop();break;case Key.OemComma:SeekClick(-1);break;case Key.OemPeriod:SeekClick(1);break;
                    case Key.Tab:SelectTool(tabIndex);break;
                    case Key.Left:Step(-1);break;case Key.Right:Step(1);break;
                    case Key.J:Step(-30);break;case Key.K:Pause();break;case Key.L:if(!playing)Toggle();break;
                    case Key.Home:Jump(0);break;case Key.End:Jump(plan.Duration);break;case Key.Delete:Delete();break;
                    case >=Key.D1 and <=Key.D8:ShowPanel((int)e.Key-(int)Key.D1);break;
                    default:return;
                }
                e.Handled=true;return;
            }
            if(Keyboard.Modifiers!=ModifierKeys.Control||!Has)return;
            switch(e.Key){case Key.V:PasteFiles();break;case Key.D:Duplicate();break;case Key.E:Export(false);break;case Key.K:Split();break;case Key.Z:Undo(false);break;case Key.Y:Undo(true);break;
                case Key.OemPlus:case Key.Add:ScaleStage(1.25);break;case Key.OemMinus:case Key.Subtract:ScaleStage(.8);break;case Key.D0:ScaleStage(0);break;
                default:return;}e.Handled=true;
        };
        Closing+=(_,e)=>{
            if(scanning!=null){scanning.Cancel();e.Cancel=true;return;}
            if(render!=null){render.Cancel();e.Cancel=true;return;}
            if(Has&&(changed||clean!=plan)){
                var reply=MessageBox.Show(this,Tr("편집한 내용을 프로젝트로 저장할까요?\n원본 영상은 변경하지 않습니다."),"Winshot Studio",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
                if(reply==MessageBoxResult.Cancel||reply==MessageBoxResult.Yes&&!SaveProject(false)){e.Cancel=true;return;}
            }
            closed=true;tick.Stop();waiting.Stop();refresh.Stop();sceneTask?.Cancel();fetching?.Cancel();lifetime.Cancel();
        };
    }
    readonly Stopwatch lastFrame=new();
    void ReachEnd(){
        if(ReachedOut(ProjectTime(Active.End)))return;
        if(Active.Hold<=0){NextClip();return;}
        transportClock.Stop();binding=true;seek.Value=Active.End;binding=false;
        lastFrame.Restart();ClockLabel();
    }
    void NextClip(){
        if(ReachedOut(ProjectTime(Active.End)))return;
        Pause();heldAt=0;bool next=selected+1<plan.Clips.Length;
        if(!Flush())return;
        Bind(next?selected+1:0);
        if(next)Toggle();
    }
    void Note(string text){status.Text=text;status.ToolTip=text;}
    void ClockLabel(){position.Text=Clock(ProjectTime(seek.Value));time.Text="/ "+Clock(plan.Duration);UpdateNeedle();RefreshTitle();}
    void Fit(){
        if(!Has||viewport.ActualWidth<=0||viewport.ActualHeight<=0)return;
        var src=Active.Source;
        var (w,h)=draw==0&&NeedsScene?look.Canvas(plan.Clips[0].Source.Width,plan.Clips[0].Source.Height):(src.Width,src.Height);
        double k=Min(viewport.ActualWidth/w,viewport.ActualHeight/h);
        imageArea.Width=w*k;imageArea.Height=h*k;
        labelCaption.MaxWidth=Max(5,imageArea.Width*.85);labelCaption.FontSize=Clamp(imageArea.Height*.058,11,34);
        captionBox.Margin=new Thickness(0,0,0,Max(4,imageArea.Height/19));
        RefreshOverlay();
    }
    void RefreshOverlay(){
        marks.Children.Clear();if(!Has)return;
        if(draw!=0||!NeedsScene){
            if(cover!=null)Outline(cover,"#FF837B",true);
            if(focus!=null)Outline(focus,Aqua,false);
            foreach(var b in masks??[])if(b.From<=seek.Value&&seek.Value<=b.To)Outline(b.Area,"#FF837B",true);
        }
        RefreshTitle();
    }
    void Outline(FrameBox b,string color,bool solid){
        if(!double.IsFinite(imageArea.Width)||!double.IsFinite(imageArea.Height))return;
        var rect=new Border{Width=imageArea.Width*b.Width,Height=imageArea.Height*b.Height,BorderBrush=B(color),
            BorderThickness=new Thickness(1.8),Background=solid?Brushes.Black:B("#1952EFDE"),IsHitTestVisible=false};
        Canvas.SetLeft(rect,b.X*imageArea.Width);Canvas.SetTop(rect,b.Y*imageArea.Height);marks.Children.Add(rect);
    }
    FrameBox Selection(Point a,Point b){
        double w=Max(1,marks.ActualWidth),h=Max(1,marks.ActualHeight);
        var r=new Rect(new Point(Clamp(a.X/w,0,1),Clamp(a.Y/h,0,1)),new Point(Clamp(b.X/w,0,1),Clamp(b.Y/h,0,1)));
        return new(r.X,r.Y,r.Width,r.Height);
    }
    void DrawMode(int value){
        if(value!=0)Pause();
        draw=value!=0&&draw==value?0:value;mouse=null;
        marks.Cursor=draw==0?Cursors.Arrow:Cursors.Cross;
        hide.Background=B(draw==2?"#B0394D":"#FFFFFF");zoom.Background=B(draw==1?Blue:"#FFFFFF");
        hide.Foreground=B(draw==2?Light:PInk);zoom.Foreground=B(draw==1?Light:PInk);
        zoom.Content=focus!=null?Tr("부분 확대 ✓"):Tr("부분 확대");hide.Content=cover!=null?Tr("가림 영역 ✓"):Tr("가림 영역");
        if(draw!=0)Note(draw switch{1=>Tr("확대할 부분을 드래그하세요. Esc로 취소합니다."),2=>Tr("검은색으로 가릴 부분을 드래그하세요. 이 구간 전체에 적용됩니다."),3=>Tr("줌 중심을 클릭하거나 확대할 범위를 드래그하세요."),4=>plan.Region==null?Tr("가릴 영역을 드래그하세요. 현재 클립 전체에 적용됩니다."):Tr("가릴 영역을 드래그하세요. 현재 클립의 선택 구간에 적용됩니다."),_=>Tr("현재 시간의 포인터 위치를 클릭하세요.")});
        if(Has){Fit();QueuePreview();}RefreshOverlay();
    }
    void ClearBox(int which){if(which==1)focus=null;else cover=null;MarkDirty();DrawMode(0);}
    void Toggle(){
        if(!Has||render!=null)return;
        if(playing){Pause();rangeOnce=false;RequestFrame();return;}
        if(draw!=0)DrawMode(0);
        var now=ProjectTime(seek.Value);
        if(PlayingRegion&&plan.Region is WorkRange r&&(now<r.From-.001||now>=r.To-.001)){
            Jump(r.From);
        }
        if(seek.Value>=Active.End-.0001&&heldAt<Active.Hold){
            playing=true;play.Content=TransportIcon(true);lastFrame.Restart();tick.Start();return;
        }
        if(seek.Value<Active.Start||seek.Value>=Active.End-.001){heldAt=0;seek.Value=Active.Start;}
        waiting.Stop();fetching?.Cancel();
        originSeconds=seek.Value;playRate=Rates[Max(speed.SelectedIndex,0)];transportClock.Reset();
        playing=true;play.Content=TransportIcon(true);Animate();
    }
    void Pause(){
        if(playing)sceneTask?.Cancel();
        transportClock.Reset();
        if(lastFrame.IsRunning&&Has)heldAt=Min(Active.Hold,heldAt+lastFrame.Elapsed.TotalSeconds);
        lastFrame.Reset();playing=false;tick.Stop();play.Content=TransportIcon(false);
    }
    async void RequestFrame(){
        if(!Has||closed)return;
        fetching?.Cancel();var ct=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);fetching=ct;
        try{
            ct.CancelAfter(12000);var image=await Active.Source.Still(seek.Value,ct.Token);
            if(!ct.IsCancellationRequested&&!playing){poster.Source=image;poster.Visibility=Visibility.Visible;QueuePreview();}
        }catch(Exception){if(!ct.IsCancellationRequested){poster.Visibility=Visibility.Hidden;Note(Tr("장면을 읽지 못했습니다. 다른 위치를 선택하세요."));}}
        finally{if(fetching==ct)fetching=null;ct.Dispose();}
    }
    void RenderStrip(bool loadThumbs=true){
        total.Text=plan.Clips.Length==1&&ActiveCode=="en"?"1 clip":plan.Clips.Length+Tr("개 클립");
        projectName.Text=Path.GetFileName(projectPath??plan.Clips[0].Source.Path);
        autosaved.Text=plan==clean?(projectPath==null?Tr("로컬 편집"):Tr("저장됨")):Tr("저장되지 않은 편집");
        undo.IsEnabled=past.Count>0;redo.IsEnabled=future.Count>0;
        changes.Visibility=Visibility.Collapsed;
        if(loadThumbs)LoadTracks();
    }
}
