namespace Winshot;

internal static partial class Check {
    static void Languages(bool preview){
        Test("Display language follows Windows independently of OCR, supports old settings and round trips",()=>{
            Verify(I18n.Resolve(null,"ko-KR")=="ko"&&I18n.Resolve("system","en-GB")=="en"&&I18n.Resolve("system","ja-JP")=="ja");
            foreach(var tag in new[]{"zh-CN","zh-SG","zh-Hans-HK"})Verify(I18n.Resolve("system",tag)=="zh-Hans",tag);
            foreach(var tag in new[]{"zh-TW","zh-MO","zh-HK","zh-Hant"})Verify(I18n.Resolve("system",tag)=="zh-Hant",tag);
            Verify(I18n.Resolve("ko","en-US")=="ko"&&I18n.Resolve("system","it-IT")=="en"&&I18n.Resolve("bad","ja-JP")=="ja");
            var file=At("old-settings.json");
            File.WriteAllText(file,"""{"Language":"ja","Delay":5,"History":false,"Preview":false,"AreaKey":"F8"}""");
            var old=Preferences.Read(file);
            Verify(old==new Preferences("ja",5,false,false,"F8","system"));
            foreach(var tag in I18n.Options.Select(p=>p.Code).Append("system").Append("unknown")){
                (old with{DisplayLanguage=tag}).Save(file);
                Verify(Preferences.Read(file)==(old with{DisplayLanguage=I18n.Normalize(tag)}));
            }
        });
        Test("All languages retain format arguments, file filters and user-supplied strings",()=>{
            try{
                foreach(var (code,native) in I18n.Options){
                    I18n.Select(code);
                    foreach(var key in I18n.Catalog.All.Keys){
                        var t=Tr(key);
                        Verify(t.Length>0&&(code=="ko"||!Regex.IsMatch(t,"[가-힣]")),"Missing translation "+code+" "+key);
                        var fmt=new Regex(@"\{\d+[^}]*\}");
                        IEnumerable<string> Slots(string s)=>fmt.Matches(s).Select(x=>x.Value).Order();
                        Verify(Slots(key).SequenceEqual(Slots(t)),"Placeholder mismatch "+code+" "+key);
                        if(fmt.IsMatch(key))_ = string.Format(CultureInfo.InvariantCulture,t,1.5,2,3,4,5,6);
                        if(key.Contains("|"))Verify(key.Split('|').Where((_,i)=>i%2==1&&key[0]!='|'||i%2==0&&key[0]=='|')
                            .SequenceEqual(t.Split('|').Where((_,i)=>i%2==1&&key[0]!='|'||i%2==0&&key[0]=='|')),"File filter "+key);
                    }
                    Verify(Trf("클립 {0:00}",3).Contains("03")&&Trf("클립 {0} · {1}",2,"내 문서{0}.mp4").EndsWith("내 문서{0}.mp4"));
                    Verify(PrivateData.Has("전라남도 여수시 예시로 123",PrivateField.Address));
                }
                Log("Catalog entries: "+I18n.Catalog.All.Count+" x "+I18n.Options.Length+" UI languages");
            }finally{I18n.Select("ko");}
        });
        Test("Launcher, language chooser, recorder and privacy controls switch without restart",()=>{
            var file=At("display-settings.json");new Preferences("ja",5,false,false,"F8").Save(file);
            var app=new Hub(file);
            try{
                foreach(var (code,native) in I18n.Options){
                    app.ApplyLanguage(code);
                    Verify(I18n.ActiveCode==code&&Preferences.Read(file).DisplayLanguage==code);
                    var card=app.LanguageCard(app.ApplyLanguage);
                    var home=(FrameworkElement)app.Content;
                    var f=Path.Combine(folder,code);Directory.CreateDirectory(f);
                    RenderView(home,Path.Combine(f,"home.png"),442);
                    RenderView(card,Path.Combine(f,"menu.png"));
                    Verify(home.ActualHeight<760&&card.ActualHeight<465,"Picker size");
                    var rec=new Recorder(app,new DRect(0,0,1280,720));
                    rec.TestBroadcast(f);
                    var review=new PrivacyReview(FieldSheet(),[],PrivateField.Resident|PrivateField.Phone|PrivateField.Address,false,"ko");
                    RenderView((FrameworkElement)review.Content,Path.Combine(f,"privacy.png"),1030,596);
                    review.Close();
                    if(preview&&code is "en" or "ja"){
                        var sample=VideoFile.Probe(ClipStudio.DemoPath).GetAwaiter().GetResult();
                        ClipStudio.TestPanels(ClipStudio.PracticePlan(sample),sample.Still(0,default).GetAwaiter().GetResult(),f,true);
                    }
                }
                app.ApplyLanguage("system");
                Verify(Preferences.Read(file)==new Preferences("ja",5,false,false,"F8"),"OCR or capture preferences changed");
                Verify(ActiveCode==I18n.SystemCode&&Preferences.Read(file).DisplayLanguage=="system");
                RenderView(app.LanguageCard(v=>{}),At("windows.png"));
            }finally{I18n.Select("ko");app.CloseFixture();}
        });
    }
    static void LanguagePopup(){
        var file=At("menu-settings.json");
        new Preferences("ko",3,false,true,"D").Save(file);
        var hub=new Hub(file);
        var frame=new DispatcherFrame();Exception? failure=null;
        async void UseMenu(){
            try{
                hub.Show();await Task.Delay(180);await hub.VerifyLanguagePopup(file,folder);
            }catch(Exception e){failure=e;}finally{hub.CloseFixture();I18n.Select("ko");frame.Continue=false;}
        }
        Dispatcher.CurrentDispatcher.BeginInvoke(UseMenu);Dispatcher.PushFrame(frame);
        if(failure!=null)throw failure;
    }
}

internal sealed partial class Hub {
    internal async Task VerifyLanguagePopup(string file,string folder){
        string[] codes=["en","ja","zh-Hans","zh-Hant","ko","system"];
        foreach(string code in codes){
            languageButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if(languages?.IsOpen!=true||languages.Child is not Border {Child:StackPanel items} panel)
                throw new Exception("Language button did not open");
            if(code=="en")Check.RenderView(panel,Path.Combine(folder,"languages.png"));
            int index=code=="system"?0:Array.FindIndex(I18n.Options,z=>z.Code==code)+1;
            var buttons=items.Children.OfType<Button>().ToArray();
            if(buttons.Length!=6)throw new Exception("Expected Windows and five manual choices");
            buttons[index].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(80);
            if(languages?.IsOpen==true||Preferences.Read(file)!=new Preferences("ko",3,false,true,"D",code)
                ||ActiveCode!=(code=="system"?I18n.SystemCode:code)||tray.ContextMenuStrip?.Items[0].Text!=Tr("Winshot 열기")
                ||ShortcutCount+FallbackCount!=7||hotLabel.Text!="Ctrl + Shift + D")
                throw new Exception("Language switch or tray failed "+code);
        }
    }
}
