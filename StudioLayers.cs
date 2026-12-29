namespace Winshot;
using SD=System.Drawing;

internal static class Shortcut {
    // Stable IDs. No text input translation, hooks or system-wide hotkey registration.
    internal static readonly string[] Names=["Ctrl + C","Ctrl + V","Ctrl + Z","Ctrl + S","Ctrl + A","Ctrl + X","Ctrl + Y","Ctrl + F","Ctrl + P","Ctrl + K","Ctrl + O","Ctrl + N","Ctrl + Shift + S","Ctrl + Shift + Z","Ctrl + Shift + V","Enter","Tab","Esc","F5","←","→","↑","↓","Shift + Tab"];
    public static bool IsCommand(int value)=>value>=10&&value<10+Names.Length;
    public static string Name(int value)=>IsCommand(value)?Names[value-10]:"";
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int vk);
    static bool Down(int vk)=>GetAsyncKeyState(vk)<0;
    public static int PresentationCommand(){
        if(Down(18)||Down(91)||Down(92))return 0;
        if(Down(17)){
            if(Down(16))return Down('S')?22:Down('Z')?23:Down('V')?24:0;
            if(Down('C'))return 10;if(Down('V'))return 11;if(Down('Z'))return 12;if(Down('S'))return 13;
            if(Down('A'))return 14;if(Down('X'))return 15;if(Down('Y'))return 16;if(Down('F'))return 17;
            if(Down('P'))return 18;if(Down('K'))return 19;if(Down('O'))return 20;if(Down('N'))return 21;
            return 0;
        }
        if(Down(16))return Down(9)?33:0;
        return Down(13)?25:Down(9)?26:Down(27)?27:Down(116)?28:Down(37)?29:Down(39)?30:Down(38)?31:Down(40)?32:0;
    }
}
internal sealed partial class SceneRaster {
    SD.RectangleF Place(float width,float height,int anchor){
        float margin=Min(w,h)*.055f;
        float x=(anchor%3) switch{0=>margin,1=>(w-width)/2,_=>w-width-margin};
        float y=(anchor/3) switch{0=>margin,1=>(h-height)/2,_=>h-height-margin};
        return new(x,y,width,height);
    }
    void PaintShortcut(double time){
        if(!style.Keys)return;
        int i=PointerTrack.Before(track.Commands,time);
        if(i<0)return;
        var command=track.Commands[i];double age=time-command.Time;
        if(command.Time<clip.Start||age>style.KeyHold||clip.HiddenKeys?.Contains(command.Time)==true)return;
        string label=Shortcut.Name(command.Event);
        int opacity=(int)Round(255*Min(1,Max(0,(style.KeyHold-age)*8)));
        float size=(float)Min(Min(w,h)*.043*style.KeySize,w/(double)(label.Length+4)*1.45);
        using var font=new SD.Font("Segoe UI",Max(2,size),SD.FontStyle.Bold,SD.GraphicsUnit.Pixel);
        var bounds=g.MeasureString(label,font);
        var rect=Place(Min(.94f*w,bounds.Width+size*1.05f),bounds.Height+size*.56f,style.KeyCorner);
        if(style.KeyCorner%3==1&&style.KeyCorner/3==style.CaptionPlace&&
            (!string.IsNullOrWhiteSpace(clip.Caption)||clip.Lines?.Any(l=>time>=l.From&&time<l.To)==true))
            rect.Y=Clamp(rect.Y+(float)(h*.14*(style.CaptionPlace==0?1:-1)),0,Max(1,h-rect.Height));
        rect.Y+=(float)(Max(0,1-age*9)*size*.24);
        using var plate=RoundRect(rect,size*.45f);
        using var fill=new SD.SolidBrush(SD.Color.FromArgb((int)(opacity*.91),style.KeyLight?Ink("#FAFAFF"):Ink("#14131C")));
        using var line=new SD.Pen(SD.Color.FromArgb(opacity/3,SD.Color.White),Max(1,size*.04f));
        using var ink=new SD.SolidBrush(SD.Color.FromArgb(opacity,style.KeyLight?Ink("#191827"):SD.Color.White));
        g.FillPath(fill,plate);g.DrawPath(line,plate);
        using var format=new SD.StringFormat{Alignment=SD.StringAlignment.Center,LineAlignment=SD.StringAlignment.Center,FormatFlags=SD.StringFormatFlags.NoWrap};
        g.TextRenderingHint=SD.Text.TextRenderingHint.AntiAliasGridFit;
        g.DrawString(label,font,ink,rect,format);
    }
    unsafe void PaintCamera(byte[] data,double zoom){
        if(data.Length!=640*360*4)return;
        float d=(float)(Min(w,h*1.42)*style.CamSize*.01*(style.Shrink?Max(.6,1/Math.Sqrt(zoom)):1));
        var rect=Place(d,style.CamCircle?d:d*9/16,style.CamCorner);
        using var path=RoundRect(rect,d*(style.CamCircle?.5f:.072f));
        var state=g.Save();g.SetClip(path);
        fixed(byte* bytes=data){
            using var img=new SD.Bitmap(640,360,640*4,SD.Imaging.PixelFormat.Format32bppRgb,(nint)bytes);
            if(style.Mirror){g.TranslateTransform(2*rect.Left+rect.Width,0);g.ScaleTransform(-1,1);}
            g.DrawImage(img,rect,style.CamCircle?new SD.RectangleF(140,0,360,360):new SD.RectangleF(0,0,640,360),SD.GraphicsUnit.Pixel);
        }
        g.Restore(state);
        using var border=new SD.Pen(SD.Color.FromArgb(200,SD.Color.White),Max(1,d/95));
        g.DrawPath(border,path);
    }
}

