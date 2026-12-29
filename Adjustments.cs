namespace Winshot;

// Source is kept separately from the rendered layer, so moving a slider twice
// does not compound rounding errors and annotations remain editable.
internal readonly record struct Tone(int Light=0,int Contrast=0,int Color=0,int Detail=0,int Warmth=0) {
    internal static (string Name,Tone Value)[] Looks=>[
        (Tr("원본"),default),(Tr("선명"),new(3,10,28,23)),(Tr("문서"),new(6,40,-100,36)),
        (Tr("흑백"),new(0,0,-100)),(Tr("느와르"),new(-6,40,-100,15)),(Tr("세피아"),new(5,2,-94,0,33)),
        (Tr("바랜 사진"),new(6,-24,-38,0,8)),(Tr("햇살"),new(7,6,11,4,15)),(Tr("청량"),new(4,8,20,14,-14))];
    internal BitmapSource Apply(BitmapSource b){
        if(this==default)return b;
        int width=b.PixelWidth,stride=4*width,height=b.PixelHeight;
        double gain=Pow(2,Contrast*.01),sat=1+Color*.01,brightness=Light*2.55,sharp=Detail*.018,warmth=Warmth*.95;
        var src=Pixels.Read(b);var result=new byte[src.Length];
        Parallel.For(0,height,new ParallelOptions{MaxDegreeOfParallelism=Max(1,Environment.ProcessorCount/2)},y=>{
            int prev=y==0?0:-stride,next=y==height-1?0:stride;
            for(int i=y*stride,end=i+stride;i<end;i+=4){
                var value=.114*src[i]+.587*src[i+1]+.299*src[i+2];
                for(int c=0;c<3;c++){
                    var j=i+c;
                    double v=value+(src[j]-value)*sat;
                    if(sharp>0){
                        var blurred=(src[j+prev]+src[j+next]+src[i==end-stride?j:j-4]+src[i==end-4?j:j+4])*.25;
                        v+=sharp*(src[j]-blurred);
                    }
                    result[j]=(byte)Clamp(Round((v-127.5)*gain+127.5+brightness+(c-1)*warmth),0,255);
                }
                result[i+3]=src[i+3];
            }
        });
        return Pixels.From(result,width,height);
    }
}
sealed partial class Editor {
    void AdjustImage(){
        if(reading||Doc.Region.IsEmpty)return;
        var state=Doc.State;var original=state.Original??state.Image;
        var win=Dialog(Tr("이미지 조정"),614);
        var previewImage=new Image{Height=Clamp(SystemParameters.WorkArea.Height-395,120,310),Stretch=Stretch.Uniform};
        var scale=Min(1,Min(640.0/state.Region.Width,350.0/state.Region.Height));
        // Preview a scaled version of the composition while keeping solid masks opaque.
        var area=Pixels.CropRect(original,state.Region);
        var crop=Pixels.Crop(original,area);
        if(scale<1)crop=new TransformedBitmap(crop,new ScaleTransform(scale,scale));
        var previewSource=Pixels.From(Pixels.Read(crop),crop.PixelWidth,crop.PixelHeight);
        var sliders=new List<Slider>();
        var rows=Col();var presets=new WrapPanel();
        var wait=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(58)};
        Tone Current()=>new((int)sliders[0].Value,(int)sliders[1].Value,(int)sliders[2].Value,(int)sliders[3].Value,(int)sliders[4].Value);
        void Render(){
            wait.Stop();
            var edited=Current().Apply(previewSource);
            var marks=state.Marks.Select(m=>m.Shift(new Vector(-area.X,-area.Y))).Select(m=>m with{
                A=new(m.A.X*scale,m.A.Y*scale),Z=new(m.Z.X*scale,m.Z.Y*scale),Width=m.Width*scale,
                PathPoints=m.PathPoints?.Select(p=>new Point(p.X*scale,p.Y*scale)).ToArray()}).ToArray();
            previewImage.Source=new Document(new Snapshot(edited,Pixels.Extent(edited),marks)).Output(false);
        }
        wait.Tick+=(_,_)=>Render();
        foreach(var name in new[]{Tr("밝기"),Tr("대비"),Tr("채도"),Tr("선명도"),Tr("색온도")}){
            var s=new Slider{Minimum=name==Tr("선명도")?0:-100,Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true,Width=412,Height=24};
            var label=Txt(name,13,Ink,true);label.Width=74;
            var count=Txt("0",13,Muted);count.Width=52;count.TextAlignment=TextAlignment.Right;
            rows.Children.Add(Gap(Row(label,s,count),0,3));sliders.Add(s);
            s.ValueChanged+=(_,_)=>{count.Text=s.Value.ToString("0");wait.Stop();wait.Start();};
        }
        void ApplyPreset(Tone t){
            int i=0;foreach(var n in new[]{t.Light,t.Contrast,t.Color,t.Detail,t.Warmth})sliders[i++].Value=n;
            Render();
        }
        foreach(var look in Tone.Looks)presets.Children.Add(Gap(Btn(look.Name,()=>ApplyPreset(look.Value),"",Lt,Ink,59,31),0,0,4,3));
        var apply=Btn(Tr("적용"),async ()=>{
            var value=Current();
            win.IsEnabled=false;
            try{
                var next=await Task.Run(()=>value.Apply(original));
                if(!win.IsVisible||Doc.State!=state)return;
                Doc.Set(state with{Image=next,Original=value==default?null:original,Tone=value});win.DialogResult=true;
            }catch(Exception error){if(win.IsVisible)Msg(error.Message,win);}
            finally{win.IsEnabled=true;}
        },"",Accent,"#FFFFFF",84);
        var actions=Row(Btn(Tr("취소"),()=>win.Close()),Gap(apply,8));actions.HorizontalAlignment=HorizontalAlignment.Right;
        win.Content=Box(Col(Box(previewImage,5,"#E9EEF6",7),Gap(presets,0,10,0,7),rows,Gap(actions,0,9)),14,"#FFFFFF");
        win.Closed+=(_,_)=>wait.Stop();ApplyPreset(state.Tone);
        if(win.ShowDialog()==true){selected=-1;Refresh();}
    }
}
