namespace Winshot;

internal enum CardLayout { Auto, Driver, Resident }

// A second local reading pass for small print. Return all word and line boxes in
// source pixels, including the one-pixel rounding of the resampler on each axis.
internal static class FinePrint {
    internal static async Task<Scan> Read(BitmapSource input,Rect region,string language,int limit=1720){
        var crop=Pixels.CropRect(input,region);
        // A frozen BitmapFrame can still have a thread-affine JPEG decoder.
        // Copy its region before building WPF transforms on the worker thread.
        BitmapSource b=Pixels.From(Pixels.Read(input,crop),crop.Width,crop.Height);
        double factor=Min(4.5,(double)limit/Max(b.PixelWidth,b.PixelHeight));
        if(factor>1)b=new TransformedBitmap(b,new ScaleTransform(factor,factor));
        int w=b.PixelWidth,h=b.PixelHeight;
        var d=Pixels.Read(b);
        // Reject pale patterned paper without losing thin strokes on a gray background.
        for(int i=0;i<d.Length;i+=4){
            int y=(29*d[i]+150*d[i+1]+77*d[i+2]+128)>>8;
            y=255-((255-y)*d[i+3]+127)/255;
            d[i]=d[i+1]=d[i+2]=(byte)Clamp((y-146)*17/10+145,0,255);d[i+3]=255;
        }
        var result=await LocalOcr.Run(Pixels.From(d,w,h),language).ConfigureAwait(false);
        double sx=crop.Width/(double)w,sy=crop.Height/(double)h;
        Rect Map(Rect r)=>new(crop.X+r.X*sx,crop.Y+r.Y*sy,r.Width*sx,r.Height*sy);
        return new(result.Language,result.Lines.Select(line=>new OcrLine(line.Text,Map(line.Box),
            line.Words?.Select(t=>new OcrWord(t.Text,Map(t.Box))).ToArray())).ToList());
    }
}

internal static class Identity {
    internal const PrivateField Fields=PrivateField.License|PrivateField.Profile|PrivateField.Resident|PrivateField.Address|PrivateField.IdDetails;
    internal static ComboBox Picker()=>new(){
        ItemsSource=new[]{Tr("자동 인식"),Tr("운전면허증"),Tr("주민등록증")},SelectedIndex=0,
        Height=30,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(7,2,7,2)
    };
    internal static string Guidance=>Tr("서식을 직접 고를 때는 신분증 앞면이 수평으로 꽉 차게 영역을 잡으세요.");

    // Locate light rectangles against a darker background. Geometry alone is
    // insufficient for automatic masks. A matching heading/number is checked below.
    internal static List<Rect> Candidates(BitmapSource image){
        var whole=Pixels.Extent(image);var list=new List<Rect>();
        if(whole.Width<90||whole.Height<54)return list;
        double scale=Min(1,760/Max(whole.Width,whole.Height));
        var small=scale<1?new TransformedBitmap(image,new ScaleTransform(scale,scale)):image;
        int w=small.PixelWidth,h=small.PixelHeight;
        var p=Pixels.Read(small);var light=new bool[w*h];var queue=new int[w*h];
        for(int i=0;i<light.Length;i++){
            int j=i*4;light[i]=p[j+3]>150&&p[j]+2*p[j+1]+p[j+2]>=560;
        }
        int tail=0;
        void Take(int i){if(light[i]){light[i]=false;queue[tail++]=i;}}
        for(int i=0;i<light.Length;i++){
            if(!light[i])continue;
            int l=w,t=h,r=0,b=0;tail=0;Take(i);
            for(int k=0;k<tail;k++){
                int a=queue[k],x=a%w,y=a/w;l=Min(l,x);r=Max(r,x+1);t=Min(t,y);b=Max(b,y+1);
                if(x>0)Take(a-1);if(x+1<w)Take(a+1);if(y>0)Take(a-w);if(y+1<h)Take(a+w);
            }
            int dx=r-l,dy=b-t;
            if(dx<Max(50,94*scale)||dy<30||dx<dy*1.36||dx>dy*1.84||tail<dx*dy*.36)continue;
            list.Add(new(l*whole.Width/w,t*whole.Height/h,dx*whole.Width/w,dy*whole.Height/h));
        }
        list=list.OrderByDescending(c=>c.Width*c.Height).Take(10).ToList();
        if(whole.Width/whole.Height is >1.33 and <1.88&&!list.Any(c=>c.Width>=whole.Width*.85&&c.Height>=whole.Height*.83))
            list.Add(whole);
        return list;
    }
    internal static Rect ManualBounds(List<Rect> candidates,Rect whole)=>
        candidates.FirstOrDefault(r=>r.Width>=whole.Width*.8&&r.Height>=whole.Height*.8,whole);

