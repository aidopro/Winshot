namespace Winshot;

// All coordinates are relative to the selected rectangle. The recorder has no
// keyboard hook. Presentation cues are fixed command IDs, never text, and opt-in per MP4 take.
internal record PointerDot(double Time,double X,double Y,int Event=0){
    public bool Valid()=>double.IsFinite(Time)&&Time>=0&&X is >=0 and <=1&&Y is >=0 and <=1&&(Event is >=0 and <=4||(Event is 5 or 6 or 7 or 8||Shortcut.IsCommand(Event))&&X==0&&Y==0);
}
internal sealed class PointerTrack {
    public readonly PointerDot[] Dots,Clicks,Activity,Commands;
    // Event 5 marks a live effect already present in the pixels of this recording.
    public readonly bool Baked;
    public readonly bool Zoomed;
    internal PointerTrack(PointerDot[] points,bool baked=false,bool zoomed=false){
        Zoomed=zoomed||points.Any(p=>p.Event==8);
        Baked=baked||points.Any(p=>p.Event==5);
        Commands=points.Where(p=>Shortcut.IsCommand(p.Event)).ToArray();
        Dots=points.Where(p=>p.Event is 0 or 1 or 2 or 4).ToArray();Clicks=points.Where(p=>p.Event is 1 or 2).ToArray();
        Activity=points.Where(p=>p.Event is 1 or 2 or 3).ToArray();
    }
    // Paired presenter marks (6/7) share the same media clock as clicks.
    // An unfinished interval ends at Stop, including when the take is resumed.
    internal static WorkRange[] Sections(PointerDot[] source,double duration){
        List<WorkRange> result=[];double? start=null;
        void Finish(double end){
            if(start is double a&&end-a>=.09999)result.Add(new(a,end,Tr("녹화 구간 ")+(result.Count+1)));
            start=null;
        }
        foreach(var d in source){
            if(d.Event==6)start=d.Time;
            else if(d.Event==7)Finish(Min(duration,d.Time));
        }
        Finish(duration);return result.ToArray();
    }
    public static int Before(PointerDot[] list,double time){
        int left=0,right=list.Length;
        while(left<right){int mid=(left+right)>>1;if(list[mid].Time<=time)left=mid+1;else right=mid;}
        return left-1;
    }
    internal PointerDot? Position(double t,double smoothing){
        int index=Before(Dots,t);if(index<0||Dots[index].Event==4)return null;
        var dot=Dots[index];
        if(index+1<Dots.Length&&Dots[index+1].Event!=4){
            var b=Dots[index+1];double k=Clamp((t-dot.Time)/Max(.0001,b.Time-dot.Time),0,1);
            dot=dot with{X=dot.X+(b.X-dot.X)*k,Y=dot.Y+(b.Y-dot.Y)*k};
        }
        if(smoothing<=0)return dot;
        int nearest=Before(Clicks,t+.09);
        if(nearest>=0&&Abs(Clicks[nearest].Time-t)<.09)return dot;
        double width=.17*smoothing,x=dot.X,y=dot.Y,sum=1;
        for(int i=Max(0,Before(Dots,t-width));i<Dots.Length&&Dots[i].Time<=t+width;i++){
            var sample=Dots[i];if(sample.Event==4||Abs(sample.X-dot.X)+Abs(sample.Y-dot.Y)>.45)continue;
            double weight=Max(0,1-Abs(sample.Time-t)/width);
            x+=weight*sample.X;y+=weight*sample.Y;sum+=weight;
        }
        return dot with{X=x/sum,Y=y/sum};
    }
    public PointerDot? Focus(double t){
        int i=Before(Activity,t);
        if(i>=0&&Activity[i].Event==3&&t-Activity[i].Time<.7)return Activity[i];
        return Position(t,.9);
    }
    public static string FileAt(string path)=>path+".winptr";
    const int Magic=0x32505357;
    // A ZIP round trip changes the timestamp. Check the actual media instead.
    static long Signature(string file){
        using var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        int count=(int)Min(input.Length,32768);
        var sample=new byte[count*2];input.ReadExactly(sample,0,count);
        input.Position=input.Length-count;input.ReadExactly(sample,count,count);
        return BitConverter.ToInt64(System.Security.Cryptography.SHA256.HashData(sample),0);
    }
    internal static void Write(string path,IReadOnlyList<PointerDot> dots){
        var f=new FileInfo(path);
        string tmp=Media.Temporary(path,".winptr");
        try{
            using(var b=new BinaryWriter(new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))){
                b.Write(Magic);b.Write(f.Length);b.Write(Signature(path));b.Write(dots.Count);
                foreach(var p in dots){b.Write(p.Time);b.Write((float)p.X);b.Write((float)p.Y);b.Write((byte)p.Event);}
            }
            File.Move(tmp,FileAt(path),true);
        }finally{Media.Remove(tmp);}
    }
    internal static PointerDot[] Read(string path){
        if(!File.Exists(FileAt(path)))return [];
        try{
            var f=new FileInfo(path);
            using var b=new BinaryReader(File.OpenRead(FileAt(path)));
            if(b.ReadInt32()!=Magic||b.ReadInt64()!=f.Length||b.ReadInt64()!=Signature(path))return [];
            int n=b.ReadInt32();if(n<0||n>2000000||b.BaseStream.Length!=24L+n*17L)return [];
            var items=new PointerDot[n];double t=0;
            for(int i=0;i<n;i++){
                var p=new PointerDot(b.ReadDouble(),b.ReadSingle(),b.ReadSingle(),b.ReadByte());
                if(!p.Valid()||p.Time<t)return [];
                items[i]=p;t=p.Time;
            }
            return items;
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){return [];}
    }
    internal PointerTrack With(PointerDot[]? extra)=>extra is {Length:>0}?new(Dots.Concat(Activity.Where(p=>p.Event==3)).Concat(Commands).Concat(extra).OrderBy(p=>p.Time).ToArray(),Baked,Zoomed):this;
    public static PointerTrack For(EditClip c)=>new PointerTrack(Read(c.Source.Path)).With(c.Dots);
}

