namespace Winshot;

// Still frames and live playback use the same mask, camera and pointer renderer
// as final encoding. The sound queue and the transport start with the first frame.
sealed partial class ClipStudio {
    readonly Image styled=new(){Stretch=Stretch.Fill,IsHitTestVisible=false,Visibility=Visibility.Collapsed};
    readonly DispatcherTimer refresh=new(){Interval=TimeSpan.FromMilliseconds(72)};
    CancellationTokenSource? sceneTask;
    void WireScene(){
        refresh.Tick+=(_,_)=>{refresh.Stop();UpdateStill();};
        viewport.PreviewMouseWheel+=(_,e)=>{
            if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){ScaleStage(e.Delta>0?1.25:.8);e.Handled=true;}
        };
        viewport.PreviewMouseDown+=(_,e)=>{
            if(viewerZoom<=1||draw!=0||e.ChangedButton!=MouseButton.Left)return;
            panning=e.GetPosition(viewport);viewport.Cursor=Cursors.ScrollAll;viewport.CaptureMouse();
        };
        viewport.MouseMove+=(_,e)=>{
            if(panning is not Point last||!viewport.IsMouseCaptured)return;
            var now=e.GetPosition(viewport);var delta=now-last;panning=now;
            double w=Max(0,(imageArea.Width*viewerZoom-viewport.ActualWidth)*.5);
            double h=Max(0,(imageArea.Height*viewerZoom-viewport.ActualHeight)*.5);
            panView.X=Clamp(panView.X+delta.X,-w,w);panView.Y=Clamp(panView.Y+delta.Y,-h,h);
        };
        viewport.MouseUp+=(_,_)=>{if(panning!=null)viewport.ReleaseMouseCapture();};
        viewport.LostMouseCapture+=(_,_)=>{panning=null;viewport.Cursor=null;};
    }
    double ProjectTime(double t)=>plan.Clips.Take(selected).Sum(c=>c.Duration)+Max(0,t-Active.Start)/Rates[Max(0,speed.SelectedIndex)]+Min(heldAt+lastFrame.Elapsed.TotalSeconds,Active.Hold);
    (int w,int h) PreviewSize(){
        var src=plan.Clips[0].Source;var (w,h)=look.Canvas(src.Width,src.Height);
        double k=Min(1,Min(960.0/w,600.0/h));return(Max(2,(int)Round(w*k)),Max(2,(int)Round(h*k)));
    }
    void QueuePreview(){
        refresh.Stop();if(!Has||closed||playing)return;
        sceneTask?.Cancel();
        var src=Active.Source;
        bool use=draw==0&&NeedsScene;
        summary.Text=$"{src.Width} × {src.Height}  ·  "+(use?Tr("효과 보기"):Tr("원본 보기"));
        styled.Visibility=use?Visibility.Visible:Visibility.Collapsed;
        if(!use){styled.Source=null;return;}
        if(poster.Source!=null)refresh.Start();
    }
    static BitmapSource PreviewFrame(EditClip c,SceneLook style,PointerTrack path,int w,int h,BitmapSource picture,double time,double elapsed,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var data=new byte[w*h*4];byte[]? back=null;
        using var art=new SceneRaster(c,style,path,w,h);
        if(style.Frame&&style.Back==4){
            var duration=VideoFile.Probe(style.MediaPath!).GetAwaiter().GetResult().Duration;
            using var video=RawMovie.Background(style.MediaPath!,w,h,elapsed%duration,token);
            back=new byte[data.Length];if(!video.Next(back))throw new IOException(Tr("동영상 배경을 읽을 수 없습니다."));
        }
        token.ThrowIfCancellationRequested();
        using var camera=RawMovie.Camera(c,style,time,token);
        var face=camera==null?null:new byte[640*360*4];
        if(face!=null&&!camera!.Next(face))face=null;
        art.Draw(Pixels.Read(picture),picture.PixelWidth,picture.PixelHeight,time,data,back,face);
        return Pixels.From(data,w,h);
    }
    CancellationTokenSource NewScene(){
        refresh.Stop();sceneTask?.Cancel();return sceneTask=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
    }
    async void UpdateStill(){
        if(!Has||playing||closed||draw!=0||!NeedsScene||poster.Source is not BitmapSource bitmap)return;
        var c=Draft();var style=look;var path=points;var (w,h)=PreviewSize();var t=seek.Value;var elapsed=ProjectTime(t);
        using var ct=NewScene();
        try{
            ct.CancelAfter(18000);
            var picture=await Task.Run(()=>PreviewFrame(c,style,path,w,h,bitmap,t,elapsed,ct.Token));
            if(!ct.IsCancellationRequested){styled.Source=picture;styled.Visibility=Visibility.Visible;}
        }catch(Exception ex){if(!ct.IsCancellationRequested)Note(Tr("효과 미리보기 오류  ")+ex.Message);}
        finally{if(sceneTask==ct)sceneTask=null;}
    }
    async void Animate(){
        using var ct=NewScene();var token=ct.Token;
        var c=Draft() with{Start=originSeconds,Rate=playRate,Volume=volume.Value*.01};
        var style=look;var path=points;var (w,h)=PreviewSize();double at=ProjectTime(originSeconds);
        double length=(c.End-c.Start)/playRate;
        if(PlayingRegion&&plan.Region is WorkRange r)length=Min(length,Max(.001,r.To-at));
        bool effects=NeedsScene,soundOn=c.Source.Audio&&c.Volume>0&&mute.IsChecked!=true&&codec.SelectedIndex==0;
        var begin=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task Audio(){
            try{await StudioAudio.Stream(c,length,begin.Task,token);}
            catch(Exception e){
                if(!token.IsCancellationRequested)await Dispatcher.InvokeAsync(()=>{if(!token.IsCancellationRequested)Note(Tr("영상만 재생 중   ·   ")+e.Message);});
            }
        }
        // Preview audio uses a fixed queue, never a decoded copy of the whole recording.
        var audio=soundOn?Task.Run(Audio,token):Task.CompletedTask;
        try{
            await Task.Run(async ()=>{
                double ratio=Min(1,Min(1200.0/c.Source.Width,680.0/c.Source.Height));
                int sw=Max(2,(int)Round(c.Source.Width*ratio)),sh=Max(2,(int)Round(c.Source.Height*ratio));
                var data=new byte[sw*sh*4];var target=effects?new byte[w*h*4]:data;
                using var art=effects?new SceneRaster(c,style,path,w,h):null;
                using var src=RawMovie.Source(c,sw,sh,30,token);
                using var cam=RawMovie.Camera(c,style,c.Start,token);
                var face=cam!=null?new byte[640*360*4]:null;
                bool movie=style.Frame&&style.Back==4;
                double offset=movie?at%(await VideoFile.Probe(style.MediaPath!)).Duration:0;
                using var background=movie?RawMovie.Background(style.MediaPath!,w,h,offset,token):null;
                var bg=background!=null?new byte[target.Length]:null;
                for(int i=0;i/30d<length;i++){
                    token.ThrowIfCancellationRequested();
                    if(!src.Next(data)||background!=null&&!background.Next(bg!))break;
                    if(face!=null&&!cam!.Next(face))face=null;
                    double t=c.Start+i*c.Rate/30;
                    if(i>0&&transportClock.Elapsed.TotalSeconds>i/30d+.065&&i%6!=0)continue;
                    art?.Draw(data,sw,sh,t,target,bg,face);
                    var frame=Pixels.From(target,effects?w:sw,effects?h:sh);
                    int delay=(int)(1000*(i/30d-transportClock.Elapsed.TotalSeconds));
                    if(i>0&&delay>0)await Task.Delay(delay,token);
                    await Dispatcher.InvokeAsync(()=>{
                        if(!playing||token.IsCancellationRequested)return;
                        if(effects){styled.Source=frame;styled.Visibility=Visibility.Visible;poster.Visibility=Visibility.Hidden;}
                        else{poster.Source=frame;poster.Visibility=Visibility.Visible;styled.Visibility=Visibility.Collapsed;}
                        if(i==0){transportClock.Restart();begin.TrySetResult();tick.Start();}
                    },DispatcherPriority.Render,token);
                }
                if(!begin.Task.IsCompleted)throw new IOException(Tr("재생할 프레임을 찾지 못했습니다."));
            },token);
            await audio;
        }catch(Exception ex){if(!token.IsCancellationRequested){Pause();Note(Tr("미리보기 오류  ")+ex.Message);}}
        finally{begin.TrySetCanceled();if(sceneTask==ct)sceneTask=null;}
    }
}
