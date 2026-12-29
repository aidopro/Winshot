namespace Winshot;
sealed partial class Editor {
    bool moveMode;
    Rect hover=Rect.Empty;
    readonly List<Point> samples=new();
    static bool Shift=>Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
    int HitHandle(Point p)=>Doc.Region.IsEmpty?-1:Array.FindIndex(Handles(SurfaceRect),q=>(q-p).Length<=7);
    void Begin(Gesture value){gesture=value;layer.CaptureMouse();Refresh();}
    void Down(object sender,MouseButtonEventArgs e){
        if(reading)return;
        if(input!=null){Commit();return;}
        layer.Focus();
        var pos=e.GetPosition(layer);var pt=Limit(Viewport(pos),Pixels.Extent(Doc.Image));from=pt;
        initial=Doc.Region;dragScreen=pos;tipBox.Visibility=Visibility.Collapsed;preview=original=null;
        if(Doc.Region.IsEmpty){
            if(snap){var item=windows.FirstOrDefault(w=>w.Contains(pt));if(item.Width>0){Doc.Region=item;CompleteSelection();}return;}
            Begin(Gesture.NewArea);return;
        }
        handleIndex=HitHandle(pos);
        if(handleIndex>=0){selected=-1;Begin(Gesture.ResizeArea);return;}
        if(!Doc.Region.Contains(pt)){
            if(!ScreenMode&&!Pixels.Extent(Doc.Image).Contains(Viewport(pos))){selected=-1;Refresh();return;}
            selected=-1;Begin(Gesture.NewArea);return;
        }
        if(moveMode||Keyboard.IsKeyDown(Key.Space)){Begin(Gesture.MoveArea);return;}
        if(tool==Tool.Pick){var c=Pixels.Pick(Doc.Image,pt);SetColor(c);string hex=$"#{c.R:X2}{c.G:X2}{c.B:X2}";Clipboard.SetText(hex);Tell(hex+Tr(" 색상 값을 복사했습니다."));return;}
        if(tool==Tool.Select){
            if(selected>=0&&(Surface(Doc.Marks[selected].Handle)-pos).Length<10){original=Doc.Marks[selected];Begin(Gesture.Resize);return;}
            selected=Array.FindLastIndex(Doc.Marks,m=>m.Hit(pt));
            if(selected<0){Refresh();return;}
            original=Doc.Marks[selected];
            if(e.ClickCount>=2&&original.Kind==Tool.Text){BeginText(original,selected);return;}
            colorDot.Background=B(original.Color);thickness.Text=original.Width.ToString("0");
            Begin(Gesture.Move);return;
        }
        selected=-1;
        string label=tool==Tool.Number?Doc.Next.ToString():tool==Tool.Stamp?stamp:"";
        preview=new Mark(tool,pt,pt,color,width,label,null,mode);
        if(tool==Tool.Text){BeginText(preview with{Lettering=lettering,Align=align},-1);preview=null;return;}
        samples.Clear();samples.Add(pt);Begin(Gesture.Draw);
    }
    void Move(object sender,MouseEventArgs e){
        var p=e.GetPosition(layer);lastPointer=p;
        if(gesture==Gesture.Idle){
            if(Doc.Region.IsEmpty){
                var r=windows.FirstOrDefault(w=>w.Contains(Viewport(p)));hover=r.Width>0?r:Rect.Empty;layer.InvalidateVisual();return;
            }
            layer.Cursor=HitHandle(p) switch {0 or 4=>Cursors.SizeNWSE,1 or 5=>Cursors.SizeNS,2 or 6=>Cursors.SizeNESW,3 or 7=>Cursors.SizeWE,
                _=>moveMode||Keyboard.IsKeyDown(Key.Space)?Cursors.SizeAll:tool==Tool.Select?Cursors.Arrow:tool==Tool.Text?Cursors.IBeam:Cursors.Cross};
            return;
        }
        DragTo(p);
    }
    void DragTo(Point pos){
        var full=Pixels.Extent(Doc.Image);var pt=Limit(Viewport(pos),full);var d=pt-from;
        switch(gesture){
            case Gesture.Pan:pan+=pos-dragScreen;dragScreen=pos;Layout();return;
            case Gesture.NewArea:
                if(Shift){double side=Min(Abs(d.X),Abs(d.Y));pt=from+new Vector(Sign(d.X)*side,Sign(d.Y)*side);}
                Doc.Region=new Rect(from,pt);break;
            case Gesture.ResizeArea:
                var a=initial.TopLeft;var b=initial.BottomRight;
                if(handleIndex is 0 or 6 or 7)a.X=Min(b.X-2,pt.X);
                if(handleIndex is 0 or 1 or 2)a.Y=Min(b.Y-2,pt.Y);
                if(handleIndex is 2 or 3 or 4)b.X=Max(a.X+2,pt.X);
                if(handleIndex is 4 or 5 or 6)b.Y=Max(a.Y+2,pt.Y);
                Doc.Region=Rect.Intersect(new Rect(a,b),full);break;
            case Gesture.MoveArea:
                Doc.Region=new Rect(new Point(Clamp(initial.X+d.X,0,Max(0,full.Width-initial.Width)),Clamp(initial.Y+d.Y,0,Max(0,full.Height-initial.Height))),initial.Size);
                break;
            case Gesture.Move:
                if(original!=null)preview=original.Shift(Limit(pt,Doc.Region)-from);break;
            case Gesture.Resize:if(original!=null)preview=original.Scale(Limit(pt,Doc.Region));break;
            case Gesture.Draw:
                if(preview==null)return;
                pt=Limit(pt,Doc.Region);d=pt-from;
                if(Shift&&tool is Tool.Rectangle or Tool.Ellipse){double side=Min(Abs(d.X),Abs(d.Y));pt=from+new Vector(Sign(d.X)*side,Sign(d.Y)*side);}
                if(Shift&&tool is Tool.Line or Tool.Arrow or Tool.Measure or Tool.Marker){
                    double theta=Round(Atan2(d.Y,d.X)/(PI/4))*PI/4;
                    pt=Limit(from+new Vector(Cos(theta),Sin(theta))*d.Length,Doc.Region);
                }
                if(tool is Tool.Pen or Tool.Marker){
                    if((samples[^1]-pt).Length>=1)samples.Add(pt);
                    preview=preview with {PathPoints=Shift?[from,pt]:samples.ToArray()};
                }
                preview=preview with{Z=pt};break;
        }
        layer.InvalidateVisual();
    }
    void Up(object sender,MouseButtonEventArgs e){
        if(gesture is Gesture.Idle or Gesture.Pan)return;
        DragTo(e.GetPosition(layer));var last=gesture;gesture=Gesture.Idle;layer.ReleaseMouseCapture();
        if(last is Gesture.NewArea or Gesture.MoveArea or Gesture.ResizeArea){
            if(Doc.Region.Width<3||Doc.Region.Height<3){
                Doc.Region=initial;if(initial.IsEmpty)Prompt();
            }else{if(!initial.IsEmpty&&initial!=Doc.Region){var current=Doc.Region;Doc.Region=initial;Doc.Set(Doc.State with{Region=current});}CompleteSelection();}
        }else if(preview!=null){
            if(last==Gesture.Draw){
                if((preview.Z-preview.A).Length>=2||tool is Tool.Number or Tool.Stamp or Tool.Pen or Tool.Marker or Tool.Loupe)Doc.Add(preview);
            }else if(preview!=original)Doc.Replace(selected,preview);
        }
        preview=original=null;Refresh();
    }
    void CompleteSelection(){
        snap=false;tipBox.Visibility=Visibility.Collapsed;
        if(redrawing&&preCrop!=null){var r=Doc.Region;Doc.Region=preCrop.Value;Doc.Set(Doc.State with{Region=r});}
        redrawing=false;preCrop=null;
        if(ScreenMode)app.Last=Doc.Region;Refresh();
        var selectedAction=action;action=CaptureKind.Area;
        switch(selectedAction){
            case CaptureKind.Add:Added=Doc.Output(false);Close();break;
            case CaptureKind.Quick:Export(0);break;
            case CaptureKind.OCR:Recognize(false);break;
            case CaptureKind.Scroll:Scroll();break;
            case CaptureKind.Record:Record();break;
        }
    }
    Rect? preCrop;
    void CropMode(){if(!Doc.Region.IsEmpty)preCrop=Doc.Region;Doc.Region=Rect.Empty;redrawing=true;selected=-1;snap=false;hidden=false;Refresh();Tell(Tr("남길 영역을 드래그하세요.  Esc 취소"),true);}
    void CancelDrag(){
        if(gesture is Gesture.ResizeArea or Gesture.MoveArea or Gesture.NewArea)Doc.Region=initial;
        gesture=Gesture.Idle;layer.ReleaseMouseCapture();preview=original=null;Refresh();
    }
    void BeginText(Mark m,int at){
        draft=m;draftIndex=at;var p=Surface(m.A);double font=Clamp(m.FontSize*factor,15,95);
        input=new TextBox{FontFamily=Korean,FontSize=font,FontWeight=(m.Lettering&1)!=0?FontWeights.Bold:FontWeights.Normal,
            FontStyle=(m.Lettering&2)!=0?FontStyles.Italic:FontStyles.Normal,TextAlignment=m.Align==1?TextAlignment.Center:m.Align==2?TextAlignment.Right:TextAlignment.Left,
            Text=m.Label,Foreground=B(m.Color),CaretBrush=Brushes.Black,
            AcceptsReturn=true,MinWidth=Min(172,root.ActualWidth*.55),MaxWidth=Max(190,root.ActualWidth*.72),MinHeight=font+11,
            BorderBrush=B(Accent),BorderThickness=new Thickness(2),Padding=new Thickness(3,1,3,1),
            Background=(m.Mode==2||m.Color.R+m.Color.G+m.Color.B>650)?B("#EE16191E"):B("#F6FFFFFF")};
        if((m.Lettering&12)!=0){
            var lines=new TextDecorationCollection();
            if((m.Lettering&4)!=0)lines.Add(TextDecorations.Underline[0]);
            if((m.Lettering&8)!=0)lines.Add(TextDecorations.Strikethrough[0]);
            input.TextDecorations=lines;
        }
        hud.Children.Add(input);Canvas.SetLeft(input,Clamp(p.X,0,Max(0,root.ActualWidth-190)));Canvas.SetTop(input,Clamp(p.Y,0,Max(0,root.ActualHeight-2*font)));
        input.SizeChanged+=(_,_)=>{if(input!=null)Canvas.SetLeft(input,Max(0,Min(p.X,root.ActualWidth-input.ActualWidth-3)));};
        input.Focus();input.SelectAll();Tell(Tr("Enter 입력  ·  Shift + Enter 줄바꿈  ·  Esc 취소"));
    }
    void Commit(bool cancel=false){
        if(input==null||draft==null)return;
        var label=input.Text.TrimEnd();
        if(!cancel&&label.Length>0){var m=draft with{Label=label};if(draftIndex<0)Doc.Add(m);else Doc.Replace(draftIndex,m);}
        hud.Children.Remove(input);input=null;draft=null;layer.Focus();Refresh();
    }
    void OnKey(object sender,KeyEventArgs e){
        var k=e.Key==Key.System?e.SystemKey:e.Key==Key.ImeProcessed?e.ImeProcessedKey:e.Key;
        if(input!=null){if(k==Key.Escape||k==Key.Enter&&!Shift){Commit(k==Key.Escape);e.Handled=true;}return;}
        if(k==Key.Escape){
            if(gesture!=Gesture.Idle)CancelDrag();
            else if(redrawing){Doc.Region=preCrop??Rect.Empty;preCrop=null;redrawing=false;tipBox.Visibility=Visibility.Collapsed;Refresh();}
            else if(selected>=0){selected=-1;Refresh();}
            else Close();e.Handled=true;return;
        }
        if(reading||gesture!=Gesture.Idle)return;
        if(k==Key.F1){Help();return;}
        var ctrl=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if(Doc.Region.IsEmpty){
            if(k==Key.Tab&&ScreenMode){snap=!snap;Prompt();layer.InvalidateVisual();e.Handled=true;}
            if(k==Key.F){Doc.Region=Pixels.Extent(Doc.Image);CompleteSelection();}
            else if(k==Key.R&&ScreenMode&&!app.Last.IsEmpty){var r=Rect.Intersect(Pixels.Extent(Doc.Image),app.Last);if(!r.IsEmpty&&r.Width>1&&r.Height>1){Doc.Region=r;CompleteSelection();}}
            return;
        }
        e.Handled=true;
        if(ctrl){
            switch(k){
                case Key.C:Export(0);break;case Key.S:Export(1);break;case Key.Z:Undo(Shift);break;case Key.Y:Undo(true);break;
                case Key.D:if(selected>=0){Doc.Add(Doc.Marks[selected].Shift(new(18,18)));selected=Doc.Marks.Length-1;Refresh();}break;
                case Key.T:Recognize(false);break;case Key.B:if(Shift)Cutout();else Recognize(true);break;
                case Key.Q:ReadCodesOrFaces(false);break;case Key.G:ReadCodesOrFaces(true);break;
                case Key.J:AdjustImage();break;case Key.M:AutoMosaic();break;
                case Key.V:Paste();break;case Key.D0:ResetZoom();break;
                case Key.OemPlus:case Key.Add:if(!ScreenMode)ChangeZoom(1.15,new(ActualWidth/2,ActualHeight/2));break;
                case Key.OemMinus:case Key.Subtract:if(!ScreenMode)ChangeZoom(.85,new(ActualWidth/2,ActualHeight/2));break;
                default:e.Handled=false;break;
            }return;
        }
        if(k is Key.Up or Key.Down or Key.Left or Key.Right){
            var d=new Vector(k==Key.Left?-1:k==Key.Right?1:0,k==Key.Up?-1:k==Key.Down?1:0)*(Shift?10:1);
            if(selected>=0)Doc.Replace(selected,Doc.Marks[selected].Shift(d));else{var r=Doc.Region;r.Offset(d);if(Pixels.Extent(Doc.Image).Contains(r))Doc.Region=r;}
            Refresh();return;
        }
        switch(k){
            case Key.Enter:Export(0);return;case Key.Tab:hidden=!hidden;Refresh();return;case Key.F:Export(2);return;case Key.C:CropMode();return;
            case Key.Delete:case Key.Back:Delete();return;case Key.E:if(ScreenMode)Detach();else ResetZoom();return;
        }
        Tool? next=k switch{Key.P=>Tool.Pen,Key.A=>Tool.Arrow,Key.L=>Tool.Line,Key.R=>Tool.Rectangle,Key.O=>Tool.Ellipse,Key.M=>Tool.Marker,
            Key.T=>Tool.Text,Key.N=>Tool.Number,Key.B=>Tool.Mosaic,Key.K=>Tool.Mask,Key.H=>Tool.Spot,Key.G=>Tool.Stamp,Key.I=>Tool.Pick,
            Key.J=>Tool.Loupe,Key.U=>Tool.Measure,Key.S=>Tool.Select,_=>null};
        if(next!=null)Choose(next.Value);else e.Handled=false;
    }
}
