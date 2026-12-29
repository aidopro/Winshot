namespace Winshot;

internal record Shield(double From,double To,FrameBox Area,int Kind=0,PrivateField Category=PrivateField.None){
    // Kind 0 drawn, 1 face, 2 document. Never store the detected text.
    public bool Valid()=>double.IsFinite(To)&&From>=0&&To>From&&Area!=null&&Area.Valid()&&Kind is >=0 and <=2;
    public static Mark MarkFor(Shield item,Rect region,int mode,int strength){
        var b=item.Area;
        var a=new Point(region.X+b.X*region.Width,region.Y+b.Y*region.Height);
        var z=new Point(a.X+b.Width*region.Width,a.Y+b.Height*region.Height);
        return new(mode switch {1=>Tool.Mask,2=>Tool.Blur,_=>Tool.Mosaic},a,z,Colors.Black,Max(2,Round(strength/2.7)));
    }
}

internal static class Privacy {
    internal static async Task<Shield[]> Detect(BitmapSource image,bool faces,bool text,string language="")=>
        await Detect(image,faces,text?PrivateField.All:0,language).ConfigureAwait(false);
    internal static async Task<Shield[]> Detect(BitmapSource image,bool faces,PrivateField fields,string language="",CardLayout layout=CardLayout.Auto,bool fast=false){
        var w=image.PixelWidth;var h=image.PixelHeight;var whole=Pixels.Extent(image);
        var boxes=new List<(Rect box,int kind,PrivateField field)>();
        void Add(Rect r,int kind,double x,double y,PrivateField field=0){
            r.Inflate(x,y);r=Pixels.Outer(r);r.Intersect(whole);
            if(r.IsEmpty||r.Width<=1||r.Height<=1)return;
            // Keep the outer coverage from both OCR passes, not just the most
            // confident word. Disjoint fields stay individually adjustable.
            for(int i=boxes.Count-1;i>=0;i--){
                var prev=boxes[i];if(prev.kind!=kind||prev.field!=field)continue;
                var overlap=Rect.Intersect(r,prev.box);
                if(overlap.IsEmpty||overlap.Width<.54*Min(r.Width,prev.box.Width)||overlap.Height<.62*Min(r.Height,prev.box.Height))continue;
                r.Union(prev.box);boxes.RemoveAt(i);
            }
            boxes.Add((r,kind,field));
        }
        List<Scan> scans=[];
        var manual=layout!=CardLayout.Auto;
        bool useCard=manual||(fields&Identity.Fields)!=0;
        var candidates=useCard?Identity.Candidates(image):new List<Rect>();
        void Protect(Rect r,CardLayout type){
            foreach(var hit in Identity.Locate(image,r,type,fields,faces,scans)){
                double p=hit.Field==0?0:Clamp(hit.Bounds.Height*.09,1,3);
                Add(hit.Bounds,hit.Field==0?1:2,p,p,hit.Field);
            }
        }
        if(manual&&fields==0)Protect(Identity.ManualBounds(candidates,whole),layout);
        if(faces&&!manual)foreach(var face in await LocalOcr.Faces(image).ConfigureAwait(false))
            Add(face,1,Max(6,face.Width*.23),Max(8,face.Height*.32));
        if(fields!=0){
            try{
                scans.Add(await LocalOcr.Run(image,language).ConfigureAwait(false));
            }catch(InvalidOperationException) when(manual){
                Protect(Identity.ManualBounds(candidates,whole),layout);
                if(boxes.Count==0)throw;
            }
            if(scans.Count>0){
                bool small=Max(w,h)<(fast?650:1250);
                bool ko=scans[0].Language.StartsWith("ko",StringComparison.OrdinalIgnoreCase);
                async Task Recheck(Rect region,bool tryKorean){
                    try{
                        scans.Add(await FinePrint.Read(image,region,tryKorean?"ko":language,fast?1080:1720).ConfigureAwait(false));
                    }catch(InvalidOperationException) when(tryKorean){
                        scans.Add(await FinePrint.Read(image,region,language,fast?1080:1720).ConfigureAwait(false));
                    }
                }
                if(small)await Recheck(whole,useCard&&!ko).ConfigureAwait(false);
                if(manual)Protect(Identity.ManualBounds(candidates,whole),layout);
                var confirmed=new List<Rect>();
                if(!manual)foreach(var card in candidates.OrderBy(c=>c.Width*c.Height)){
                    if(confirmed.Any(smaller=>card.Contains(smaller)))continue;
                    var type=Identity.Identify(card,scans);
                    if(type!=CardLayout.Auto){Protect(card,type);confirmed.Add(card);continue;}
                    // On a large desktop, crop a small card before re-reading it.
                    // Bound the extra work on busy windows and avoid a crop per video frame.
                    if(fast||scans.Count>=4||card.Width>1650||card.Width<100||small&&card.Width>w*.70)continue;
                    await Recheck(card,!ko).ConfigureAwait(false);
                    type=Identity.Identify(card,scans);
                    if(type!=CardLayout.Auto){Protect(card,type);confirmed.Add(card);}
                }
                foreach(var scan in scans)foreach(var hit in PrivateData.Locate(scan,fields)){
                    if(hit.Bounds.IsEmpty)continue;
                    double pad=Clamp(hit.Bounds.Height*.09,1,3);
                    Add(hit.Bounds,2,pad,pad,hit.Field);
                }
            }
        }
        return boxes.Select(t=>new Shield(0,1,new(t.box.Left/w,t.box.Top/h,t.box.Width/w,t.box.Height/h),t.kind,t.field)).ToArray();
    }
    internal static async Task<Shield[]> Inspect(EditClip c,bool faces,bool text,int fps,Action<double> report,CancellationToken token)=>
        await Inspect(c,faces,text?PrivateField.All:0,fps,report,token).ConfigureAwait(false);
    internal static async Task<Shield[]> Inspect(EditClip c,bool faces,PrivateField fields,int fps,Action<double> report,CancellationToken token){
        // Sample on the original time axis. Link neighboring detections and cover both
        // endpoints plus the swept area, including a short guard at scene cuts.
        double k=Min(1,(fields!=0?1920:1120)/Max((double)c.Source.Width,c.Source.Height));
        int w=Max(2,(int)Round(c.Source.Width*k)),h=Max(2,(int)Round(c.Source.Height*k));
        double dt=1d/fps;
        using var input=RawMovie.Source(c with{Rate=1},w,h,fps,token);
        var data=new byte[w*h*4];
        List<Shield> masks=[];List<int> previous=[];
        int frame=0;
        while(input.Next(data)){
            token.ThrowIfCancellationRequested();
            var t=c.Start+frame++*dt;
            if(t>=c.End)break;
            var scan=await Detect(Pixels.From(data,w,h),faces,fields,fast:true).ConfigureAwait(false);
            List<int> current=[];
            foreach(var detection in scan){
                var b=detection.Area;
                var next=detection.Kind==2
                    ?detection with{From=Max(c.Start,t-.5*dt),To=Min(c.End,t+.5*dt>=c.End-.5*dt?c.End:t+.5*dt)}
                    :detection with{From=Max(c.Start,t-dt*1.2),To=Min(c.End,t+dt*1.9)};
                int best=-1;double distance=double.PositiveInfinity;
                foreach(int i in previous){
                    var m=masks[i];
                    if(m.Kind!=next.Kind||m.Category!=next.Category)continue;
                    var p=m.Area;
                    var d=Abs(b.X-p.X)+Abs(b.Y-p.Y)+Abs(b.Width-p.Width)+Abs(b.Height-p.Height);
                    if(d<distance&&d<Max(.05,Min(.32,(b.Width+b.Height)*.8))){best=i;distance=d;}
                }
                if(best>=0){
                    previous.Remove(best);var m=masks[best];var p=m.Area;
                    if(distance<.0005){masks[best]=m with{To=next.To};current.Add(best);continue;}
                    if(next.Kind==1){
                    double x=Min(p.X,b.X),y=Min(p.Y,b.Y);
                    var union=new FrameBox(x,y,Max(p.X+p.Width,b.X+b.Width)-x,Max(p.Y+p.Height,b.Y+b.Height)-y);
                    masks.Add(next with{Area=union,To=Min(c.End,t+dt*.35)});
                    }
                }
                current.Add(masks.Count);masks.Add(next);
            }
            previous=current;
            if(frame%Max(1,fps/2)==0)report((t-c.Start)/(c.End-c.Start));
        }
        if(frame==0)throw new IOException(Tr("분석할 프레임을 불러오지 못했습니다."));
        token.ThrowIfCancellationRequested();report(1);
        return masks.OrderBy(m=>m.From).ToArray();
    }
}

