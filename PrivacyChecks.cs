namespace Winshot;
internal static partial class Check {
    static BitmapSource FieldSheet()=>Pixels.Render(1280,720,dc=>{
        dc.DrawRectangle(B("#EDF1F8"),null,new Rect(0,0,1280,720));
        dc.DrawRoundedRectangle(Brushes.White,null,new Rect(70,52,1140,615),27,27);
        dc.DrawText(Letters("신청 정보",39,B("#172039"),true),new(126,96));
        dc.DrawText(Letters("인식 테스트용 가상 데이터",22,B("#4467BD"),true),new(860,112));
        string[] data=["주민등록번호    000000-0000000","전화번호    010-0000-0000","주소    전라남도 여수시 예시로 123","이메일    guide@example.com","방문일    2026-12-29"];
        for(int i=0;i<data.Length;i++){
            dc.DrawRectangle(B("#E9EBF1"),null,new Rect(125,177+89*i,1024,2));
            dc.DrawText(Letters(data[i],34,B("#182137")),new(129,197+89*i));
        }
    });
    static void PanelCheck(){
        var hub=new Hub();
        var rec=new Recorder(hub,new DRect(0,0,1280,720));
        RenderView((FrameworkElement)rec.Content,At("recorder.png"));rec.TestBroadcast(folder);
        var sheet=FieldSheet();var review=new PrivacyReview(sheet,[],PrivateField.Resident|PrivateField.Phone|PrivateField.Address,false,"ko");
        var pump=new DispatcherFrame();Exception? exception=null;
        async void Inspect(){
            try{
                await review.Find();
                Verify(review.Result.Length==3,"Preflight fields "+review.Result.Length);
                RenderView((FrameworkElement)review.Content,At("privacy-review.png"),1030,596);
            }catch(Exception e){exception=e;}finally{pump.Continue=false;}
        }
        Dispatcher.CurrentDispatcher.BeginInvoke(Inspect);Dispatcher.PushFrame(pump);if(exception!=null)throw exception;
    }
    static void PrivacyChecks(){
        IdentityChecks();
        Test("Private fields isolate Korean IDs, numbers and addresses even on a shared line",()=>{
            var cases=new (string text,PrivateField field)[]{
                ("900101 - 1******",PrivateField.Resident),("주민번호 900101-1000000",PrivateField.Resident),
                ("주소 : 전남 여수시 예시로 123 104동 201호",PrivateField.Address),
                ("서울특별시 중구 세종대로 110",PrivateField.Address),("전라남도 여수시 중앙동 123-4",PrivateField.Address),
                ("여수시 돌산읍 예시리 123번지",PrivateField.Address),
                ("(02) 000-0000",PrivateField.Phone),("010 - 0000 - 0000",PrivateField.Phone),
                ("+82 10 0000 0000",PrivateField.Phone),("0507-0000-0000",PrivateField.Phone),("대표번호 1588-0000",PrivateField.Phone),
                ("(061) 000-0000",PrivateField.Phone),("서울시 강남구 테헤란로 123",PrivateField.Address),
                ("010.0000.0000",PrivateField.Phone),("000000-0000000",PrivateField.Resident),
                ("guide @ example.com",PrivateField.Email),("0000-0000-0000-0000",PrivateField.Card),
                ("계좌번호 123-45-000000",PrivateField.Account),("여권번호 M000A0000",PrivateField.Passport),
                ("생년월일 2000-01-01",PrivateField.Profile),("예금주 홍길동",PrivateField.Profile)
            };
            for(int i=0;i<cases.Length;i++){
                var c=cases[i];Verify(PrivateData.Has(c.text,c.field),"Field not found #"+i);
                Verify(!PrivateData.Has(c.text,PrivateField.All&~c.field),"Overlapping field #"+i);
            }
            foreach(var clean in new[]{"2026-12-29 10:30","예약 4명 14:00","QR 코드","주소록","주소 변경","여수시 맛집 12곳"})Verify(!Scan.Sensitive(clean),"False positive "+clean);
            var line=new OcrLine("전화번호 010-0000-0000 주소 전남 여수시 예시로 123",new(0,0,760,30),[
                new("전화번호",new(0,0,80,30)),new("010-0000-0000",new(106,0,192,30)),new("주소",new(381,0,56,30)),
                new("전남",new(470,0,49,30)),new("여수시",new(531,0,65,30)),new("예시로",new(601,0,87,30)),new("123",new(696,0,62,30))]);
            var scan=new Scan("ko",[line]);
            var digits=PrivateData.Locate(scan,PrivateField.Phone);var addr=PrivateData.Locate(scan,PrivateField.Address);
            Verify(digits.Count>0&&addr.Count>0&&digits.All(d=>d.Bounds.Right<350)&&addr.All(a=>a.Bounds.Left>=350),"Category bounds");
            var rows=new Scan("ko",[new("주소",new(20,18,70,24)),new("전라남도 여수시 예시로 12",new(20,52,305,25)),new("101동 301호",new(20,86,142,25))]);
            Verify(PrivateData.Locate(rows,PrivateField.Address).Count==2,"Missing second address line");
        });
        Test("Private field OCR on synthetic data and pixel readback for each isolated mask",()=>{
            var sample=FieldSheet();var fields=new[]{PrivateField.Resident,PrivateField.Phone,PrivateField.Address,PrivateField.Email};
            var ocr=LocalOcr.Run(sample,"ko").GetAwaiter().GetResult();
            var all=PrivateData.Locate(ocr,PrivateField.All);
            Log("Private field counts: "+string.Join(", ",fields.Select(f=>f+" "+all.Count(v=>v.Field==f))));
            for(int i=0;i<fields.Length;i++){
                var locked=Privacy.Detect(sample,false,fields[i],"ko").GetAwaiter().GetResult();
                Verify(locked.Length>0&&locked.All(d=>d.Category==fields[i]&&d.Area.Y*720>170+i*89&&d.Area.Y*720<257+i*89),"Unexpected mask #"+i);
                var d=new Document(sample,true);d.Add(locked.Select(m=>Shield.MarkFor(m,d.Region,1,24)).ToArray());
                var output=d.Output();
                for(int k=0;k<5;k++){
                    var c=Pixels.Pick(output,new(420,217+89*k));
                    if(i==0&&k==0){
                        var tail=Pixels.Pick(output,new(590,217));
                        Verify(tail.R+tail.G+tail.B<30,"ID tail was not covered");
                    }
                    if(k==i)Verify(c.R+c.G+c.B<30,"Uncovered row "+i);
                    else Verify(c==Pixels.Pick(sample,new(420,217+89*k)),"Other row changed");
                }
            }
            var document=new Document(sample,true);
            var boxes=Privacy.Detect(sample,false,PrivateField.Resident|PrivateField.Phone|PrivateField.Address,"ko").GetAwaiter().GetResult();
            document.Add(boxes.Select(m=>Shield.MarkFor(m,document.Region,1,24)).ToArray());
            Pixels.Save(document.Output(),At("private-select.png"));
        });
    }
}
