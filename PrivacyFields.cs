namespace Winshot;

[Flags]
internal enum PrivateField {
    None=0,Resident=1,Phone=2,Address=4,Email=8,Card=16,Account=32,Passport=64,Profile=128,
    License=256,IdDetails=512,Numbers=Resident|Phone|Card|Account|License,All=1023
}
internal record OcrWord(string Text,Rect Box);
internal readonly record struct FoundField(PrivateField Field,Rect Bounds);
internal static class PrivateData {
    static (PrivateField Kind,string Label)[] Categories=>[
        (PrivateField.Resident,Tr("주민등록번호")),(PrivateField.Phone,Tr("전화번호")),
        (PrivateField.Address,Tr("주소")),(PrivateField.Email,Tr("이메일")),
        (PrivateField.Card,Tr("카드번호")),(PrivateField.Account,Tr("계좌번호")),
        (PrivateField.Passport,Tr("여권번호")),(PrivateField.Profile,Tr("이름 · 생년월일 등")),
        (PrivateField.License,Tr("면허번호")),(PrivateField.IdDetails,Tr("발급일·일련번호"))];
    static Regex Rx(string s)=>new(s,RegexOptions.CultureInvariant|RegexOptions.IgnoreCase|RegexOptions.Compiled,TimeSpan.FromMilliseconds(120));
    const string Labels=@"운전면허번호|면허번호|발급일자|발급일|암호일련번호|일련번호|발급번호|주민등록(?:번호)?|주민번호|주민등록증|전화번호|휴대(?:폰|전화)|연락처|TEL|도로명주소|거주지|상세주소|배송지|소재지|주소|이메일|e-?mail|휴대폰번호|계좌(?:번호)?|카드번호|여권번호|성명|이름|생년월일|예금주|비밀번호|PASS(?:PORTNO|WORD)";
    const string Stop=@"(?=(?:"+Labels+@")[:：]?|[|;,]|$)";
    const string Sep=@"[-.·/]?";
    static readonly Regex NewLabel=Rx(@"^(?:"+Labels+@")[:：]?");
    static readonly Regex Detail=Rx(@"^(?:(?:[가-힣A-Za-z0-9]{1,20}(?:아파트|빌라|타워|오피스텔))?[\dA-Z가-힣]{1,5}동\d{1,5}호|(?:지하)?\d{1,5}(?:층|호))");
    static readonly Regex Date=Rx(@"(?<!\d)(?:19|20)\d{2}[-./](?:1[0-2]|0?[1-9])[-./](?:3[01]|[12]\d|0[1-9]|[1-9](?!\d))");
    // Confusable letters only count inside a structured number. Never rewrite names or addresses.
    const string Digit=@"[\dOIl*●×x]";
    const string Province=@"(?:서울|경기|인천|강원|충북|충남|전북|전남|경북|경남|제주|대전|울산|광주|대구|부산|세종)";
    static readonly (PrivateField Kind,Regex Pattern)[] Rules=[
        (PrivateField.License,Rx(@"(?<!\d)(?:"+Digit+@"{2}|"+Province+@")"+Sep+Digit+@"{2}"+Sep+Digit+@"{6}"+Sep+Digit+@"{2}(?!\d)|(?:운전)?면허번호[:：]?(?:"+Province+@")?[\dOIl*●×x·./-]{8,16}")),
        (PrivateField.IdDetails,Rx(@"(?:발급일자?|암호일련번호|일련번호|발급번호)[:：]?[a-z0-9*●./년월일-]{4,22}")),
        (PrivateField.Resident,Rx(@"(?<!\d)"+Digit+@"{6}[-.·/]?"+Digit+@"{7}(?!\d)|(?:주민등록번호|주민번호|외국인등록번호)[:：]?[\d*●×xOIl-]{5,17}")),
        (PrivateField.Phone,Rx(@"(?<!\d)(?:(?:\+82"+Sep+@"0?|0)(?:1[016789]|2|[3-6]\d|70|50\d|80)"+Sep+@"[\d*●x]{3,4}"+Sep+@"[\d*●x]{4}|1[568]\d{2}[-.]\d{4})(?!\d)|(?:전화번호|대표전화|휴대폰(?:번호)?|휴대전화|연락처|TEL)[:：]?[+\d*●xOIl.-]{7,19}")),
        (PrivateField.Address,Rx(@"(?:도로명주소|지번주소|자택주소|상세주소|거주지|배송지|소재지|집주소|주소)[:：]?(?!록|창|입력|검색|복사|변경|지)[가-힣A-Za-z0-9,.\-#]{3,98}?"+Stop)),
        (PrivateField.Address,Rx(@"(?:(?:서울|부산|대구|인천|광주|대전|울산|세종|강원|제주|경기|충청[남북]|전라[남북]|경상[남북]|[경충전][남북])(?:특별자치도|특별자치시|특별시|광역시|도|시)?)?(?:[가-힣]{1,7}(?:시|군|구)){0,3}(?:[가-힣]{1,7}(?:읍|면))?[가-힣A-Z0-9.·]{1,18}(?:대로|로|길)(?:\d{1,4}번?길)?(?:지하)?\d{1,5}(?:-\d{1,5})?(?:[가-힣A-Za-z0-9.·#,\-]{1,45}(?:동|층|호|빌딩|아파트|타워|빌라|관))?")),
        (PrivateField.Address,Rx(@"(?:[가-힣]{1,9}(?:도|시|군|구|읍|면)){1,5}[가-힣\d]{1,12}(?:동|리|가)(?:산)?\d{1,5}(?:-\d{1,5})?(?:번지)?(?:\d{1,5}동)?(?:\d{1,5}호)?|[가-힣]{2,9}(?:동|리)(?:산)?\d{1,5}(?:-\d{1,5}|번지)")),
        (PrivateField.Email,Rx(@"[a-z0-9._+%*\-]+@[a-z0-9.\-]+\.[a-z]{2,}")),
        (PrivateField.Card,Rx(@"(?<!\d)(?:[\d*●x]{4}-?){3}[\d*●x]{4}(?!\d)|(?<!\d)\d{4}-[\d*●x]{6}-[\d*●x]{5}(?!\d)|카드번호[:：]?[\d*●x-]{8,23}")),
        (PrivateField.Account,Rx(@"(?:계좌번호|입금계좌|계좌)[:：]?(?:[가-힣]{1,9})?[\d*●x-]{6,24}|(?<!\d)\d{2,6}-[\d*●x]{2,6}-[\d*●x]{3,7}(?:-\d{1,4})?(?!\d)")),
        (PrivateField.Passport,Rx(@"(?<![a-z0-9])[a-z](?:\d{3}[a-z]\d{4}|\d{8})(?![a-z0-9])|(?:여권번호|passportno)[:：]?[a-z0-9*●]{4,12}")),
        (PrivateField.Profile,Rx(@"(?:성명|이름|예금주|비밀번호|password)[:：]?[가-힣a-z0-9*●!_.@-]{2,40}?"+Stop+@"|생년월일[:：]?[\d./년월일-]{6,13}"))
    ];
    static string Clean(string value){
        var s=new StringBuilder();
        foreach(var c in value.Normalize(NormalizationForm.FormKC)){
            if(char.IsWhiteSpace(c)||c is '(' or ')' or '\u200b')continue;
            s.Append(c is '–' or '−' or '—' or '‐' or '‑' or '―'?'-':c);
        }
        return s.ToString();
    }
    static IEnumerable<(PrivateField kind,int start,int end)> Ranges(string s){
        var list=new List<(PrivateField kind,int start,int end)>();
        var scrub=Date.Replace(s,m=>new string('|',m.Length));
        foreach(var (kind,pattern) in Rules){
            foreach(Match m in pattern.Matches(kind is PrivateField.Phone or PrivateField.Account or PrivateField.Card or PrivateField.Resident?scrub:s)){
                int start=m.Index,end=m.Index+m.Length;
                if(kind is PrivateField.Resident or PrivateField.License){
                    var n=m.Value;
                    if(!n.Any(char.IsDigit))continue;
                    if(kind==PrivateField.License){
                        // Compact numbers on their own need a license label or a separate OCR line.
                        if(s.Contains("계좌")&&Regex.IsMatch(s[..start],@"계좌(?:번호)?[:：]?[가-힣]{0,9}$"))continue;
                        if(n.All(char.IsLetterOrDigit)&&n.Length==12&&!n.Any(c=>c>='가'&&c<='힣')&&n.Length!=s.Length&&!s.Contains("면허"))continue;
                    }
                }
                if(kind==PrivateField.Account&&list.Any(v=>v.start<end&&v.end>m.Index&&v.kind is PrivateField.Phone or PrivateField.Card or PrivateField.Resident or PrivateField.License))continue;
                if(kind==PrivateField.Account&&s[..m.Index].EndsWith("여권번호"))continue;
                if(kind==PrivateField.Address&&m.Index>0&&s[m.Index-1]=='웹')continue;
                if(kind==PrivateField.Address){
                    foreach(var before in list.Where(v=>v.kind==PrivateField.Phone&&v.end>start&&v.end<end))start=before.end;
                    // Never carry a trailing unlabelled telephone number into the address.
                    foreach(var phone in list.Where(v=>v.kind==PrivateField.Phone&&v.start>m.Index&&v.start<end))end=phone.start;
                    var prior=list.FindIndex(p=>p.kind==kind&&m.Index<p.end&&p.start<end);
                    if(prior>=0){var p=list[prior];list[prior]=(kind,p.start,Max(p.end,end));continue;}
                }
                if(!list.Any(v=>v.kind==kind&&v.start<=m.Index&&v.end>=end))list.Add((kind,start,end));
            }
        }
        return list;
    }
    internal static bool Has(string text,PrivateField which)=>Ranges(Clean(text)).Any(x=>(x.kind&which)!=0);
    static readonly Regex Chunk=Rx(@"^(?:[0-9OIl*●×x+./·-]{1,16}|면허번호[:：]?|주민등록번호[:：]?|연락처[:：]?|전화번호[:：]?|성명[:：]?|이름[:：]?)$");
    // Windows sometimes reports each number group as a separate line object.
    // Reconnect only very close pieces on the same baseline, never other rows.
    internal static IEnumerable<OcrLine> Joined(Scan scan){
        var lines=scan.Lines.OrderBy(l=>l.Box.Top+l.Box.Height*.5).ToArray();
        for(int i=0;i<lines.Length;i++){
            var start=lines[i];var s=Clean(start.Text);
            if(!Chunk.IsMatch(s)||Has(s,PrivateField.All&~PrivateField.Account))continue;
            bool name=s.TrimEnd(':','：') is "성명" or "이름";
            double middle=start.Box.Top+start.Box.Height*.5,h=start.Box.Height;
            var box=start.Box;OcrLine? best=null;var words=new List<OcrWord>{new(s,start.Box)};
            for(int piece=1;piece<=4;piece++){
                var closest=double.PositiveInfinity;OcrLine? next=null;
                for(int j=Max(0,i-32);j<Min(lines.Length,i+33);j++){
                    var other=lines[j];var b=other.Box;
                    if(Abs(b.Top+b.Height*.5-middle)>.38*h||b.Height>h*1.8||b.Height<.32*h)continue;
                    double gap=b.Left-box.Right;
                    if(gap<-.12*h||gap>h*(piece==1&&NewLabel.IsMatch(s)?3.5:1.45)||gap>=closest||b.Right<=box.Right)continue;
                    closest=gap;next=other;
                }
                if(next==null)break;
                var part=Clean(next.Text);
                if(name?part.Length is <2 or >5||!part.All(c=>c>='가'&&c<='힣'):!Chunk.IsMatch(part)||NewLabel.IsMatch(part))break;
                s+=part;box.Union(next.Box);words.Add(new(part,next.Box));
                if(Ranges(s).Any(v=>v.start==0&&v.end==s.Length))best=new(s,box,words.ToArray());
            }
            if(best!=null)yield return best;
        }
    }
    // OCR may give one word for both "label" and "value". Only keep the
    // characters inside the match, using real word boundaries where available.
    static Rect ValueBox(OcrLine line,string s,PrivateField kind,int start,int end){
        var label=NewLabel.Match(s[start..end]);
        if(label.Success&&label.Length<end-start)start+=label.Length;
        if((kind&PrivateField.Numbers)!=0){
            while(start<end&&(s[start] is >= '가' and <= '힣' or ':' or '：' or '-' or '.'))start++;
            if(start>=end)return Rect.Empty;
        }
        if(start==0&&end==s.Length&&line.Words is not {Length:>0})return line.Box;
        var words=line.Words is {Length:>0}?line.Words:new[]{new OcrWord(s,line.Box)};
        Rect box=Rect.Empty;int offset=0;
        foreach(var word in words){
            var token=Clean(word.Text);int n=token.Length;
            int a=Max(0,start-offset),b=Min(n,end-offset);offset+=n;
            if(b<=a)continue;
            Rect w=word.Box;
            if(a!=0||b!=n){
                double Width(int count){
                    double total=0;
                    for(int k=0;k<count;k++)total+=token[k] switch{
                        >= '가' and <= '힣'=>1.78,':' or '.' or '·'=>.46,'-'=>.65,_=>1};
                    return total;
                }
                double step=w.Width/Width(n),left=w.Left+step*Width(a),right=w.Left+step*Width(b);
                w=new Rect(left,w.Top,right-left,w.Height);
            }
            box.Union(w);
        }
        return box;
    }
    internal static List<FoundField> Locate(Scan scan,PrivateField which){
        var result=new List<FoundField>();
        var merged=Joined(scan).ToArray();
        var licenses=merged.Where(m=>Has(m.Text,PrivateField.License)).Select(m=>m.Box).ToArray();
        foreach(var joined in merged)foreach(var r in Ranges(joined.Text)){
            if(r.kind==PrivateField.Account&&licenses.Any(a=>a.Contains(joined.Box)))continue;
            if((r.kind&which)!=0)result.Add(new(r.kind,ValueBox(joined,joined.Text,r.kind,r.start,r.end)));
        }
        for(int i=0;i<scan.Lines.Count;i++){
            var line=scan.Lines[i];
            var terms=line.Words;
            var text=new StringBuilder();
            if(terms!=null)for(int j=0;j<terms.Length;j++){
                string normalized=Clean(terms[j].Text);
                text.Append(normalized);
            }
            var s=text.Length==0?Clean(line.Text):text.ToString();
            bool address=false;
            foreach(var (kind,first,end) in Ranges(s)){
                if((which&kind)==0)continue;
                var box=ValueBox(line,s,kind,first,end);
                if(box.IsEmpty)continue;
                if(kind==PrivateField.Account&&licenses.Any(a=>a.Contains(box)))continue;
                if(kind==PrivateField.Address)address=true;
                if(!result.Any(a=>a.Field==kind&&a.Bounds==box))result.Add(new(kind,box));
            }
            if((which&PrivateField.Profile)!=0&&s.Length is >=2 and <=5&&s.All(c=>c>='가'&&c<='힣')&&!NewLabel.IsMatch(s)){
                // Only accept a bare name in a tightly aligned ID stack or after a name label.
                bool name=false;
                for(int k=Max(0,i-3);k<=Min(i+2,scan.Lines.Count-1);k++){
                    if(k==i)continue;
                    var a=scan.Lines[k];double h=Max(a.Box.Height,line.Box.Height);
                    if(Abs(a.Box.Left-line.Box.Left)>2*h||Abs(a.Box.Top-line.Box.Top)>h*3.5)continue;
                    var anchor=Clean(a.Text);
                    if(a.Box.Top<line.Box.Top&&(anchor is "성명" or "이름" or "성명:" or "이름:"||Has(anchor,PrivateField.License))||
                        a.Box.Top>line.Box.Top&&Has(anchor,PrivateField.Resident)){name=true;break;}
                }
                if(name)result.Add(new(PrivateField.Profile,line.Box));
            }
            if((which&PrivateField.Address)==0||i+1>=scan.Lines.Count)continue;
            var next=scan.Lines[i+1];var detail=Clean(next.Text);
            if(next.Box.Top<line.Box.Top||next.Box.Top-line.Box.Bottom>line.Box.Height*1.4||next.Box.Left>line.Box.Right+line.Box.Height*4||NewLabel.IsMatch(detail))continue;
            if((address&&Detail.IsMatch(detail))||(s is "주소" or "주소:" or "상세주소:" or "배송지:"&&detail.Length>3&&detail.Any(char.IsDigit)&&detail.Any(c=>c>='가'&&c<='힣')&&!Has(detail,PrivateField.Phone))){
                if(!Has(detail,PrivateField.Address))result.Add(new(PrivateField.Address,next.Box));
            }
        }
        return result;
    }
    internal static StackPanel Choices(PrivateField initial,Action<PrivateField> change,double width=264){
        PrivateField value=initial;
        var items=new UniformGrid{Columns=2};
        var buttons=new List<(Button B,PrivateField K,string Title)>();
        var state=Txt("",12,"#3560A3",true);
        void Refresh(){
            foreach(var (b,k,title) in buttons){
                bool yes=(value&k)!=0;
                b.Background=B(yes?"#E4F0FF":"#F2F3F6");
                b.Content=Row(Gap(Txt(yes?"✓":"○",14,yes?"#096BCC":"#8D93A1",true),7),
                    Gap(Txt(title,width<280?11.5:12.5,yes?"#064C9D":"#515766",yes),5));
                System.Windows.Automation.AutomationProperties.SetName(b,title+(yes?Tr(" 선택됨"):Tr(" 선택 안 됨")));
            }
            state.Text=Tr("개인정보   ")+buttons.Count(v=>(value&v.K)!=0);
        }
        foreach(var (kind,title) in Categories){
            var b=Btn("",()=>{value^=kind;Refresh();change(value);},title,"#F4F5F8",Ink,0,30);
            b.Padding=new Thickness(0);b.HorizontalContentAlignment=HorizontalAlignment.Left;
            buttons.Add((b,kind,title));items.Children.Add(Gap(b,2,2,2,2));
        }
        var all=Btn(Tr("전체"),()=>{value=PrivateField.All;Refresh();change(value);},Tr("모든 개인정보 항목 선택"),"#EDF1F8","#285EA5",45,25);
        var none=Btn(Tr("해제"),()=>{value=0;Refresh();change(value);},Tr("개인정보 항목 선택 해제"),"#EDF1F8","#425268",45,25);
        var numbers=Btn(Tr("번호만"),()=>{value=PrivateField.Numbers;Refresh();change(value);},Tr("개인정보 번호 5종만 선택"),"#DDEBFF","#175FBA",56,25);
        var header=new DockPanel();var actions=Row(numbers,Gap(all,4),Gap(none,4));DockPanel.SetDock(actions,Dock.Right);header.Children.Add(actions);header.Children.Add(state);
        var col=Col(Gap(header,3,1,2,5),items);col.Width=width;Refresh();return col;
    }
}
