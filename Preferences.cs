namespace Winshot;
using System.Text.Json;

internal record Preferences(string Language="",int Delay=0,bool History=true,bool Preview=true,string AreaKey="X",string DisplayLanguage="system"){
    private static string Config=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Winshot","settings.json");
    internal static Preferences Read(string? path=null){
        var file=path??Config;
        try{
            if(File.Exists(file)&&new FileInfo(file).Length<=4096){
                var c=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(file));
                if(c!=null&&c.Language is "" or "ko" or "en-US" or "ja" or "zh-Hans-CN"&&c.Delay is 0 or 3 or 5 or 10 or 30&&c.AreaKey is "X" or "D" or "Q" or "W" or "F8")return c with{DisplayLanguage=I18n.Normalize(c.DisplayLanguage)};
            }
        }catch(Exception e)when(e is JsonException or IOException or UnauthorizedAccessException){}
        return new();
    }
    internal void Save(string? path=null){
        var file=path??Config;Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var tmp=file+"."+Guid.NewGuid().ToString("N");
        try{File.WriteAllText(tmp,JsonSerializer.Serialize(this));File.Move(tmp,file,true);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}

internal sealed class ResultPopup:Window{
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(4.5)};
    public ResultPopup(Hub hub,Snapshot state,BitmapSource bitmap,string result){
        Title="Winshot  ·  "+result;WindowStyle=WindowStyle.None;Topmost=true;ShowActivated=false;ShowInTaskbar=false;
        ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.Manual;
        SizeToContent=SizeToContent.WidthAndHeight;Background=B(Dark);
        void Edit(){Close();if(hub.Active==null&&hub.Recorder==null&&hub.Joining==null)hub.ShowEditor(new Document(state));}
        var preview=new Image{Source=bitmap,Stretch=Stretch.Uniform,Width=214,Height=106,Cursor=Cursors.Hand};
        preview.MouseLeftButtonDown+=(_,_)=>Edit();
        var box=Box(preview,0,"#15181E",4);
        var caption=Txt(result,12,"#FFFFFF",true);
        Button ActionButton(string key,string name,Action act)=>Btn(Glyph(key,"#F3F5F8",17),act,name,Slate,"#FFFFFF",31,30);
        var quit=ActionButton("Close",Tr("닫기"),Close);var top=new DockPanel();
        DockPanel.SetDock(quit,Dock.Right);top.Children.Add(quit);top.Children.Add(caption);Drag(this,caption);
        var bar=Row(ActionButton("Copy",Tr("복사"),()=>{Pixels.Copy(bitmap);Close();}),
            Gap(ActionButton("Save",Tr("저장"),()=>{if(Pixels.SaveAs(this,bitmap))Close();}),6),
            Gap(ActionButton("Pin",Tr("화면에 고정"),()=>{Close();new Pin(hub,bitmap).Show();}),6),
            Gap(Btn(Tr("편집"),Edit,Tr("편집기 열기"),Accent,"#FFFFFF",99,30),9));
        Content=Box(Col(top,Gap(box,0,6,0,9),bar),10,Dark);
        Left=SystemParameters.WorkArea.Right-252;Top=SystemParameters.WorkArea.Bottom-226;
        timer.Tick+=(_,_)=>{if(!IsMouseOver&&!IsActive)Close();else if(IsActive&&!IsMouseOver&&IsEnabled)Close();};
        Loaded+=(_,_)=>timer.Start();Closed+=(_,_)=>timer.Stop();
        MouseEnter+=(_,_)=>timer.Stop();MouseLeave+=(_,_)=>timer.Start();
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape)Close();};
    }
}
