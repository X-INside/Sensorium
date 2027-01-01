using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using Microsoft.Win32;

// One palette for the XAML shell and controls built in code. Literal user
// colors (including sensor and shadow colors) deliberately bypass this table.
static class Fluent {
    static readonly Dictionary<string,SolidColorBrush> palette=new Dictionary<string,SolidColorBrush>();
    static readonly Dictionary<string,SolidColorBrush> sources=new Dictionary<string,SolidColorBrush>();
    const string Personalize=@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    public static bool Light {get;private set;}
    public static bool Transparent {get;private set;}
    static Fluent(){ReadSystem();}
    public static bool Lookup(string name,out SolidColorBrush brush){return palette.TryGetValue(name,out brush);}
    public static void Bind(Window win){
        foreach(var pair in palette)win.Resources[pair.Key]=pair.Value;
    }
    static void Set(string key,Color value){
        SolidColorBrush brush;
        if(!sources.TryGetValue(key,out brush)){
            // WPF freezes static resources on first use. Keep the same live
            // brush for XAML and code, including dialogs already on screen.
            sources[key]=new SolidColorBrush(value);
            palette[key]=new SolidColorBrush();
            BindingOperations.SetBinding(palette[key],SolidColorBrush.ColorProperty,
                new Binding("Color"){Source=sources[key],Mode=BindingMode.OneWay});
        }
        else if(brush.Color!=value)brush.Color=value;
    }
    static Color Parse(string code){return (Color)ColorConverter.ConvertFromString("#"+code);}
    static void Pair(string key,string dark,string light){Set(key,Parse(Light?light:dark));}
    static bool Enabled(string key,bool fallback){
        try{return Object.Equals(Registry.GetValue(Personalize,key,fallback?1:0),1);}
        catch{return fallback;}
    }
    public static void ReadSystem(){
        Transparent=Enabled("EnableTransparency",true) && !SystemParameters.HighContrast;
        Apply(Enabled("AppsUseLightTheme",false));
    }
    internal static void Apply(bool light){
        Light=light;
        Pair("Base","202020","F3F3F3");
        Pair("Layer","0DFFFFFF","80FFFFFF");
        Pair("Card","343434","FFFFFF");
        Pair("CardEdge","46000000","17000000");
        Pair("Divider","1DFFFFFF","18000000");
        Pair("RowTint","07FFFFFF","06000000");
        Pair("Fill","12FFFFFF","BBFFFFFF");
        Pair("ButtonEdge","18FFFFFF","1B000000");
        Pair("Hover","14FFFFFF","0E000000");
        Pair("Press","0AFFFFFF","19000000");
        Pair("Selected","1AFFFFFF","11000000");
        Pair("Input","13FFFFFF","DEFFFFFF");
        Pair("FocusInput","202020","FFFFFF");
        Pair("InputLine","9BFFFFFF","76000000");
        Pair("Popup","2C2C2C","FCFCFC");
        Pair("Footer","242424","F4F4F4");
        Pair("Smoke","62000000","4D000000");
        Pair("TextPrimary","FFFFFF","1A1A1A");
        Pair("Secondary","CCCCCC","585858");
        Pair("Tertiary","ACACAC","656565");
        Pair("Track","888888","888888");
        Pair("Knob","454545","FFFFFF");
        Pair("OnAccent","101010","FFFFFF");
        Pair("Success","6CCB5F","0F7B0F");
        Pair("Warning","FCE100","9D5D00");
        Pair("Error","FF9999","BC1B28");
        Pair("Teal","53DED0","007F78");
        Pair("Blue","72BEFF","0067C0");
        Pair("Orange","FFB875","AA5100");
        Pair("Purple","BEA4FF","7046C0");
        Pair("Green","80D9A1","107C41");
        Pair("Rose","FF9DAF","B03160");
        Color accent=Parse(light?"0067C0":"60CDFF");
        try{
            var ramp=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent","AccentPalette",null) as byte[];
            int i=light?16:4;
            if(ramp!=null && ramp.Length>=24){
                var c=Color.FromRgb(ramp[i],ramp[i+1],ramp[i+2]);
                double y=.2126*c.ScR+.7152*c.ScG+.0722*c.ScB;
                if(light?y<.184:y>.25)accent=c;
            }
        }catch{}
        Set("Accent",accent);
        Set("AccentSoft",Color.FromArgb(light?(byte)23:(byte)39,accent.R,accent.G,accent.B));
        if(SystemParameters.HighContrast){
            foreach(string k in new[]{"Base","Card","Input","FocusInput","Knob","Popup","Footer","Layer","Fill"})Set(k,SystemColors.WindowColor);
            foreach(string k in new[]{"TextPrimary","Secondary","Tertiary","Divider","Track","CardEdge","ButtonEdge","InputLine",
                "Teal","Blue","Orange","Purple","Green","Rose","Success","Warning","Error"})Set(k,SystemColors.WindowTextColor);
            Set("Accent",SystemColors.HighlightColor);Set("OnAccent",SystemColors.HighlightTextColor);
        }
    }
}

partial class Dashboard {
    const int DarkMode=20,WindowCorners=33,SystemBackdrop=38;
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int bytes);
    bool micaActive,appearancePending;
    void InitAppearance(){
        Fluent.Bind(win);
        win.SourceInitialized+=(s,e)=>{
            // The first dashboard can be opened hours after a tray-only login.
            Fluent.ReadSystem();
            var source=HwndSource.FromHwnd(new WindowInteropHelper(win).Handle);
            source.AddHook(AppearanceMessage);
            ApplyBackdrop(source);
        };
    }
    IntPtr AppearanceMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
        // Settings, theme, composition or DWM color changed.
        if(!appearancePending && (message==0x1A || message==0x31A || message==0x31E || message==0x320)){
            appearancePending=true;
            Dispatch(()=>{
                appearancePending=false;
                var source=HwndSource.FromHwnd(hwnd);
                if(source==null || closing)return;
                Fluent.ReadSystem();
                ApplyBackdrop(source);
                RefreshValues();
            });
        }
        return IntPtr.Zero;
    }
    void ApplyBackdrop(HwndSource source){
        var chrome=WindowChrome.GetWindowChrome(win);
        bool enabled=false;
        if(Environment.OSVersion.Version.Build>=22000){
            int dark=Fluent.Light?0:1,round=2;
            DwmSetWindowAttribute(source.Handle,DarkMode,ref dark,4);
            DwmSetWindowAttribute(source.Handle,WindowCorners,ref round,4);
            int material=Fluent.Transparent?2:1;
            enabled=DwmSetWindowAttribute(source.Handle,SystemBackdrop,ref material,4)==0 && material==2;
        }
        if(enabled!=micaActive){
            micaActive=enabled;
            chrome.GlassFrameThickness=enabled?new Thickness(-1):new Thickness(0);
        }
        var frame=Find<Border>("Frame");
        if(enabled){
            source.CompositionTarget.BackgroundColor=Colors.Transparent;
            frame.Background=win.Background=Brushes.Transparent;
        }else frame.Background=win.Background=Art.Ink("Base");
    }
}