sealed partial class Editor {
    PrivateField chosenFields=PrivateField.Numbers;
    internal void AutoMosaic()=>ChoosePrivate(false);
    async void ChoosePrivate(bool black){
        if(reading||Doc.Region.IsEmpty)return;
        Commit();
        var dialog=Dialog(black?Tr("개인정보 가리기"):Tr("자동 모자이크"),432);
        dialog.MaxHeight=SystemParameters.WorkArea.Height*.94;
        CheckBox face=new CheckBox{Content=Tr("얼굴도 가리기"),IsChecked=false,VerticalContentAlignment=VerticalAlignment.Center};
        var fields=chosenFields;
        var mode=new ComboBox{ItemsSource=new[]{Tr("모자이크"),Tr("검은색으로 덮기"),Tr("흐림")},SelectedIndex=0,Height=30,Width=164,VerticalContentAlignment=VerticalAlignment.Center};
        var strength=new Slider{Minimum=8,Maximum=56,Value=12,TickFrequency=4,IsSnapToTickEnabled=true,Width=178};
        var number=Txt("12 px",12,Muted);
        strength.ValueChanged+=(_,_)=>number.Text=$"{strength.Value} px";
        mode.SelectionChanged+=(_,_)=>strength.IsEnabled=mode.SelectedIndex!=1;
        var ok=Btn(Tr("찾아서 가리기"),()=>dialog.DialogResult=true,"",Accent,"#FFFFFF",128);
        void Enable()=>ok.IsEnabled=face.IsChecked==true||fields!=0;
        face.Click+=(_,_)=>Enable();Enable();strength.IsEnabled=true;
        var options=PrivateData.Choices(fields,s=>{fields=s;Enable();},354);
        var layout=Identity.Picker();layout.Width=181;
        var content=Box(Col(Txt(Tr("가릴 항목을 선택하세요"),17,Ink,true),
            Gap(Row(Txt(Tr("신분증 서식"),13,Ink,true),Gap(layout,20)),0,12),
            Gap(Txt(Identity.Guidance,12,Muted),0,6),Gap(face,2,13),
            Gap(options,0,14),Gap(Txt(Tr("번호만 선택하면 이름과 항목명은 유지하고 인식한 번호에 모자이크를 적용합니다."),12,Muted),0,9),
            Gap(Row(Txt(Tr("가림 방식"),13,Ink,true),Gap(mode,20)),0,16),
            Gap(Row(Txt(Tr("강도"),13,Ink,true),Gap(strength,45),Gap(number,10)),0,13),
            Gap(Txt(Tr("작거나 흐린 숫자가 빠질 수 있습니다. 저장 전에 끝자리까지 확인하세요."),12,"#914324"),0,13),
            Gap(Row(Btn(Tr("취소"),dialog.Close),Gap(ok,10)),0,17)),20,"#FFFFFF");
        dialog.Content=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        if(dialog.ShowDialog()!=true)return;
        chosenFields=fields;
        reading=true;tools.IsEnabled=commands.IsEnabled=false;
        try{
            var state=Doc.State;Tell(Tr("얼굴과 개인정보를 이 PC에서 찾고 있습니다…"),true);
            var crop=Pixels.CropRect(Doc.Image,Doc.Region);
            var bounds=new Rect(crop.X,crop.Y,crop.Width,crop.Height);
            var image=Doc.Output(false);var faces=face.IsChecked==true;var lang=app.Lang;
            var format=(CardLayout)layout.SelectedIndex;
            var found=await Task.Run(()=>Privacy.Detect(image,faces,fields,lang,format));
            if(!IsVisible||state!=Doc.State)return;
            if(found.Length>0){
                Doc.Add(found.Select(b=>Shield.MarkFor(b,bounds,mode.SelectedIndex,(int)strength.Value)).ToArray());
                selected=-1;Refresh();
            }
            if(found.Length==0){Tell(Tr("가릴 곳을 찾지 못했습니다. 신분증 서식을 지정하거나 K로 직접 덮으세요."),true);return;}
            Tell(Trf("얼굴 {0}곳, 개인정보 {1}곳 · S로 조정하고 K로 빠진 부분을 덮으세요.",found.Count(x=>x.Kind==1),found.Count(x=>x.Kind==2)),true);
        }catch(Exception e){if(IsVisible)Msg(Tr("자동 처리에 실패했습니다. 항목을 하나씩 선택해 다시 시도하세요.\n")+e.Message,this);}
        finally{reading=false;tools.IsEnabled=commands.IsEnabled=true;}
    }
}
