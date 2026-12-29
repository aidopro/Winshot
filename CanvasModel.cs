namespace Winshot;

enum Tool {Select,Pen,Line,Arrow,Rectangle,Ellipse,Marker,Text,Number,Mosaic,Blur,Mask,Spot,Loupe,Stamp,Pick,Measure,Picture}
record Mark(Tool Kind,Point A,Point Z,Color Color,double Width,string Label="",Point[]? PathPoints=null,int Mode=0,BitmapSource? Picture=null,int Lettering=1,int Align=0) {
    public Rect Bounds=>Kind switch {
        Tool.Text or Tool.Stamp=>TextBounds(),
        Tool.Number=>Rect.Union(new Rect(A.X-Radius,A.Y-Radius,Radius*2,Radius*2),Z),
        Tool.Loupe=>new Rect(A.X-Max(22,(Z-A).Length),A.Y-Max(22,(Z-A).Length),Max(44,2*(Z-A).Length),Max(44,2*(Z-A).Length)),
        Tool.Pen or Tool.Marker when PathPoints?.Length>0=>new Rect(new Point(PathPoints.Min(p=>p.X),PathPoints.Min(p=>p.Y)),new Point(PathPoints.Max(p=>p.X),PathPoints.Max(p=>p.Y))),
        _=>new Rect(A,Z)
    };
    public double Radius=>Max(15,Width*4.5);
    public double FontSize=>Max(12,Width*(Kind==Tool.Text?5.5:10));
    public FormattedText Typeset(Brush brush){
        var t=Letters(Label,FontSize,brush,(Lettering&1)!=0);
        if((Lettering&2)!=0)t.SetFontStyle(FontStyles.Italic);
        if((Lettering&12)!=0){
            var lines=new TextDecorationCollection();
            if((Lettering&4)!=0)lines.Add(TextDecorations.Underline[0]);
            if((Lettering&8)!=0)lines.Add(TextDecorations.Strikethrough[0]);
            t.SetTextDecorations(lines);
        }
        if(Align!=0){t.MaxTextWidth=Max(1,t.WidthIncludingTrailingWhitespace+1);t.TextAlignment=Align==1?TextAlignment.Center:TextAlignment.Right;}
        return t;
    }
    Rect TextBounds(){var t=Typeset(Brushes.Black);return new(A,new Size(t.Width+6,t.Height+4));}
    public string Counter(){
        if(Mode==0||!int.TryParse(Label,out int number)||number<=0||number>3999)return Label;
        var result="";
        if(Mode==1){
            foreach(var pair in new[]{(1000,"M"),(900,"CM"),(500,"D"),(400,"CD"),(100,"C"),(90,"XC"),(50,"L"),(40,"XL"),(10,"X"),(9,"IX"),(5,"V"),(4,"IV"),(1,"I")})
                while(number>=pair.Item1){result+=pair.Item2;number-=pair.Item1;}
        }else for(;number>0;number/=26){number--;result=(char)((Mode==2?'A':'a')+number%26)+result;}
        return result;
    }
    public Mark Shift(Vector v)=>this with{A=A+v,Z=Z+v,PathPoints=PathPoints?.Select(x=>x+v).ToArray()};
    public Mark Scale(Point dest){
        if(Kind==Tool.Text||Kind==Tool.Stamp||Kind==Tool.Number) return this with{Width=Clamp((dest.Y-Bounds.Top)/Max(1,Bounds.Height)*Width,1,25)};
        if(PathPoints!=null){
            var r=Bounds;Point Remap(Point p)=>new(r.X+(p.X-r.X)*(dest.X-r.X)/Max(1,r.Width),r.Y+(p.Y-r.Y)*(dest.Y-r.Y)/Max(1,r.Height));
            return this with{A=Remap(A),Z=Remap(Z),PathPoints=PathPoints.Select(Remap).ToArray()};
        }
        return this with{Z=dest};
    }
    public Point Handle=>Kind is Tool.Text or Tool.Number or Tool.Stamp or Tool.Pen or Tool.Marker ? Bounds.BottomRight:Z;
    public bool Hit(Point pt){
        var r=Bounds;r.Inflate(Max(6,Width),Max(6,Width));if(!r.Contains(pt))return false;
        double Dist(Point a,Point b){var v=b-a;return (pt-(a+v*Clamp(Vector.Multiply(pt-a,v)/Max(1,v.LengthSquared),0,1))).Length;}
        if(Kind is Tool.Arrow or Tool.Line or Tool.Measure)return Dist(A,Z)<Width+7;
        if(PathPoints!=null&&PathPoints.Length>1)return PathPoints.Zip(PathPoints.Skip(1),Dist).Min()<Width*(Kind==Tool.Marker?2.5:1)+5;
        if(Kind is Tool.Rectangle or Tool.Ellipse && Mode==0){var q=Bounds;q.Inflate(-Width-6,-Width-6);return !q.Contains(pt);}
        return true;
    }
}
record Snapshot(BitmapSource Image,Rect Region,Mark[] Marks,int Style=0,int Margin=40,
    int Corner=18,bool Shadow=true,bool Titlebar=false,BitmapSource? Original=null,Tone Tone=default,BitmapSource? Backdrop=null) {
    public bool Redacted=>Marks.Any(m=>m.Kind is Tool.Mask or Tool.Mosaic or Tool.Blur);
}
sealed class Document {
    public Snapshot State {get;private set;}
    public Rect Region {get=>State.Region;set=>State=State with{Region=value};}
    public BitmapSource Image=>State.Image;
    public Mark[] Marks=>State.Marks;
    readonly Stack<Snapshot> past=new(),future=new();
    public Document(Snapshot state){State=state;}
    public Document(BitmapSource b,bool selected=false) : this(new(b,selected?Pixels.Extent(b):Rect.Empty,[])){}
    public int Next=>1+Marks.Where(x=>x.Kind==Tool.Number).Select(m=>int.TryParse(m.Label,out var n)?n:0).DefaultIfEmpty().Max();
    public void Set(Snapshot next){
        if(State==next)return;
        past.Push(State);State=next;future.Clear();
        if(past.Count>100||past.Select(p=>p.Image).Distinct().Sum(b=>(long)b.PixelWidth*b.PixelHeight)>62000000){
            var keep=past.Take(60).ToList();
            while(keep.Count>1&&keep.Select(p=>p.Image).Distinct().Sum(b=>(long)b.PixelWidth*b.PixelHeight)>56000000)keep.RemoveAt(keep.Count-1);
            past.Clear();for(int i=keep.Count-1;i>=0;i--)past.Push(keep[i]);
        }
    }
    public void Add(params Mark[] newMarks)=>Set(State with{Marks=[..Marks,..newMarks]});
    public void Replace(int index,Mark? mark){
        if(index<0||index>=Marks.Length)return;
        var list=Marks.ToList();if(mark==null)list.RemoveAt(index);else list[index]=mark;
        Set(State with{Marks=list.ToArray()});
    }
    public void Undo(){ if(past.TryPop(out var s)){future.Push(State);State=s;} }
    public void Redo(){ if(future.TryPop(out var s)){past.Push(State);State=s;} }
    public BitmapSource Output(bool frame=true){
        var s=State;var r=Pixels.CropRect(s.Image,s.Region);
        var b=Pixels.Render(r.Width,r.Height,dc=>{
            dc.PushTransform(new TranslateTransform(-r.X,-r.Y));Draw(dc);dc.Pop();
        });
        return frame&&s.Style>0?Pixels.Frame(b,s.Style,s.Margin,s.Corner,s.Shadow,s.Titlebar,1,s.Backdrop):b;
    }
    public Snapshot Extract(bool keep=true){
        if(!keep||State.Redacted){var flat=Output();return new(flat,Pixels.Extent(flat),[]);}
        // A CroppedBitmap references its complete source, including off-selection pixels.
        // Detach history entries from the full virtual desktop before the editor closes.
        var r=Pixels.CropRect(Image,Region);
        BitmapSource Slice(BitmapSource src)=>Pixels.Detach(src,r);
        var image=Slice(Image);
        var shift=new Vector(-r.X,-r.Y);
        return State with{Image=image,Region=Pixels.Extent(image),Original=State.Original==null?null:Slice(State.Original),
            Marks=Marks.Where(m=>m.Bounds.IntersectsWith(Region)).Select(m=>m.Shift(shift)).ToArray()};
    }
    public void Draw(DrawingContext dc,Mark? preview=null,int changing=-1){
        dc.DrawImage(Image,Pixels.Extent(Image));
        if(Region.IsEmpty)return;
        dc.PushClip(new RectangleGeometry(Region));
        void Pass(bool masking){
            for(int i=0;i<Marks.Length;i++) {
                var m=i==changing?preview:Marks[i]; if(m!=null && (m.Kind==Tool.Mask)==masking)Paint(dc,m);
            }
            if(changing<0 && preview!=null && (preview.Kind==Tool.Mask)==masking)Paint(dc,preview);
        }
        Pass(false);Pass(true);dc.Pop();
    }
    static void Head(DrawingContext dc,Point tip,Vector dir,double len,Brush brush,double angle=.46){
        if(dir.Length<.1)return;
        dir.Normalize();var n=new Vector(-dir.Y,dir.X);var back=tip-dir*len;
        var geo=new StreamGeometry();
        using(var g=geo.Open()){g.BeginFigure(tip,true,true);g.LineTo(back+n*len*angle,true,false);g.LineTo(back-n*len*angle,true,false);}
        dc.DrawGeometry(brush,null,geo);
    }
    void Paint(DrawingContext dc,Mark m){
        var c=B(m.Color); double w=m.Width;var p=Stroke(c,w);var a=m.A;var z=m.Z;var r=new Rect(a,z);
        var v=z-a; var len=v.Length;var fill=m.Mode==0?null:m.Mode==1?B(m.Color with{A=70}):c;
        var edge=m.Mode==2?null:p;
        switch(m.Kind){
            case Tool.Pen:case Tool.Marker:
                bool hl=m.Kind==Tool.Marker;
                var pen=hl?Stroke(B(m.Color with{A=98}),Max(12,w*4)):p;
                if(m.PathPoints is {Length:>1} pts){
                    var geo=new StreamGeometry();
                    using(var g=geo.Open()){g.BeginFigure(pts[0],false,false);for(int i=1;i<pts.Length;i++)g.LineTo(pts[i],true,true);}
                    dc.DrawGeometry(null,pen,geo);
                }else dc.DrawEllipse(pen.Brush,null,a,pen.Thickness/2,pen.Thickness/2);
                break;
            case Tool.Arrow:
                if(len<1)break;double h=Min(len*(m.Mode==1?.4:.68),Max(w*4.8,12));v.Normalize();
                if(m.Mode==3){
                    var n=new Vector(-v.Y,v.X);var back=z-v*h;var span=Min(w*1.1,h*.29);var geo=new StreamGeometry();
                    using(var g=geo.Open()){
                        g.BeginFigure(a+n*span,true,true);
                        foreach(var point in new[]{back+n*span,back+n*h*.56,z,back-n*h*.56,back-n*span,a-n*span})
                            g.LineTo(point,true,false);
                    }
                    dc.DrawGeometry(c,null,geo);
                }
                else if(m.Mode==4){
                    var n=new Vector(-v.Y,v.X);var geo=new StreamGeometry();
                    using(var g=geo.Open()){g.BeginFigure(a,true,true);g.LineTo(z-v*h*.65+n*h*.23,true,false);g.LineTo(z-v*h*.65-n*h*.23,true,false);}
                    dc.DrawGeometry(c,null,geo);Head(dc,z,v,h,c,.57);
                }
                else if(m.Mode==2){var n=new Vector(-v.Y,v.X);dc.DrawLine(p,a,z);dc.DrawLine(p,z,z-v*h+n*h*.62);dc.DrawLine(p,z,z-v*h-n*h*.62);}
                else{dc.DrawLine(p,a+v*(m.Mode==1?h*.62:0),z-v*h*.62);Head(dc,z,v,h,c);if(m.Mode==1)Head(dc,a,-v,h,c);}
                break;
            case Tool.Line:dc.DrawLine(p,a,z);break;
            case Tool.Rectangle:dc.DrawRoundedRectangle(fill,edge,r,Min(w,7),Min(w,7));break;
            case Tool.Ellipse:dc.DrawEllipse(fill,edge,r.TopLeft+(r.BottomRight-r.TopLeft)*.5,r.Width*.5,r.Height*.5);break;
            case Tool.Mask:dc.DrawRectangle(Brushes.Black,null,Pixels.Outer(r));break;
            case Tool.Text:case Tool.Stamp:
                var t=m.Typeset(c);
                if(m.Mode!=0)dc.DrawRoundedRectangle(m.Mode==1?Brushes.White:Brushes.Black,null,m.Bounds,4,4);
                dc.DrawText(t,a+new Vector(3,2));break;
            case Tool.Number:
                var rad=m.Radius;
                if(len>rad){v.Normalize();var n=new Vector(-v.Y,v.X);var g=new StreamGeometry();using(var s=g.Open()){s.BeginFigure(z,true,true);s.LineTo(a+n*rad*.65,true,false);s.LineTo(a-n*rad*.65,true,false);}dc.DrawGeometry(c,null,g);}
                dc.DrawEllipse(c,null,a,rad,rad);
                var caption=m.Counter();
                var textSize=rad*Min(1.14,2.34/Max(1,caption.Length));
                var l=Letters(caption,textSize,m.Color.G*.6+m.Color.R*.3+m.Color.B*.1>170?Brushes.Black:Brushes.White,true);
                if(l.Width>rad*1.76)l.SetFontSize(textSize*rad*1.76/l.Width);
                dc.DrawText(l,new(a.X-l.Width/2,a.Y-l.Height/2));break;
            case Tool.Spot:
                dc.DrawGeometry(B("#94091220"),null,new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(Region),new RectangleGeometry(r,6,6)));
                dc.DrawRoundedRectangle(null,Stroke(c,2),r,6,6);break;
            case Tool.Mosaic:case Tool.Blur:
                if(r.Width<1||r.Height<1)break;
                r=Rect.Intersect(Region,r);if(r.IsEmpty||r.Width<1||r.Height<1)break;
                var q=Pixels.CropRect(Image,Pixels.Outer(r));
                dc.DrawImage(Pixels.Filter(Image,q,Max(4,(int)(w*2.7)),m.Kind==Tool.Blur),new Rect(q.X,q.Y,q.Width,q.Height));break;
            case Tool.Loupe:
                double radius=Max(22,len);
                dc.PushClip(new EllipseGeometry(a,radius,radius));dc.PushTransform(new MatrixTransform(2,0,0,2,-a.X,-a.Y));
                dc.DrawImage(Image,Pixels.Extent(Image));dc.Pop();dc.Pop();dc.DrawEllipse(null,Stroke(Brushes.White,Max(w,3)),a,radius,radius);break;
            case Tool.Measure:
                if(len<1)break;v.Normalize();var side=new Vector(-v.Y,v.X)*8;
                dc.DrawLine(Stroke(c,2),a,z);dc.DrawLine(Stroke(c,2),a-side,a+side);dc.DrawLine(Stroke(c,2),z-side,z+side);
                var ttl=Letters($"{Round(len)} px",15,Brushes.White,true);Point mid=a+(z-a)*.5;
                dc.DrawRoundedRectangle(B(Dark),null,new Rect(mid.X-ttl.Width/2-6,mid.Y-ttl.Height-9,ttl.Width+12,ttl.Height+4),4,4);
                dc.DrawText(ttl,new(mid.X-ttl.Width/2,mid.Y-ttl.Height-7));break;
            case Tool.Picture:if(m.Picture!=null)dc.DrawImage(m.Picture,r);break;
        }
    }
}
