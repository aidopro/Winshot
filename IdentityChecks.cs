namespace Winshot;

internal static partial class Check {
    // Purely schematic test data. No real ID image, face, seal, signature or identifier.
    static BitmapSource CardSample(bool legible=true,bool offset=false,bool masked=false)=>Pixels.Render(offset?1150:387,offset?702:252,dc=>{
        dc.DrawRectangle(B("#232734"),null,new Rect(0,0,1150,702));
        if(offset)dc.PushTransform(new TranslateTransform(493,178));
        dc.DrawRoundedRectangle(B("#E9ECEF"),null,new Rect(13,15,360,226),13,13);
        for(int x=25;x<350;x+=10)dc.DrawLine(new Pen(B("#DDE4ED"),1),new(x,28),new(x+16,223));
        dc.DrawRoundedRectangle(B("#93ACC6"),null,new Rect(28,67,110,165),7,7);
        dc.DrawRoundedRectangle(B("#93ACC6"),null,new Rect(315,130,35,53),4,4);
        dc.DrawText(Letters("TEST",15,Brushes.White,true),new(64,133));
        dc.DrawText(Letters("가상 자료",12,B("#3A4D7E"),true),new(29,29));
        if(legible){
            var ink=B("#414953");
            dc.DrawText(Letters("운전면허증  ·  TEST",15,ink,true),new(151,31));
            dc.DrawText(Letters("00-00-000000-00",21,ink,true),new(150,48));
            dc.DrawText(Letters("가 상 인",14,ink,true),new(148,77));
            dc.DrawText(Letters("000000-0000000",14,ink),new(148,93));
            dc.DrawText(Letters("가상시 예시로 0",12,ink),new(148,111));
            dc.DrawText(Letters("테스트동 0호",12,ink),new(148,126));
            dc.DrawText(Letters("적성검사     0000.00.00",12,ink),new(148,155));
            dc.DrawText(Letters("기    간     0000.00.00",12,ink),new(148,172));
            dc.DrawText(Letters("0000.00.00    TEST",13,ink),new(148,209));
        }else{
            for(int i=0;i<5;i++)dc.DrawRectangle(B("#AFBDCB"),null,new Rect(150,53+i*20,152-i*7,10));
        }
        if(masked){
            dc.DrawRectangle(Brushes.Black,null,new Rect(27,67,112,168));
            dc.DrawRectangle(Brushes.Black,null,new Rect(145,106,177,25));
            dc.DrawRectangle(Brushes.Black,null,new Rect(315,129,36,55));
        }
        if(offset)dc.Pop();
    });
    // Reproducible side-by-side output from this test run. Both sources are
    // already rendered WPF bitmaps. This is not an image of a user's document.
    static void ShowCardTest(BitmapSource sample,BitmapSource output){
        var panel=Pixels.Render(940,472,dc=>{
            dc.DrawRectangle(B("#F2F5FA"),null,new Rect(0,0,940,472));
            void Label(string text,int size,string color,int x,int y,bool bold=true)=>
                dc.DrawText(Letters(text,size,B(color),bold),new Point(x,y));
            Label("Winshot  1.8",14,"#1864D7",32,21);
            Label("번호만 자동 모자이크",25,"#172338",31,43);
            Label("실제 개인정보가 없는 가상 문서   ·   387 × 252 px",14,"#526580",571,53,false);
            void Column(int x,string title,string note,BitmapSource bitmap,string color){
                dc.DrawRoundedRectangle(Brushes.White,new Pen(B("#DEE4F0"),1),new Rect(x,101,430,346),16,16);
                dc.DrawEllipse(B(color),null,new Point(x+25,129),4.5,4.5);
                Label(title,16,"#1E2B41",x+39,117);
                dc.DrawImage(bitmap,new Rect(x+21,153,387,252));
                Label(note,13,"#415674",x+21,415,false);
            }
            Column(30,"원본  ·  인식 시험용 가상 문서","사진, 이름, 주소와 날짜는 그대로 유지합니다.",sample,"#EA753A");
            Column(480,"결과  ·  번호만 선택","면허번호와 주민등록번호만 모자이크 처리했습니다.",output,"#126EE7");
        });
        Pixels.Save(panel,At("identity-comparison.png"));
    }
    static void IdentityChecks(){
        Test("License and ID fields including fragmented and noisy numbers, labels and false positives",()=>{
            var cases=new (string text,PrivateField kind)[]{
                ("00-00-000000-00",PrivateField.License),("００ — ００ – ００００００ - ００",PrivateField.License),
                ("서울 00 - 000000 - 00",PrivateField.License),("00 00 000000 00",PrivateField.License),
                ("운전면허번호 00-00-OOO00O-0I",PrivateField.License),("면허번호 000000000000",PrivateField.License),
                ("발급일 2026.12.29",PrivateField.IdDetails),("일련번호 ABC000",PrivateField.IdDetails),
                ("000O00 - O0l0000",PrivateField.Resident),("계좌번호 00-00-000000-00",PrivateField.Account)
            };
            for(int i=0;i<cases.Length;i++){
                var (text,kind)=cases[i];Verify(PrivateData.Has(text,kind),"Missing field "+i);
                Verify(!PrivateData.Has(text,PrivateField.All&~kind),"Unwanted category "+i);
            }
            foreach(string text in new[]{"신분증 사진 등록","운전면허 갱신 안내","방문일 2026-12-29","회의 12:30","일정표 1종","기념일 01.01","주문 000000000000"})
                Verify(!Scan.Sensitive(text),"Matched public text");
            var scan=new Scan("ko",[new("00-00-000000-00",new(152,55,174,22)),new("가 상 인",new(149,81,41,14)),new("000000-0000000",new(149,98,110,14))]);
            Verify(PrivateData.Locate(scan,PrivateField.Profile).Single().Bounds==scan.Lines[1].Box,"Name not anchored");
            Verify(PrivateData.Locate(new("ko",[scan.Lines[1]]),PrivateField.Profile).Count==0,"Bare text false positive");
            var pieces=new Scan("ko",[new("00-00-",new(149,50,61,22)),new("000000",new(216,51,71,20)),new("-00",new(294,49,29,21))]);
            Verify(PrivateData.Locate(pieces,PrivateField.License).Single().Bounds==new Rect(149,49,174,23),"Split horizontal groups");
            var last=new Scan("ko",[new("00-00-000000",new(149,50,139,22)),pieces.Lines[2]]);
            Verify(PrivateData.Locate(last,PrivateField.All).Single().Field==PrivateField.License,"Fragment classified as bank account");
            var rows=new Scan("ko",[new("000000-",new(37,80,85,17)),new("0000000",new(129,105,82,17))]);
            Verify(!PrivateData.Locate(rows,PrivateField.Resident).Any(),"Joined different rows");
            Verify(Identity.Identify(new(0,0,380,245),[new("ko",[new("운전면허증 신청",new(146,29,149,21))])])==CardLayout.Auto,"Title alone");
        });
        Test("Identity mosaic covers glyphs on 387 x 252 card while leaving other content intact",()=>{
            foreach(bool masked in new[]{false,true}){
                var sample=CardSample(masked:masked);
                var hits=Privacy.Detect(sample,false,PrivateField.Numbers,"ko").GetAwaiter().GetResult();
                Log("Card test · "+(masked?"partial":"new")+"  "+string.Join(" ",hits.Select(t=>t.Category+"@"+t.Area.Pixels(387,252))));
                Verify(hits.All(t=>t.Valid()),"Invalid bounds");
                var doc=new Document(sample,true);
                doc.Add(hits.Select(t=>Shield.MarkFor(t,doc.Region,0,12)).ToArray());
                var output=doc.Output();
                Pixels.Save(output,At(masked?"identity-repaired.png":"identity-test.png"));
                var bytes=Pixels.Read(output);var original=Pixels.Read(sample);
                Verify(hits.Length==2&&hits.All(d=>d.Category is PrivateField.License or PrivateField.Resident),"Unexpected additional category");
                foreach(var (f,x,y,w,h) in new[]{(PrivateField.License,149,51,179,24),(PrivateField.Resident,148,94,122,17)}){
                    var b=hits.Single(t=>t.Category==f).Area.Pixels(387,252);
                    int glyphs=0,missed=0;int x0=387,x1=0,y0=252,y1=0;
                    for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++){
                        int k=(j*387+i)*4,l=original[k]+original[k+1]+original[k+2];
                        if(l>=432||l==0)continue;
                        x0=Min(x0,i);y0=Min(y0,j);x1=Max(x1,i);y1=Max(y1,j);glyphs++;
                        if(!b.Contains(i,j)||bytes[k]+bytes[k+1]+bytes[k+2]==0)missed++;
                    }
                    Log($"Mosaic {f}: {b} ink [{x0},{y0}]-[{x1},{y1}], uncovered/black {missed}/{glyphs}");
                    Verify(glyphs>=90&&missed==0,"Digit coverage "+f);
                    Verify(b.Width<x1-x0+13&&b.Height<y1-y0+11,"Overwide mask "+f);
                }
                for(int y=0;y<252;y++)for(int x=0;x<387;x++){
                    if(x>=140&&x<329&&(y>=48&&y<77||y>=94&&y<113))continue;
                    int i=(y*387+x)*4;
                    if(!original.AsSpan(i,4).SequenceEqual(bytes.AsSpan(i,4)))throw new Exception($"Unrelated pixels changed at {x} {y}");
                }
                Verify(doc.Extract().Marks.Length==0&&doc.Extract().Original==null,"Retained original");
                if(!masked)ShowCardTest(sample,output);
            }
        });
        Test("Identity masks on offset desktop, category selection, manual fallback and negative control",()=>{
            var sample=CardSample(true,true);
            var results=Privacy.Detect(sample,false,PrivateField.License,"ko").GetAwaiter().GetResult();
            Log("Card test · offset  "+string.Join(" ",results.Select(t=>t.Category+"@"+t.Area.Pixels(1150,702))));
            Verify(results.Length>0&&results.All(t=>t.Category==PrivateField.License&&t.Kind==2&&t.Area.Y*702>195&&t.Area.Y*702<236),"Misplaced or excess masks");
            Verify(results.Any(t=>t.Area.Pixels(1150,702).Contains(493+318,178+57)),"Tail not covered");
            var gray=CardSample(false);
            Verify(Privacy.Detect(gray,false,Identity.Fields,"ko").GetAwaiter().GetResult().Length==0,"Blank form false positive");
            var manual=Privacy.Detect(gray,false,PrivateField.License|PrivateField.Profile|PrivateField.Resident,"ko",CardLayout.Driver).GetAwaiter().GetResult();
            Verify(manual.Length==0,"A template cannot cover an empty number field");
            var id=Privacy.Detect(gray,true,PrivateField.Resident,"ko",CardLayout.Resident).GetAwaiter().GetResult();
            Verify(id.Length==1&&id[0].Kind==1&&id[0].Area.X>.5,"Mask only selected photograph on blank ID");
            var optional=Privacy.Detect(CardSample(),true,PrivateField.All,"ko",CardLayout.Driver).GetAwaiter().GetResult();
            foreach(var f in new[]{PrivateField.Profile,PrivateField.Address,PrivateField.IdDetails,PrivateField.None})
                Verify(optional.Any(t=>t.Category==f),"Optional ID fields "+f);
        });
        Test("Identity masks on compressed small video frame and image crop with fractional edges",()=>{
            using var stream=new MemoryStream();
            var compressed=new JpegBitmapEncoder{QualityLevel=49};
            compressed.Frames.Add(BitmapFrame.Create(new TransformedBitmap(CardSample(masked:true),new ScaleTransform(.83,.83))));
            compressed.Save(stream);stream.Position=0;
            var frame=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);frame.Freeze();
            var hits=Privacy.Detect(frame,false,PrivateField.Numbers,"ko",fast:true).GetAwaiter().GetResult();
            foreach(var f in new[]{PrivateField.License,PrivateField.Resident})
                Verify(hits.Any(v=>v.Category==f),"Compressed frame missed "+f);
            var doc=new Document(CardSample(true,true)){Region=new Rect(493.4,178.6,386.1,251.2)};
            var crop=Pixels.CropRect(doc.Image,doc.Region);
            var masked=Privacy.Detect(doc.Output(false),false,PrivateField.Resident,"ko").GetAwaiter().GetResult();
            var bounds=new Rect(crop.X,crop.Y,crop.Width,crop.Height);
            doc.Add(masked.Select(b=>Shield.MarkFor(b,bounds,1,24)).ToArray());
            var saved=doc.Output();
            foreach(var pt in new[]{new Point(149,97),new Point(249,97),new Point(249,106)})Verify(Pixels.Pick(saved,pt)==Colors.Black,"Crop overhang");
            Verify(Pixels.Pick(saved,new Point(151,57))!=Colors.Black,"Unselected license");
        });
        Test("Identity preflight preview from synthetic low-resolution card",()=>{
            var sheet=CardSample();var view=new PrivacyReview(sheet,[],PrivateField.Numbers,false,"ko");
            var pump=new DispatcherFrame();Exception? problem=null;
            async void Preview(){
                try{
                    await view.Find();
                    Verify(view.Result.Length==2,"Preflight incomplete");
                    RenderView((FrameworkElement)view.Content,At("identity-review.png"),1070,728);
                }catch(Exception ex){problem=ex;}finally{pump.Continue=false;}
            }
            Dispatcher.CurrentDispatcher.BeginInvoke(Preview);Dispatcher.PushFrame(pump);if(problem!=null)throw problem;
        });
    }
}
