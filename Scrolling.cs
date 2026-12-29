namespace Winshot;

// Match only changing areas. Keep the upper part of the previous capture and the
// lower part of the new one so that fixed toolbars appear only at the ends.
sealed class ScrollJoin(bool sideways=false){
    readonly List<(BitmapSource img,int start,int cut)> pieces=[];
    byte[]? previous;
    int width,height;
    public int Count=>pieces.Count;
    public int Length=>Count==0?0:pieces[^1].start+(sideways?width:height);
    public int LastShift {get;private set;}
    public enum Result { First, More, Same, NoMatch, Limit }
    public Result Add(BitmapSource img){
        if(Count==0){
            width=img.PixelWidth;height=img.PixelHeight;previous=Pixels.Read(img);
            pieces.Add((img,0,0));return Result.First;
        }
        if(img.PixelWidth!=width||img.PixelHeight!=height)throw new InvalidOperationException(Tr("화면 크기가 바뀌었습니다."));
        int h=sideways?width:height,w=sideways?height:width;
        int rowStep=sideways?4:width*4,pixelStep=sideways?width*4:4;
        var now=Pixels.Read(img);
        int n=Min(76,w-4);
        if(n<4||h<30)return Result.NoMatch;
        var active=new List<int>();var changes=new int[h];
        int varied=0;
        for(int j=0;j<n;j++){
            int offset=((j+1)*w/(n+1))*pixelStep,count=0;
            for(int y=0;y<h;y++){
                int k=offset+y*rowStep;
                if(Abs(now[k+1]-previous![k+1])+Abs(now[k]-previous[k])+Abs(now[k+2]-previous[k+2])>34){changes[y]++;count++;}
            }
            if(count>=Max(3,h/75)){active.Add(offset);varied+=count;}
        }
        if(active.Count<2||varied<Max(30,h/5))return Result.Same;
        int top=Array.FindIndex(changes,c=>c>=2),end=Array.FindLastIndex(changes,c=>c>=2)+1;
        if(end-top<Max(30,h/6))return Result.NoMatch;
        int maxDelta=end-top-Max(22,(end-top)/6);
        int best=0;double cost=double.MaxValue;
        int stepY=Max(1,(end-top)/145),stepX=Max(1,active.Count/24);
        for(int delta=1;delta<maxDelta;delta++){
            long diff=0,information=0;int num=0;
            for(int y=top;y<end-delta;y+=stepY){
                if(changes[y]==0&&changes[y+delta]==0)continue;
                for(int x=0;x<active.Count;x+=stepX){
                    int o=y*rowStep+active[x],p=o+delta*rowStep;
                    int mismatch=Abs(now[o]-previous![p])+Abs(now[o+1]-previous[p+1])+Abs(now[o+2]-previous[p+2]);
                    int movement=Abs(now[o]-previous[o])+Abs(now[o+1]-previous[o+1])+Abs(now[o+2]-previous[o+2]);
                    diff+=Min(mismatch,195);information+=Min(movement,195);num++;
                }
            }
            if(num<12||information<Max(850,num*4L))continue;
            double candidate=(double)diff/information+.022*delta/h;
            if(candidate<cost){cost=candidate;best=delta;}
        }
        if(best==0||cost>.32)return Result.NoMatch;
        if(Length+best>30000||(long)(Length+best)*w>42000000||(long)(Count+1)*width*height>56000000)return Result.Limit;
        var last=pieces[^1];
        int cut=last.start+top+best+(end-top-best)/2;
        if(cut<=last.cut)return Result.NoMatch;
        pieces.Add((img,last.start+best,cut));previous=now;LastShift=best;
        return Result.More;
    }
    public void Back(){
        if(Count<2)return;pieces.RemoveAt(Count-1);previous=Pixels.Read(pieces[^1].img);
    }
    public BitmapSource ResultImage(){
        if(Count==0)throw new InvalidOperationException(Tr("아직 캡처한 화면이 없습니다."));
        return Pixels.Render(sideways?Length:width,sideways?height:Length,dc=>{
            for(int i=0;i<Count;i++){
                var item=pieces[i];int next=i+1==Count?Length:pieces[i+1].cut;
                dc.PushClip(new RectangleGeometry(sideways?new Rect(item.cut,0,next-item.cut,height):new Rect(0,item.cut,width,next-item.cut)));
                dc.DrawImage(item.img,new Rect(sideways?item.start:0,sideways?0:item.start,width,height));dc.Pop();
            }
        });
    }
}
sealed class ScrollWindow:Window{
    readonly Hub hub;readonly DRect area;
    readonly TextBlock info=Txt(Tr("준비 중"),13,"#D8E6F5",true);
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(280)};
    readonly Image sample=new(){Width=62,Height=58,Stretch=Stretch.Uniform};
    readonly Button axis,pause;
    ScrollJoin join=new();bool working,done,paused,horizontal;
    int direction; // 0 automatic, 1 vertical, 2 horizontal
    BitmapSource? first;
    int misses;
    public ScrollWindow(Hub hub,DRect r){
        this.hub=hub;area=r;Title=Tr("Winshot  ·  스크롤 캡처");WindowStyle=WindowStyle.None;
        Topmost=true;ShowActivated=false;ResizeMode=ResizeMode.NoResize;SizeToContent=SizeToContent.WidthAndHeight;
        WindowStartupLocation=WindowStartupLocation.Manual;Left=SystemParameters.WorkArea.Right-432;Top=SystemParameters.WorkArea.Top+15;
        axis=Btn(Tr("자동 ↕"),Axis,Tr("방향 설정 · 자동 / 세로 / 가로"),Slate,"#FFFFFF",65,30);
        pause=Btn(Tr("일시정지"),Pause,"",Slate,"#FFFFFF",69,30);
        var header=Row(Glyph("Scroll","#69ADFF"),Gap(info,8));Drag(this,header);
        var controls=Row(axis,Gap(pause,5),Gap(Btn(Tr("취소"),Close,"",Slate,"#FFFFFF",48,30),5),
            Gap(Btn(Tr("완료"),Finish,"Ctrl + Alt + End",Accent,"#FFFFFF",61,30),5));
        var wrap=Box(Row(sample,Gap(Col(header,Gap(controls,0,9)),12)),13,Dark);
        Content=wrap;Drag(this,sample);
        SourceInitialized+=(_,_)=>Desktop.SetWindowDisplayAffinity(new WindowInteropHelper(this).Handle,0x11);
        timer.Tick+=(_,_)=>Tick();
        Loaded+=(_,_)=>{info.Text=Tr("본문을 천천히 스크롤하세요.");timer.Start();};
        Closed+=(_,_)=>{timer.Stop();hub.Joining=null;if(!done)hub.Bring();};
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape)Close();else if(e.Key==Key.Return)Finish();};
    }
    void Axis(){
        if(working||join.Count>1)return;
        direction=(direction+1)%3;horizontal=direction==2;
        axis.Content=direction switch{0=>Tr("자동 ↕"),1=>Tr("세로 ↓"),_=>Tr("가로 →")};
        join=new(horizontal);first=null;misses=0;info.Text=Tr("본문을 천천히 스크롤하세요.");
    }
    internal ScrollJoin.Result Append(BitmapSource bmp){
        if(join.Count==0)first=bmp;
        var next=join.Add(bmp);
        if(direction==0 && join.Count==1 && first!=null && next==ScrollJoin.Result.NoMatch){
            var right=new ScrollJoin(true);right.Add(first);
            if(right.Add(bmp)==ScrollJoin.Result.More){join=right;horizontal=true;next=ScrollJoin.Result.More;}
        }
        if(join.Count>=2)first=null;
        return next;
    }
    internal bool Horizontal=>horizontal;
    void Pause(){paused=!paused;pause.Content=paused?Tr("계속"):Tr("일시정지");if(paused)info.Text=Tr("일시정지");else info.Text=Tr("스크롤을 계속하세요.");}
    async void Tick(){
        if(working||done||paused)return;working=true;
        try{
            var result=await Task.Run(()=>{var bmp=Desktop.Capture(area);return (Append(bmp),bmp);});
            if(!IsVisible)return;
            switch(result.Item1){
                case ScrollJoin.Result.First:info.Text=Tr("본문을 천천히 스크롤하세요.");sample.Source=result.bmp;break;
                case ScrollJoin.Result.More:axis.Content=horizontal?Tr("가로 →"):Tr("세로 ↓");axis.IsEnabled=false;misses=0;info.Text=Trf("{0}장  ·  {1:N0} px   (+{2})",join.Count,join.Length,join.LastShift);sample.Source=result.bmp;break;
                case ScrollJoin.Result.NoMatch:if(++misses>=2)info.Text=Tr("겹치도록 조금 되돌려 주세요.");break;
                case ScrollJoin.Result.Limit:timer.Stop();info.Text=Tr("크기 한도입니다. 완료를 누르세요.");break;
            }
        }catch(Exception e){timer.Stop();Msg(e.Message,this);}finally{working=false;if(done&&IsVisible)Complete();}
    }
    public void Finish(){if(done)return;done=true;timer.Stop();if(!working)Complete();}
    void Complete(){
        try{if(join.Count==0)join.Add(Desktop.Capture(area));var image=join.ResultImage();Close();hub.ShowEditor(new Document(image,true));}
        catch(Exception ex){done=false;Msg(ex.Message,this);Close();}
    }
}
