namespace Winshot;

// Only pixels are written to the decoder. User data never appears in a command line.
internal static class QrCodes {
    internal static Task<string[]> Decode(BitmapSource image){
        if(!Media.Available)throw new InvalidOperationException(Tr("QR 판독에는 quirc 필터가 포함된 FFmpeg가 필요합니다."));
        if(Max(image.PixelWidth,image.PixelHeight)>4096){
            double k=4096.0/Max(image.PixelWidth,image.PixelHeight);
            image=new TransformedBitmap(image,new ScaleTransform(k,k));
        }
        var gray=new FormatConvertedBitmap(image,PixelFormats.Gray8,null,0);
        int w=gray.PixelWidth,h=gray.PixelHeight;
        var pixels=new byte[w*h];gray.CopyPixels(pixels,w,0);
        return Task.Run(async ()=>{
            var info=new ProcessStartInfo(Media.Encoder!){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
                RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
            };
            foreach(var arg in new[]{"-hide_banner","-loglevel","error","-f","rawvideo","-pixel_format","gray",
                "-video_size",$"{w}x{h}","-i","pipe:0","-vf","quirc,metadata=mode=print:file=-",
                "-frames:v","1","-f","null","-"})info.ArgumentList.Add(arg);
            using var p=Process.Start(info)??throw new InvalidOperationException(Tr("FFmpeg를 시작하지 못했습니다."));
            using var deadline=new CancellationTokenSource(16000);
            using var abort=deadline.Token.Register(()=>{try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}});
            var output=p.StandardOutput.ReadToEndAsync();
            var err=p.StandardError.ReadToEndAsync();
            try{
                using var pipe=p.StandardInput.BaseStream;
                await pipe.WriteAsync(pixels);
            }catch(IOException){/* Show the decoder error below if the process ended early. */}
            await p.WaitForExitAsync();
            if(deadline.IsCancellationRequested)throw new TimeoutException(Tr("QR 코드를 더 좁게 선택한 뒤 다시 시도해 주세요."));
            if(p.ExitCode!=0)throw new InvalidOperationException((await err).Contains("quirc")?
                Tr("설치된 FFmpeg의 quirc 필터를 확인하세요."):Tr("QR 코드를 읽지 못했습니다."));
            var contents=(await output).Replace("\r\n","\n");
            var decoded=Regex.Matches(contents,@"(?ms)^lavfi\.quirc\.\d+\.payload=(.*?)(?=\n(?:lavfi\.quirc\.\d+\.corner\.0\.x=|\z)|\z)");
            return decoded.Select(m=>m.Groups[1].Value).Where(s=>s.Length>0).Distinct().ToArray();
        });
    }
    internal static Uri? Link(string code){
        if(code.Any(char.IsControl)||code.Length>2048||!Uri.TryCreate(code,UriKind.Absolute,out var url))return null;
        if(url.Scheme!="https"&&url.Scheme!="http"||url.UserInfo.Length!=0||url.IsLoopback||url.Host.Length==0)return null;
        return url;
    }
}
sealed partial class Editor {
    internal static Mark[] CoverFaces(IEnumerable<Rect> faces,Rect region){
        return faces.Select(box=>{
            box.Inflate(Max(4,box.Width*.16),Max(6,box.Height*.24));
            box.Offset(region.X,region.Y);
            return Rect.Intersect(Pixels.Outer(box),region);
        }).Where(b=>!b.IsEmpty).Select(b=>new Mark(Tool.Mask,b.TopLeft,b.BottomRight,Colors.Black,4)).ToArray();
    }
    async void ReadCodesOrFaces(bool faces){
        if(reading||Doc.Region.IsEmpty)return;
        Commit();reading=true;tools.IsEnabled=commands.IsEnabled=false;
        try{
            var state=Doc.State;var image=Doc.Output(false);
            Tell(faces?Tr("Windows에서 얼굴 위치를 찾는 중…"):Tr("QR 코드를 읽는 중…"),true);
            if(faces){
                var regions=await LocalOcr.Faces(image);
                if(!IsVisible||Doc.State!=state)return;
                var marks=CoverFaces(regions,Doc.Region);
                if(marks.Length>0){Doc.Add(marks);selected=-1;Refresh();}
                Tell(Trf("얼굴 {0}곳을 가렸습니다. 빠진 부분은 K로 직접 덮어 주세요.",marks.Length),true);
                return;
            }
            var codes=await QrCodes.Decode(image);
            if(!IsVisible||Doc.State!=state)return;
            if(codes.Length==0){Tell(Tr("QR 코드를 찾지 못했습니다. 코드와 흰 여백이 모두 보이게 선택하세요."));return;}
            tipBox.Visibility=Visibility.Collapsed;
            var win=Dialog(Tr("QR 코드 판독"),534);var list=Col();
            foreach(var value in codes){
                var field=new TextBox{Text=value,FontFamily=Korean,FontSize=15,Padding=new Thickness(10),
                    IsReadOnly=true,TextWrapping=TextWrapping.Wrap,MaxHeight=150,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
                var row=Row(Btn(Tr("내용 복사"),()=>{Clipboard.SetText(value);win.DialogResult=true;},"",Accent,"#FFFFFF"));
                if(QrCodes.Link(value) is Uri target){
                    row.Children.Add(Gap(Btn(Tr("브라우저로 열기"),()=>{
                        if(MessageBox.Show(win,Trf("이 사이트를 기본 브라우저에서 여시겠습니까?\n\n{0}\n{1}",target.IdnHost,target.AbsoluteUri),
                            Tr("Winshot  ·  주소 확인"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                            Process.Start(new ProcessStartInfo(target.AbsoluteUri){UseShellExecute=true});
                    }),8));
                }
                list.Children.Add(Gap(field,0,12));list.Children.Add(Gap(row,0,7,0,12));
            }
            win.Content=Box(Col(Txt(Trf("QR 코드 {0}개  ·  열기 전에 주소를 확인하세요.",codes.Length),14,Ink,true),
                new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=360},Btn(Tr("닫기"),()=>win.Close())),18,"#FFFFFF");
            if(win.ShowDialog()==true)Tell(Tr("QR 코드의 내용을 복사했습니다."));
        }catch(Exception ex){if(IsVisible){tipBox.Visibility=Visibility.Collapsed;Msg(ex.Message,this);}}
        finally{reading=false;tools.IsEnabled=commands.IsEnabled=true;}
    }
}
