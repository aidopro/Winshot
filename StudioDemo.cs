namespace Winshot;
// These are synthetic application screens. No capture of the user's desktop or documents.
internal static class StudioDemo {
    internal static BitmapSource Sheet(int step)=>Pixels.Render(1600,900,dc=>{
        const string paper="#FCFCFE",ink="#202337",muted="#767990",violet="#5C43D6";
        void Box(double x,double y,double w,double h,string c,double r=0)=>dc.DrawRoundedRectangle(B(c),null,new Rect(x,y,w,h),r,r);
        void Text(string s,int x,int y,int size,string c=ink,bool bold=false)=>dc.DrawText(Letters(s,size,B(c),bold),new(x,y));
        void Line(double x,double y,double x2,double y2,string c,double size=1)=>dc.DrawLine(Stroke(B(c),size),new(x,y),new(x2,y2));
        void Disc(int x,int y,int r,string c)=>dc.DrawEllipse(B(c),null,new(x,y),r,r);
        void Shape(string d,string c)=>dc.DrawGeometry(B(c),null,Geometry.Parse(d));
        Box(0,0,1600,900,paper);
        Shape("M46,57 L72,16 92,47 105,29 121,57Z",violet);
        Text("Voyage",136,18,29,ink,true);
        Text("내 여행      /      전라남도      /      여수",336,28,21,muted);
        Box(1276,17,102,47,"#EFEFF7",11);Text("공유",1306,26,21,ink,true);
        Box(1396,17,155,47,step==3?"#11866F":violet,11);Text(step==3?"저장 완료":"일정 저장",1428,25,21,"#FFFFFF",true);
        // The illustration is part of the sample trip planner's native WPF header.
        dc.PushClip(new RectangleGeometry(new Rect(49,88,1502,342),22,22));
        dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection{new(C("#635CA2"),0),new(C("#D297BD"),.31),new(C("#FFAE98"),.54),new(C("#FFD698"),.69),new(C("#EF9D9A"),1)},90),null,new Rect(48,88,1505,342));
        Disc(1175,258,113,"#20FFE3A0");Disc(1175,258,83,"#49FFD89F");Disc(1175,258,57,"#FFF1C0");
        Shape("M480,341 Q575,288 630,296 Q730,259 809,303 Q880,273 969,300 Q1000,292 1032,319 L1090,339Z","#A66F94");
        Shape("M1256,338 Q1315,300 1350,307 Q1441,248 1570,297 V353Z","#AC6589");
        dc.DrawRectangle(new LinearGradientBrush(C("#FAAC96"),C("#63589A"),90),null,new Rect(40,325,1520,107));
        var rng=new Random(16);
        for(int j=0;j<215;j++){
            double y=rng.Next(326,430);int x=rng.Next(540,1560);double r=Abs(x-1175);
            Line(x,y,x+rng.Next(5,36),y,r<30+(y-325)*.46?"#CBFFE2A1":r<150?"#61FFE5C2":"#33934E88",rng.Next(1,4));
        }
        Shape("M48,189 Q180,208 234,253 Q338,221 494,290 Q538,255 686,316 Q807,285 920,341 L48,349Z","#61548D");
        Shape("M48,222 Q148,212 284,273 Q390,240 572,325 Q669,319 733,345 Q796,342 870,366 L48,374Z","#3F396E");
        Shape("M1300,349 Q1395,315 1410,318 Q1496,260 1570,238 V354Z","#574679");
        Shape("M1270,396 Q1356,367 1406,361 Q1475,312 1556,292 V431 H1195Z","#302D56");
        Shape("M42,295 Q126,254 275,291 Q414,277 557,345 Q705,349 767,391 Q824,375 1054,446 H47Z","#25244F");
        for(int j=0;j<70;j++){
            int x=rng.Next(480,789),y=309+(int)((x-420)*.2);Box(x,y,rng.Next(2,6),3,"#CCFEE4A7");
        }
        // Suspension bridge
        Line(670,325,1118,328,"#544274",5);
        foreach(int x in new[]{798,994}){
            Line(x,254,x,346,"#493F6B",6);Line(x+9,254,x+9,346,"#493F6B",4);Line(x,270,x+9,270,"#493F6B",3);
            for(int i=-5;i<6;i++)Line(x+4,259,x+4+i*17,326,"#BF5A4771",1.45);
        }
        for(int j=0;j<3;j++)dc.DrawGeometry(null,Stroke(B("#DB302A4D"),2.5),Geometry.Parse($"M{645+j*40},75 Q1110,245 {1610+j*20},131"));
        void Cabin(int x,int y,double k){
            dc.PushTransform(new TranslateTransform(x,y));dc.PushTransform(new ScaleTransform(k,k));
            Line(0,0,0,28,"#272747",5);Line(-11,0,11,0,"#302B51",5);
            Box(-34,25,68,47,"#272444",10);Box(-29,31,58,26,"#F2B3AE",5);Box(-19,27,4,35,"#282746");Box(10,27,5,35,"#282746");Box(-30,60,60,8,"#C95A68",4);dc.Pop();dc.Pop();
        }
        Cabin(1368,173,.96);Cabin(1012,161,.58);
        dc.DrawRectangle(new LinearGradientBrush(C("#D61E1A43"),C("#00292754"),0),null,new Rect(48,88,810,342));
        Text("Y E O S U      /      S O U T H    K O R E A",109,147,19,"#FBDABD",true);
        Text("여수, 바다를 걷다",105,190,66,"#FFFFFF",true);
        Text("당일 여행      ·      6명      ·      자유 일정",112,312,25,"#FFEBE2");
        dc.Pop();
        Text("여행 일정",55,464,34,ink,true);Box(253,468,108,42,"#EFECFE",17);Text("DAY   1",273,473,20,violet,true);
        Text("목록 보기      /      지도 보기",1282,477,21,muted,true);
        string[] when=["09:30","11:00","14:30"],place=["여수엑스포역","오동도","돌산공원"],what=["기차역 앞에서 만나기","동백숲 산책","바다 전망대 관람"];
        for(int i=0;i<3;i++){
            int y=538+105*i;bool picked=step==i+1&&step<3;
            Box(50,y,1500,94,picked?"#EBE9FF":"#F2F3F9",14);
            Disc(107,y+47,23,picked?violet:"#E0DFF8");Text((i+1).ToString(),100,y+30,23,picked?"#FFFFFF":violet,true);
            Text(when[i],171,y+24,30,ink,true);Line(333,y+20,333,y+74,"#DADBE7",2);Text(place[i],389,y+24,30,ink,true);
            Text(what[i],850,y+29,25,"#585D77");Text(i==0&&step==1?"복사됨":i==1&&step==2?"붙여넣음":"···",1372,y+27,23,violet,true);
        }
    });
    internal static void Generate(string dir,string wave){
        var path=Path.Combine(dir,"Yeosu.mp4");
        using var writer=Media.Run(["-f","rawvideo","-pix_fmt","bgra","-video_size","1600x900","-framerate","15","-i","pipe:0",
            "-i",wave,"-af","apad","-t","7.6","-c:v","libx264","-crf","15","-pix_fmt","yuv420p","-c:a","aac","-movflags","+faststart",path]);
        var log=writer.StandardError.ReadToEndAsync();
        var screens=Enumerable.Range(0,4).Select(i=>Pixels.Read(Sheet(i))).ToArray();
        using(var input=writer.StandardInput.BaseStream)for(int i=0;i<114;i++)input.Write(screens[i<26?0:i<54?1:i<89?2:i<108?3:0]);
        writer.WaitForExit();if(writer.ExitCode!=0)throw new IOException(log.Result);
        PointerTrack.Write(path,[
            new(0,.51,.42),new(.63,.43,.54),new(1.13,.352,.65),new(1.32,.352,.65,1),new(1.74,0,0,10),
            new(2.15,.352,.65),new(2.59,.46,.7),new(3.12,.55,.767),new(3.3,.55,.767,1),new(3.6,0,0,11),
            new(4.23,.55,.767),new(4.55,.64,.66),new(4.99,.78,.32),new(5.45,.91,.05),new(5.82,.91,.05,1),
            new(5.94,0,0,13),new(6.55,.91,.05),new(7.16,.71,.23),new(7.5,.69,.25,4)]);
    }
}
