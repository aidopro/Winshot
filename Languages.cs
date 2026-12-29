namespace Winshot;

// Only resource keys go through Tr. User text, OCR and project data stay as entered.
// Changing the app language never changes number parsing, filenames, or the OS.
internal static partial class I18n {
    internal static readonly (string Code,string Native)[] Options=[
        ("ko","한국어"),("en","English"),("ja","日本語"),("zh-Hans","简体中文"),("zh-Hant","繁體中文")
    ];
    static readonly FontFamily[] Fonts=[
        new("Segoe UI, Malgun Gothic"),new("Segoe UI, Malgun Gothic"),
        new("Segoe UI, Yu Gothic UI, Meiryo, Malgun Gothic"),
        new("Segoe UI, Microsoft YaHei UI, Microsoft YaHei, Malgun Gothic"),
        new("Segoe UI, Microsoft JhengHei UI, Microsoft JhengHei, Malgun Gothic")
    ];
    static volatile int index;
    internal static string Native=>Options[index].Native;
    internal static string ActiveCode=>Options[index].Code;
    internal static FontFamily TypefaceFamily=>Fonts[index];
    internal static string Normalize(string? code)=>Options.Any(x=>x.Code==code)?code!:"system";
    internal static string Resolve(string? setting,string uiCulture){
        if(Normalize(setting)!="system")return setting!;
        var tags=uiCulture.ToLowerInvariant().Replace('_','-').Split('-');
        return tags[0] switch{
            "ko"=>"ko","ja"=>"ja",
            "zh" when tags.Contains("hans")=>"zh-Hans",
            "zh" when tags.Any(t=>t is "hant" or "hk" or "tw" or "mo" or "cht")=>"zh-Hant",
            "zh"=>"zh-Hans",_=>"en"
        };
    }
    internal static string SystemCode=>Resolve("system",CultureInfo.CurrentUICulture.Name);
    internal static string SystemName=>Options.First(x=>x.Code==SystemCode).Native;
    internal static void Select(string? setting){
        var code=Resolve(setting,CultureInfo.CurrentUICulture.Name);
        index=Array.FindIndex(Options,x=>x.Code==code);
    }
    internal static string Tr(string key){
        int i=index;
        return i==0?key:Catalog.All.TryGetValue(key,out var translations)?translations[i-1]:key;
    }
    internal static string Trf(string key,params object?[] args)=>string.Format(CultureInfo.CurrentCulture,Tr(key),args);
}
internal sealed partial class Hub {
    Button languageButton=null!;
    Popup? languages;
    static FrameworkElement Globe(string color){
        var p=new System.Windows.Shapes.Path{
            Data=Geometry.Parse("M 8,0.8 A 7.2,7.2 0 1 0 8,15.2 A 7.2,7.2 0 1 0 8,0.8 M 8,0.8 C 3.5,4 3.5,12 8,15.2 C 12.5,12 12.5,4 8,0.8 M 1,8 L 15,8"),
            Width=16,Height=16,Stroke=B(color),StrokeThickness=1.2,VerticalAlignment=VerticalAlignment.Center};
        return p;
    }
    Button LanguageControl(){
        var button=Btn(Row(Globe("#A3CDFF"),Gap(Txt(I18n.Native,12,"#EDF4FF",true),7),Gap(Txt("⌄",13,"#A3CDFF"),7)),ShowLanguages,
            Tr("표시 언어")+"  /  Language","#263247","#F5F8FF",0,30);
        button.Padding=new Thickness(10,0,10,0);
        System.Windows.Automation.AutomationProperties.SetName(button,Tr("표시 언어")+" / Language");
        return languageButton=button;
    }
    void ShowLanguages(){
        if(languages?.IsOpen==true){languages.IsOpen=false;return;}
        var menu=new Popup{PlacementTarget=languageButton,Placement=PlacementMode.Bottom,StaysOpen=false,
            AllowsTransparency=true,HorizontalOffset=-185,VerticalOffset=5};
        languages=menu;
        var card=LanguageCard(code=>{menu.IsOpen=false;ApplyLanguage(code);});
        menu.Child=card;
        card.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){menu.IsOpen=false;languageButton.Focus();e.Handled=true;}
            else if(e.Key is Key.Up or Key.Down){
                (Keyboard.FocusedElement as UIElement)?.MoveFocus(new TraversalRequest(e.Key==Key.Up?FocusNavigationDirection.Previous:FocusNavigationDirection.Next));e.Handled=true;
            }
        };
        menu.Closed+=(_,_)=>{if(languages==menu)languages=null;};
        menu.Opened+=(_,_)=>card.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        menu.IsOpen=true;
    }
    internal Border LanguageCard(Action<string> choose){
        var body=Col(Gap(Row(Globe("#99C7FF"),Gap(Txt(Tr("표시 언어")+(ActiveCode=="en"?"":"   /   Language"),14,"#F4F7FE",true),8)),9,5,0,11));
        void Item(string code,string name,string note){
            bool active=code==prefs.DisplayLanguage;
            var row=new DockPanel();
            var tick=Txt(active?"✓":"",15,"#9FD1FF",true);tick.Width=25;
            var right=Txt(note,12,active?"#CBDFF9":"#ACB7CA");
            DockPanel.SetDock(right,Dock.Right);row.Children.Add(right);row.Children.Add(tick);
            row.Children.Add(Txt(name,13,active?"#E7F4FF":"#EEF1F6",active));
            var item=Btn(row,()=>choose(code),name,active?"#26476D":"#20232D","#F6F8FF",0,37);
            item.HorizontalContentAlignment=HorizontalAlignment.Stretch;item.Padding=new Thickness(10,0,12,0);
            System.Windows.Automation.AutomationProperties.SetName(item,name);
            body.Children.Add(Gap(item,0,1,0,1));
        }
        Item("system",Tr("Windows 설정 따르기"),I18n.SystemName);
        body.Children.Add(Gap(new Border{Height=1,Background=B("#383E4B")},6,7,6,7));
        foreach(var (code,name) in I18n.Options){
            string label=Tr(code switch{"ko"=>"한국어","en"=>"영어","ja"=>"일본어","zh-Hans"=>"중국어 간체",_=>"중국어 번체"});
            Item(code,name,name==label?"":label);
        }
        body.Children.Add(Gap(Txt(Tr("지원하지 않는 언어는 영어로 표시합니다."),11.5,"#AEBBCF"),10,9,10,4));
        var card=Box(body,10,"#20232D",13);card.Width=316;card.BorderThickness=new Thickness(1);card.BorderBrush=B("#465164");
        KeyboardNavigation.SetTabNavigation(card,KeyboardNavigationMode.Cycle);
        return card;
    }
    internal void ApplyLanguage(string requested){
        popup?.Close();
        prefs=prefs with{DisplayLanguage=I18n.Normalize(requested)};
        I18n.Select(prefs.DisplayLanguage);
        BuildHome();
        if(initiated){
            BuildTray();
            if(ShortcutErrors.Count>0){
                status.Text=Tr("등록이 제한된 단축키는 이 창에서 작동합니다.");
                status.ToolTip=Tr("전역 단축키 등록 실패  ")+string.Join(", ",ShortcutErrors);
            }
        }
        try{prefs.Save(settingsFile);}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){status.Text=Tr("언어 설정을 저장하지 못했습니다. 이번 실행에만 적용됩니다.");}
        languageButton.Focus();
    }
}