sealed partial class ClipStudio {
    static string[] Anchors=>[Tr("왼쪽 위"),Tr("가운데 위"),Tr("오른쪽 위"),Tr("왼쪽 중앙"),Tr("정중앙"),Tr("오른쪽 중앙"),Tr("왼쪽 아래"),Tr("가운데 아래"),Tr("오른쪽 아래")];
    double[]? hiddenKeys;
    string? faceSource;
    int keyChoice;
    StackPanel KeyPanel(){
        var events=points.Commands.Where(p=>p.Time>=Active.Start&&p.Time<Active.End).ToArray();
        var panel=Group(Switch(Tr("키스트로크 표시"),look.Keys,x=>SetLook(look with{Keys=x})),
            Tip(events.Length==0?Tr("녹화 설정에서 ‘키스트로크’를 켜거나 현재 위치에 단축키를 추가하세요."):Trf("단축키 {0}개   ·   일반 입력 문자는 저장하지 않습니다.",events.Length),Aqua),
            Choices(Tr("위치"),Anchors,look.KeyCorner,x=>SetLook(look with{KeyCorner=x})),
            Choices(Tr("스타일"),[Tr("다크"),Tr("라이트")],look.KeyLight?1:0,x=>SetLook(look with{KeyLight=x==1})),
            Slide(Tr("크기"),look.KeySize,.5,2,.05,x=>SetLook(look with{KeySize=x})," ×"),
            Slide(Tr("표시 시간"),look.KeyHold,.3,5,.1,x=>SetLook(look with{KeyHold=x}),Tr(" 초")),
            Rule(),Label(Tr("단축키 편집")),Choices(Tr("키 조합"),Shortcut.Names,keyChoice,v=>keyChoice=v),
            Gap(ActionButton(Tr("현재 위치에 추가"),()=>{
                if(seek.Value<Active.Start||seek.Value>=Active.End){Note(Tr("선택한 클립 안에서 위치를 고르세요."));return;}
                var t=seek.Value;
                dots=[..(dots??[]).Where(k=>!Shortcut.IsCommand(k.Event)||k.Time!=t),new(t,0,0,keyChoice+10)];
                hiddenKeys=hiddenKeys?.Where(s=>s!=t).ToArray();
                points=tracks[Active.Source.Path].With(dots);SetLook(look with{Keys=true},true);
            },260,true),0,9));
        foreach(var item in events.OrderBy(p=>Abs(p.Time-seek.Value)).Take(20).OrderBy(p=>p.Time)){
            bool skip=hiddenKeys?.Contains(item.Time)==true;
            panel.Children.Add(Gap(Row(ActionButton(Clock(item.Time)+"   "+Shortcut.Name(item.Event),()=>seek.Value=item.Time,180),
                Gap(ActionButton(skip?Tr("복원"):Tr("숨기기"),()=>{
                    hiddenKeys=skip?hiddenKeys!.Where(t=>t!=item.Time).ToArray():[..hiddenKeys??[],item.Time];
                    Dirty(true);
                },73),7)),0,6));
        }
        return panel;
    }
    StackPanel CameraPanel(){
        var info=Tip(faceSource==null?Tr("분리 녹화한 웹캠 또는 다른 영상을 이 클립에 겹칩니다. 원본 시간에 맞춰 재생하며 소리는 제외합니다."):Path.GetFileName(faceSource),faceSource==null?Gray:Aqua);
        return Group(Switch(Tr("카메라 레이어 표시"),look.Camera,x=>SetLook(look with{Camera=x})),info,
            Gap(Row(ActionButton(Tr("영상 선택"),async ()=>{
                var open=new Microsoft.Win32.OpenFileDialog{Title=Tr("웹캠 레이어 선택"),Filter=VideoFilter};
                if(open.ShowDialog(this)!=true)return;Pause();
                var clip=Active;
                try{var f=await VideoFile.Probe(open.FileName);if(!closed&&clip==Active){faceSource=f.Path;SetLook(look with{Camera=true},true);}}
                catch(Exception e){Note(e.Message);}
            },164,true),Gap(ActionButton(Tr("제거"),()=>{faceSource=null;Dirty(true);},88),8)),0,8),
            Rule(),Choices(Tr("위치"),Anchors,look.CamCorner,v=>SetLook(look with{CamCorner=v})),
            Slide(Tr("크기"),look.CamSize,10,48,1,v=>SetLook(look with{CamSize=(int)v})),
            Choices(Tr("모양"),[Tr("원형"),Tr("둥근 사각형")],look.CamCircle?0:1,v=>SetLook(look with{CamCircle=v==0})),
            Switch(Tr("좌우 반전"),look.Mirror,v=>SetLook(look with{Mirror=v})),
            Switch(Tr("줌인할 때 카메라 축소"),look.Shrink,v=>SetLook(look with{Shrink=v})),
            Tip(Tr("카메라에 보이는 얼굴은 자동 모자이크 검사에서 제외됩니다. 얼굴을 숨기려면 이 레이어를 끄세요."),"#FFCA93"));
    }
}
