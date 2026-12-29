namespace Winshot;
using System.Windows.Shell;

sealed partial class ClipStudio {
    static bool IsCheck=>Environment.GetCommandLineArgs().Contains("--self-test");
    static string RecoveryFolder=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Winshot","Recovery");
    string? recovery;
    MoviePlan? lastRecovery;
    DateTime due;
    readonly DispatcherTimer backupTimer=new(){Interval=TimeSpan.FromSeconds(3)};
    internal static string? Recoverable(){
        try{return !IsCheck&&Directory.Exists(RecoveryFolder)?Directory.EnumerateFiles(RecoveryFolder,"Autosave-*.winshot").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault():null;}
        catch{return null;}
    }
    void RemoveRecovery(){
        if(recovery!=null)Media.Remove(recovery);
        recovery=null;lastRecovery=null;
    }
    void MarkDirty(){
        if(!Has||binding)return;
        changed=true;changes.Visibility=Visibility.Visible;autosaved.Text=Tr("저장되지 않은 편집");undo.IsEnabled=true;
        due=DateTime.UtcNow.AddSeconds(1.5);
    }
    void AddTaskbarControls(){
        void Item(string key,string title,Action run){
            var icon=Symbol(key,"#FFFFFF",20);
            icon.Measure(new Size(20,20));icon.Arrange(new Rect(0,0,20,20));
            var bitmap=new RenderTargetBitmap(40,40,192,192,PixelFormats.Pbgra32);
            bitmap.Render(icon);bitmap.Freeze();
            var control=new ThumbButtonInfo{ImageSource=bitmap,Description=title};
            control.Click+=(_,_)=>{if(Has&&!closed&&!loading&&render==null&&scanning==null&&IsEnabled)run();};
            TaskbarItemInfo.ThumbButtonInfos.Add(control);
        }
        Item("Prev",Tr("1초 전"),()=>Step(-30));Item("Play",Tr("재생 / 일시 정지"),Toggle);Item("Next",Tr("1초 후"),()=>Step(30));
    }
    async void PasteFiles(){
        try{
            if(Clipboard.ContainsFileDropList())await ImportFiles(Clipboard.GetFileDropList().Cast<string>().ToArray());
            else Note(Tr("파일 탐색기에서 복사한 영상, 오디오, 자막, 그림 파일을 붙여 넣을 수 있습니다."));
        }catch(Exception e){Note(Tr("파일을 붙여 넣지 못했습니다. ")+e.Message);}
    }
    void WireWindows(){
        AddTaskbarControls();
        AllowDrop=true;
        PreviewDragOver+=(_,e)=>{
            e.Effects=render==null&&scanning==null&&!loading&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
            e.Handled=true;
        };
        Drop+=async(_,e)=>{
            if(!Has||render!=null||scanning!=null||loading||e.Data.GetData(DataFormats.FileDrop) is not string[] list||list.Length==0)return;
            e.Handled=true;
            await ImportFiles(list);
        };
        SetupRecovery();
    }
    async Task ImportFiles(string[] list){
            if(!Has||render!=null||scanning!=null||loading||list.Length==0)return;
            if(list.Any(p=>!File.Exists(p)||!Path.IsPathFullyQualified(p)||p.StartsWith('\\'))){Note(Tr("로컬 파일을 선택하세요."));return;}
            if(list.Length==1){
                string path=list[0];
                switch(Path.GetExtension(path).ToLowerInvariant()){
                    case ".srt":LoadSrt(path);return;
                    case ".png":case ".bmp":case ".jpeg":case ".jpg":case ".tif":
                        ShowPanel(3);SetLook(look with{Frame=true,Back=3,MediaPath=path},true);return;
                    case ".mp3":case ".m4a":case ".aac":case ".flac":case ".wav":case ".ogg":
                        if(Flush())Change(plan with{Soundtrack=path},selected,seek.Value);return;
                }
            }
            if(list.All(p=>Regex.IsMatch(p,@"\.(mp4|mov|mkv|webm|avi|m4v|gif)$",RegexOptions.IgnoreCase)))await AppendFiles(list);
            else Note(Tr("영상 여러 개 또는 배경 그림, SRT 자막, 오디오 한 개를 놓으세요."));
    }
    void SetupRecovery(){
        if(IsCheck)return;
        backupTimer.Tick+=(_,_)=>{
            if(!Has||closed||loading||render!=null||scanning!=null||DateTime.UtcNow<due)return;
            if(!changed&&clean==plan){RemoveRecovery();return;}
            try{
                var next=changed?PendingPlan():plan;
                if(lastRecovery==next)return;
                Directory.CreateDirectory(RecoveryFolder);
                recovery??=Path.Combine(RecoveryFolder,"Autosave-"+Guid.NewGuid().ToString("N")+".winshot");
                next.Save(recovery);lastRecovery=next;due=DateTime.MaxValue;
                autosaved.Text=Tr("자동 복구본 저장  ")+DateTime.Now.ToString("HH:mm");
            }catch(Exception){autosaved.Text=Tr("복구본 저장 대기 중");due=DateTime.UtcNow.AddSeconds(6);}
        };
        Loaded+=(_,_)=>backupTimer.Start();
        Closed+=(_,_)=>{backupTimer.Stop();if(!loading)RemoveRecovery();};
    }
    static void Reveal(string path){
        if(!File.Exists(path))return;
        try{
            var p=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){UseShellExecute=false};
            p.ArgumentList.Add("/select,");p.ArgumentList.Add(path);Process.Start(p);
        }catch(Exception e){Msg(e.Message);}
    }
    void Busy(bool active){
        foreach(UIElement part in workspace.Children)if(part!=workspace.Children[0])part.IsEnabled=!active;
        foreach(UIElement item in commands.Children)if(item!=export)item.IsEnabled=!active;
        undo.IsEnabled=!active&&past.Count>0;redo.IsEnabled=!active&&future.Count>0;
        export.Content=active?Tr("작업 취소"):Row(Symbol("Export","#FFFFFF",16),Gap(Txt(Tr("내보내기"),13,Light,true),7));
        TaskbarItemInfo.ProgressState=active?TaskbarItemProgressState.Normal:TaskbarItemProgressState.None;
        TaskbarItemInfo.ProgressValue=0;
    }
}