internal sealed class PointerRecorder : IDisposable {
    [StructLayout(LayoutKind.Sequential)]
    struct GUI {public int size,flags; public nint active,focus,capture,menu,move,caret;public int left,top,right,bottom;}
    [DllImport("user32.dll")]static extern bool GetGUIThreadInfo(uint id,ref GUI g);
    [DllImport("user32.dll")]static extern bool ClientToScreen(nint window,ref System.Drawing.Point point);
    [DllImport("user32.dll")]static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int mouseButton);
    readonly List<PointerDot> dots=[];
    readonly object gate=new();
    readonly DRect area;
    readonly Stopwatch watch=Stopwatch.StartNew();
    readonly System.Threading.Timer timer;
    bool stopped,inside;
    int buttons;
    System.Drawing.Point? prior,caret;
    double lastCaret=-1;
    readonly Action<string>? showCommand;
    int lastCommand;
    [DllImport("user32.dll")]static extern bool GetWindowRect(nint hwnd,out WinRect rect);
    [StructLayout(LayoutKind.Sequential)]struct WinRect{public int l,t,r,b;}
    internal static bool OnControl(nint hwnd,System.Drawing.Point p)=>
        hwnd!=0&&GetWindowRect(hwnd,out var bar)&&p.X>=bar.l&&p.X<bar.r&&p.Y>=bar.t&&p.Y<bar.b;
    readonly Action<System.Drawing.Point,int>? clicked;
    readonly nint exclude;
    public bool Mark(bool opening){
        lock(gate){
            if(stopped||dots.Count>=2000000)return false;
            dots.Add(new(watch.Elapsed.TotalSeconds,0,0,opening?6:7));return true;
        }
    }
    public PointerRecorder(DRect box,Action<string>? presenter=null,bool burned=false,Action<System.Drawing.Point,int>? onClick=null,nint excludeWindow=0,bool zoomed=false){
        exclude=excludeWindow;
        clicked=onClick;
        if(burned)dots.Add(new(0,0,0,5));
        if(zoomed)dots.Add(new(0,0,0,8));
        showCommand=presenter;
        area=box;buttons=MouseButtons();timer=new(_=>Sample(),null,0,12);
    }
    static int MouseButtons()=>(GetAsyncKeyState(1)<0?1:0)|(GetAsyncKeyState(2)<0?2:0);
    void Sample(){
        lock(gate){
            if(stopped||dots.Count>=2000000)return;
            double t=watch.Elapsed.TotalSeconds;
            void Add(System.Drawing.Point p,int kind)=>dots.Add(new(t,(p.X-area.X)/(double)area.Width,(p.Y-area.Y)/(double)area.Height,kind));
            int now=MouseButtons(),pressed=now&~buttons;buttons=now;
            if(GetCursorPos(out var p)&&area.Contains(p)&&
                !OnControl(exclude,p)){
                if(!inside||prior!=p||pressed>0){
                    if(inside&&prior.HasValue&&p!=prior.Value&&dots.Count>0&&t-dots[^1].Time>.08){
                        var old=prior.Value;
                        dots.Add(new(t-.012,(old.X-area.X)/(double)area.Width,(old.Y-area.Y)/(double)area.Height));
                    }
                    Add(p,pressed==0?0:pressed==2?2:1);
                    if(pressed!=0)clicked?.Invoke(p,pressed);
                }
                prior=p;inside=true;
            }else if(inside){dots.Add(new(t,0,0,4));inside=false;prior=null;}
            // A change of the visible Windows text insertion point is only a hint.
            var g=new GUI{size=Marshal.SizeOf<GUI>()};
            if(!GetGUIThreadInfo(0,ref g)){caret=null;return;}
            if(showCommand!=null){
                // Presenter mode is restricted to a foreground window in the recorded area.
                var active=g.active!=0&&GetWindowRect(g.active,out var r)&&area.IntersectsWith(DRect.FromLTRB(r.l,r.t,r.r,r.b));
                int command=active?Shortcut.PresentationCommand():0;
                if(command!=0&&command!=lastCommand){
                    dots.Add(new(t,0,0,command));showCommand(Shortcut.Name(command));
                }
                lastCommand=command;
            }
            if(g.caret==0){caret=null;return;}
            var q=new System.Drawing.Point(g.left,g.bottom);
            if(!ClientToScreen(g.caret,ref q)||!area.Contains(q)){caret=null;return;}
            if(caret.HasValue&&caret.Value!=q&&t-lastCaret>.20){Add(q,3);lastCaret=t;}
            caret=q;
        }
    }
    public void Dispose(){lock(gate){if(stopped)return;stopped=true;timer.Dispose();watch.Stop();}}
    public void Save(string path,double duration){
        Dispose();
        // Match the first frame and last captured sample to the actual muxed clock.
        double k=Clamp(duration/Max(.001,watch.Elapsed.TotalSeconds),.85,1.15);
        PointerTrack.Write(path,dots.Select(d=>d with{Time=Min(duration,d.Time*k)}).ToArray());
    }
}
