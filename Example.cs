namespace Winshot;
internal static class Example {
    // A self-contained rehearsal image. No desktop content or remote assets required.
    public static Document Make(){
        var bmp=Pixels.Render(1180,720,dc=>{
            dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection{new(C("#306CD4"),0),new(C("#35BABB"),.35),new(C("#FFCA70"),.73),new(C("#EA6C98"),1)},29),null,new Rect(0,0,1180,720));
            for(int i=28;i>0;i--){var r=new Rect(78-i,70-i,1024+2*i,599+2*i);dc.DrawRoundedRectangle(B("#03222C51"),null,r,30+i,30+i);}
            dc.DrawRoundedRectangle(Brushes.White,null,new Rect(78,54,1024,612),24,24);
            void Words(string s,double x,double y,double h,string ink=Ink,bool bold=false)=>dc.DrawText(Letters(s,h,B(ink),bold),new(x,y));
            void Rule(double y)=>dc.DrawLine(Stroke(B("#DFE7EF"),1.5),new(124,y),new(1056,y));
            Words("WINSHOT    /    연습용 문서",128,91,18,"#2369C8",true);
            Words("여수 여행 일정표",124,124,43,Ink,true);
            Words("당일 여행   ·   6명",865,146,21,Muted,true);Rule(211);
            Words("시간",135,231,18,Muted,true);Words("장소",342,231,18,Muted,true);Words("일정",709,231,18,Muted,true);
            var items=new[]{("09:30","여수엑스포역","역 앞에서 만나요"),("11:00","오동도","동백숲 산책"),("14:30","돌산공원","바다 전망대 관람")};
            for(int i=0;i<items.Length;i++){
                var t=items[i];int y=280+i*87;
                Words(t.Item1,134,y,29,Ink,true);Words(t.Item2,340,y,28,Ink,true);Words(t.Item3,708,y+2,24,"#41516B");Rule(y+66);
            }
            dc.DrawRoundedRectangle(B("#EDF4FD"),null,new Rect(124,556,932,72),11,11);
            Words("예약 연락처",150,575,23,"#324866",true);Words("010-0000-0000",340,573,25,Ink,true);
            Words("travel@example.com",730,575,23,Muted);
        });
        var doc=new Document(bmp,true);
        doc.Add(new Mark(Tool.Number,new(282,301),new(330,301),C(Accent),5,"1"));
        doc.Add(new Mark(Tool.Arrow,new(627,331),new(461,383),C("#EE4C42"),7));
        doc.Add(new Mark(Tool.Rectangle,new(323,355),new(458,418),C("#EE4C42"),4));
        doc.Add(new Mark(Tool.Marker,new(708,476),new(907,476),C("#FFD327"),6,PathPoints:[new(708,476),new(907,476)]));
        return doc;
    }
}