    static string Flat(string text)=>new string(text.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
    // Allow a single misread Hangul syllable in a heading. This is only
    // evidence when accompanied by an independent anchor at the correct height.
    static bool CloseHeading(string s,string text){
        for(int offset=0;offset+text.Length<=s.Length;offset++){
            int errors=0;
            for(int i=0;i<text.Length;i++)if(s[offset+i]!=text[i]&&++errors>1)break;
            if(errors<=1)return true;
        }
        return false;
    }
    internal static CardLayout Identify(Rect card,IEnumerable<Scan> scans){
        bool driver=false,citizen=false,serial=false,rrn=false,aptitude=false,grade=false,digits=false;
        foreach(var s in scans)foreach(var line in s.Lines.Concat(PrivateData.Joined(s))){
            if(!line.Box.IntersectsWith(card))continue;
            Rect box=line.Box;
            string value=line.Text;
            if(line.Words is {Length:>0} words){
                var local=words.Where(t=>card.Contains(new Point(t.Box.Left+t.Box.Width*.5,t.Box.Top+t.Box.Height*.5))).ToArray();
                if(local.Length==0)continue;
                value=string.Join(" ",local.Select(t=>t.Text));box=Rect.Empty;foreach(var word in local)box.Union(word.Box);
            }
            double x=(box.Left-card.X)/card.Width,y=(box.Top+box.Height*.5-card.Y)/card.Height;
            double right=(box.Right-card.Left)/card.Width;
            if(y<0||y>1||box.Height>card.Height*.24)continue;
            var flat=Flat(value);
            if(y<=.23){
                driver|=right>.48&&(flat.Contains("운전면허")||flat.Contains("면허증")||CloseHeading(flat,"운전면허증")||CloseHeading(flat,"자동차운전")||CloseHeading(flat,"DRIVERSLICENSE")||CloseHeading(flat,"DRIVINGLICENCE"));
                citizen|=!flat.Contains("주민등록번호")&&CloseHeading(flat,"주민등록증");
                grade|=x<.32&&(flat.Contains("1종")||flat.Contains("2종")||flat.Contains("종보통"));
            }
            // A detached number on a smaller card must not classify the entire desktop.
            if(y is >=.10 and <=.316&&right>=.60&&box.Width>=card.Width*.25&&x<.57){
                serial|=PrivateData.Has(value,PrivateField.License);
                digits|=flat.Count(c=>char.IsDigit(c)||c is 'O' or 'I' or 'L')>=9;
            }
            if(y is >=.26 and <=.58&&box.Width>card.Width*.18)rrn|=PrivateData.Has(value,PrivateField.Resident);
            if(y is >=.48 and <=.86&&x>.24)aptitude|=flat.Contains("적성검")||CloseHeading(flat,"적성검사")||CloseHeading(flat,"갱신기간")||flat.Contains("면허갱신");
        }
        if(driver&&(digits||serial||rrn||grade||aptitude)||(serial||digits)&&(grade||aptitude)||serial&&rrn)
            return CardLayout.Driver;
        if(citizen&&rrn)return CardLayout.Resident;
        return CardLayout.Auto;
    }
    // A template is a search window, never a mask. For a partially obscured
    // number there may be enough glyph strokes to locate it even if OCR misses.
    // Ignore solid bars, empty fields, and isolated labels in the search window.
    internal static Rect DigitRun(BitmapSource image,Rect search){
        var r=Pixels.CropRect(image,search);int w=r.Width,h=r.Height;
        if(w<30||h<5)return Rect.Empty;
        byte[] p=Pixels.Read(image,r);var ink=new bool[w*h];int[] counts=new int[h];
        for(int y=0;y<h;y++){
            int run=0,longest=0;
            for(int x=0;x<w;x++){
                int i=y*w+x,j=i*4;
                if((p[j]+2*p[j+1]+p[j+2])<605&&p[j+3]>136){
                    counts[y]++;ink[i]=true;longest=Max(longest,++run);
                }else run=0;
            }
            if(longest>w*.26||counts[y]<Max(3,w/38))counts[y]=0;
        }
        var best=Rect.Empty;double score=0;
        for(int y=0;y<h;){
            if(counts[y]==0){y++;continue;}
            int top=y;while(y<h&&counts[y]>0)y++;
            if(y-top<Max(3,h*.19))continue;
            int l=-1,right=-1,edges=0,gap=Max(3,(int)Round(h*.34));
            bool active=false;int transitions=0;
            void Consider(){
                int span=right-l;
                if(span<w*.31||span> w*.96||edges<4&&transitions<7)return;
                double weight=span*Min(1,(y-top)/(h*.36))*(1-Abs((top+y)*.5/h-.48));
                if(weight<=score)return;
                score=weight;best=new Rect(r.X+l,r.Y+top,span,y-top);
            }
            for(int x=0;x<w;x++){
                int n=0;for(int v=top;v<y;v++)if(ink[v*w+x])n++;
                if(n==0){active=false;continue;}
                if(l==-1||x-right>gap){
                    if(l!=-1)Consider();
                    l=x;edges=0;transitions=0;
                }
                if(!active)edges++;active=true;right=x+1;
                if(x>0&&ink[(top+y)/2*w+x]&&!ink[(top+y)/2*w+x-1])transitions++;
            }
            if(l!=-1)Consider();
        }
        return best;
    }
    internal static IEnumerable<FoundField> Locate(BitmapSource image,Rect card,CardLayout layout,PrivateField fields,bool faces,IEnumerable<Scan> scans){
        var hits=new List<FoundField>();
        Rect Region(double x,double y,double right,double bottom)=>new(card.X+x*card.Width,card.Y+y*card.Height,(right-x)*card.Width,(bottom-y)*card.Height);
        void Seek(PrivateField kind,Rect region){
            if((kind&fields)==0)return;
            var found=DigitRun(image,region);
            if(!found.IsEmpty)hits.Add(new(kind,found));
        }
        if(layout==CardLayout.Driver){
            Seek(PrivateField.License,Region(.361,.138,.96,.286));
            Seek(PrivateField.Resident,Region(.361,.343,.93,.452));
            if(faces){hits.Add(new(0,Region(.036,.222,.355,.975)));hits.Add(new(0,Region(.826,.49,.96,.776)));}
        }else if(layout==CardLayout.Resident){
            Seek(PrivateField.Resident,Region(.026,.307,.606,.465));
            if(faces)hits.Add(new(0,Region(.59,.07,.991,.86)));
        }
        if((fields&PrivateField.IdDetails)!=0){
            foreach(var line in scans.SelectMany(s=>s.Lines)){
                foreach(var word in line.Words??[new(line.Text,line.Box)]){
                    if(!card.Contains(word.Box)||word.Box.Top<card.Top+card.Height*.54)continue;
                    if(word.Text.Count(char.IsDigit)>=3)hits.Add(new(PrivateField.IdDetails,word.Box));
                }
            }
        }
        return hits;
    }
}
