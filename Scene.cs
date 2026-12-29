namespace Winshot;

// Zoom intervals and mask intervals always refer to seconds in the source file.
// Trimming and splitting never change the focus coordinates or pointer clock.
internal sealed record ZoomCue(double From,double To,double X=.5,double Y=.5,double Level=2,
    double Attack=.55,double Release=.45,bool Follow=false,bool Auto=false){
    public bool Valid()=>From>=0&&To>From&&double.IsFinite(To)&&X is >=0 and <=1&&Y is >=0 and <=1&&
        Level is >=1.2 and <=5&&Attack is >=0 and <=2.5&&Release is >=0 and <=2.5;
    public bool Intersects(ZoomCue b)=>b.From<To&&b.To>From;
    public static (double enter,double exit) Ramps(int speed)=>speed switch{0=>(.95,.8),2=>(.26,.22),_=>(.55,.45)};
    public static ZoomCue[] Suggest(EditClip clip,PointerTrack track,SceneLook look){
        var keep=(clip.Moves??[]).Where(m=>!m.Auto).ToList();
        var actions=track.Activity.Where(p=>p.Time>=clip.Start&&p.Time<clip.End).ToArray();
        var (a,b)=Ramps(look.Transition);
        int i=0;
        while(i<actions.Length){
            var first=actions[i];var last=first;
            double left=first.X,right=left,top=first.Y,bottom=top;
            while(++i<actions.Length&&actions[i].Time-last.Time<=2.4){
                last=actions[i];left=Min(left,last.X);right=Max(right,last.X);
                top=Min(top,last.Y);bottom=Max(bottom,last.Y);
            }
            double from=Max(clip.Start,first.Time-.7),to=Min(clip.End,last.Time+1.5);
            double level=Min(look.Level,Max(1.25,1/(Max(right-left,bottom-top)+.18)));
            var suggested=new ZoomCue(from,to,first.X,first.Y,Round(level,2),a,b,true,true);
            if(to-from>=.3&&!keep.Any(q=>q.Intersects(suggested)))keep.Add(suggested);
        }
        return keep.OrderBy(x=>x.From).ToArray();
    }
}
internal sealed record SceneLook(
    bool Frame=false,int Back=0,int Style=1,string Color="#162B50",string? MediaPath=null,
    int Padding=8,int Radius=18,int Shadow=45,bool Edge=true,int Blur=0,int Aspect=0,
    bool Show=true,int Shape=0,double Size=1.5,int Smooth=48,int Trail=0,int Sway=14,
    int Click=1,string Accent="#FF623D",bool Bounce=true,bool Idle=false,double Delay=2,bool Typing=false,
    double Level=2,int Transition=1,bool Connect=true,int BlurMotion=26,int Tightness=65,
    double MotionSpeed=1,int Shutter=38,bool Keys=true,int KeyCorner=7,double KeySize=1,double KeyHold=1.4,bool KeyLight=false,
    bool Camera=true,int CamCorner=8,int CamSize=21,bool CamCircle=true,bool Mirror=false,bool Shrink=true,
    int CaptionSize=100,int CaptionPlace=2,bool CaptionLight=false){
    public static readonly SceneLook Default=new();
    public void Validate(){
        static bool Hex(string? s)=>s!=null&&Regex.IsMatch(s,@"\A#[\da-fA-F]{6}\z");
        if(Back is <0 or >4||Style<1||Style>=Pixels.Styles.Length||!Hex(Color)||!Hex(Accent)||
            Padding is <0 or >35||Radius is <0 or >64||Aspect is <0 or >5||Shape is <0 or >2||
            !(Size is >=.5 and <=4)||Click is <0 or >3||!(Delay is >=.5 and <=10)||!(Level is >=1.2 and <=5)||
            !(MotionSpeed is >=.25 and <=3)||Shutter is <5 or >120||KeyCorner is <0 or >8||!(KeySize is >=.5 and <=2)||
            !(KeyHold is >=.3 and <=5)||CamCorner is <0 or >8||CamSize is <10 or >48||CaptionSize is <60 or >180||CaptionPlace is <0 or >2||
            Transition is <0 or >2||new[]{Shadow,Blur,Smooth,Trail,Sway,BlurMotion,Tightness}.Any(v=>v<0||v>100))
            throw new IOException(Tr("배경, 포인터, 줌 설정 범위를 확인하세요."));
        if(MediaPath!=null&&(!Path.IsPathFullyQualified(MediaPath)||MediaPath.StartsWith('\\')||MediaPath.StartsWith('/')))
            throw new IOException(Tr("배경에는 로컬 파일만 사용할 수 있습니다."));
        if(Frame&&Back>=2&&!File.Exists(MediaPath))throw new IOException(Tr("배경 이미지나 동영상을 찾을 수 없습니다. ")+MediaPath);
    }
    public (int w,int h) Canvas(int w,int h){
        double ratio=Aspect switch{1=>16d/9,2=>9d/16,3=>1,4=>4d/3,5=>.8,_=>w/(double)h};
        if(Aspect==0)return(w,h);
        var side=Max(w,h);
        return ratio>=1?(side,(int)Round(side/ratio)):((int)Round(side*ratio),side);
    }
}
internal readonly record struct CameraState(double Level,double X,double Y){
    public static CameraState Flat=>new(1,.5,.5);
    public static CameraState Mix(CameraState a,CameraState b,double u)=>new(a.Level+(b.Level-a.Level)*u,a.X+(b.X-a.X)*u,a.Y+(b.Y-a.Y)*u);
}
internal sealed class Motion {
    readonly SceneLook look;
    readonly ZoomCue[] moves;
    readonly PointerTrack points;
    public Motion(EditClip c,SceneLook style,PointerTrack pointer){
        look=style;points=pointer;moves=(c.Moves??[]).OrderBy(m=>m.From).ToArray();
    }
    static double Ease(double t){t=Clamp(t,0,1);return t*t*t*(t*(6*t-15)+10);}
    CameraState Focus(ZoomCue cue,double t){
        double x=cue.X,y=cue.Y;
        if(cue.Follow){
            // A bounded, symmetric sample window gives the same motion on a seek,
            // after a speed change and when all frames are rendered in sequence.
            double span=(.06+.65*(1-look.Tightness*.01))/look.MotionSpeed,sum=0,px=0,py=0;
            for(int a=-6;a<=6;a++){
                var p=points.Focus(Clamp(t+span*(a/6d),cue.From,cue.To));if(p==null)continue;
                double weight=7-Abs(a);
                px+=p.X*weight;py+=p.Y*weight;sum+=weight;
            }
            if(sum>0){x=px/sum;y=py/sum;}
            if(points.Focus(t) is PointerDot actual){
                double limit=.39/cue.Level;
                x=Clamp(x,actual.X-limit,actual.X+limit);y=Clamp(y,actual.Y-limit,actual.Y+limit);
            }
        }
        return new(cue.Level,x,y);
    }
    double In(ZoomCue c)=>Min((c.To-c.From)*.45,c.Attack/look.MotionSpeed);
    double Out(ZoomCue c)=>Min((c.To-c.From)*.45,c.Release/look.MotionSpeed);
    bool Joined(int i)=>look.Connect&&i>=0&&i+1<moves.Length&&moves[i+1].From-moves[i].To<=.8;
    public CameraState At(double time){
        int left=0,right=moves.Length;
        while(left<right){int mid=(left+right)/2;if(moves[mid].To<time)left=mid+1;else right=mid;}
        if(left>=moves.Length)return CameraState.Flat;
        var m=moves[left];
        for(int i=left-1;i<=left;i++)if(Joined(i)){
            var a=moves[i];var b=moves[i+1];
            double from=a.To-Out(a),to=b.From+In(b);
            if(time>=from&&time<=to)
                return CameraState.Mix(Focus(a,from),Focus(b,to),Ease((time-from)/Max(.001,to-from)));
        }
        if(time<m.From)return CameraState.Flat;
        double k=1;
        if(!Joined(left-1)&&In(m)>0)k=Min(k,Ease((time-m.From)/In(m)));
        if(!Joined(left)&&Out(m)>0)k=Min(k,Ease((m.To-time)/Out(m)));
        var focus=Focus(m,time);
        return focus with{Level=1+(m.Level-1)*k};
    }
}
