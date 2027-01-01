using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

// Only installed families can be selected. Store the stable family name;
// localized names are used for display and search.
static class WidgetFonts {
    static readonly XmlLanguage Chinese=XmlLanguage.GetLanguage("zh-CN");
    static readonly FontFamily fallback=new FontFamily("Segoe UI, Microsoft YaHei UI");
    public static readonly FontFamily[] Families=Fonts.SystemFontFamilies
        .Where(f=>!String.IsNullOrWhiteSpace(f.Source)).OrderBy(f=>Display(f)).ToArray();
    public static string Display(FontFamily family){
        string name;
        return family.FamilyNames.TryGetValue(Chinese,out name)?name:family.Source;
    }
    public static FontFamily Find(string name){
        return Families.FirstOrDefault(f=>String.Equals(f.Source,name,StringComparison.OrdinalIgnoreCase));
    }
    public static FontFamily Resolve(string name){
        var family=Find(name);
        return family==null || family.Source=="Segoe UI"?fallback:
            new FontFamily(family.Source+", Segoe UI, Microsoft YaHei UI");
    }
}

partial class Dashboard {
    Popup fontPopup;
    Slider widgetSize,widgetGap;
    CheckBox widgetBold;
    TextBox fontQuery;
    bool syncingType;
    void InitWidgetType(){
        fontPopup=Find<Popup>("WidgetFontPopup");
        widgetSize=Find<Slider>("LayoutSize");
        widgetGap=Find<Slider>("LayoutGap");
        widgetBold=Find<CheckBox>("LayoutBold");
        fontQuery=Find<TextBox>("FontQuery");
        Btn("LayoutFont").Click+=(s,e)=>{
            if(fontQuery.Text.Length==0)FillWidgetFonts();else fontQuery.Clear();
            fontPopup.IsOpen=true;
            fontQuery.Focus();
        };
        fontQuery.TextChanged+=(s,e)=>{if(EditingWidget)FillWidgetFonts();};
        fontPopup.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape){fontPopup.IsOpen=false;Btn("LayoutFont").Focus();e.Handled=true;}
            if(fontQuery.IsKeyboardFocused && (e.Key==Key.Enter || e.Key==Key.Down)){
                var list=Find<StackPanel>("FontList");
                if(list.Children.Count==0)return;
                var first=(Button)list.Children[0];
                if(e.Key==Key.Enter)SelectWidgetFont((FontFamily)first.Tag);
                else first.Focus();
                e.Handled=true;
            }
        };
        widgetSize.ValueChanged+=(s,e)=>ApplyWidgetType();
        widgetGap.ValueChanged+=(s,e)=>ApplyWidgetType();
        widgetBold.Checked+=(s,e)=>ApplyWidgetType();
        widgetBold.Unchecked+=(s,e)=>ApplyWidgetType();
    }
    void FillWidgetFonts(){
        string q=fontQuery.Text.Trim();
        Label("FontHint").Visibility=fontQuery.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        var list=Find<StackPanel>("FontList");list.Children.Clear();
        var matches=WidgetFonts.Families.Where(f=>q.Length==0 || f.Source.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0 ||
            f.FamilyNames.Values.Any(n=>n.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0));
        foreach(var family in matches.OrderByDescending(f=>q.Length==0?f.Source==draft.FontName:
            String.Equals(WidgetFonts.Display(f),q,StringComparison.OrdinalIgnoreCase) || String.Equals(f.Source,q,StringComparison.OrdinalIgnoreCase))){
            bool selected=family.Source==draft.FontName;
            var line=new DockPanel();
            var sample=Text("CPU 38 °C",14,selected?Art.Accent:Art.Muted);
            sample.FontFamily=family;sample.Width=90;sample.TextAlignment=TextAlignment.Right;
            DockPanel.SetDock(sample,Dock.Right);line.Children.Add(sample);
            line.Children.Add(Text(WidgetFonts.Display(family),13,selected?Art.Accent:Art.White,selected));
            var button=new Button{Tag=family,Content=line,Height=34,Padding=new Thickness(9,0,10,0),
                BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,
                Background=Art.Ink(selected?"Selected":"Popup"),ToolTip=family.Source};
            button.Click+=(s,e)=>SelectWidgetFont((FontFamily)((Button)s).Tag);
            list.Children.Add(button);
        }
        Label("FontEmpty").Visibility=list.Children.Count==0?Visibility.Visible:Visibility.Collapsed;
        Find<ScrollViewer>("FontScroll").ScrollToTop();
    }
    void SelectWidgetFont(FontFamily family){
        draft.FontName=family.Source;
        fontPopup.IsOpen=false;
        Btn("LayoutFont").Focus();
        ApplyWidgetType();
    }
    void SyncWidgetType(){
        syncingType=true;
        try{
            widgetSize.Value=draft.FontSize;
            widgetGap.Value=draft.LineGap;
            widgetBold.IsChecked=draft.Bold;
        }finally{syncingType=false;}
        WidgetTypeLabels();
    }
    void WidgetTypeLabels(){
        var family=WidgetFonts.Find(draft.FontName);
        Label("LayoutFontName").Text=family==null?"Segoe UI（替代）":WidgetFonts.Display(family);
        Btn("LayoutFont").ToolTip=family==null?"未安装 "+draft.FontName+"，已使用 Segoe UI":draft.FontName;
        Label("LayoutSizeValue").Text=draft.FontSize+" px";
        Label("LayoutGapValue").Text=draft.LineGap+" px";
    }
    void ApplyWidgetType(){
        if(syncingType || !EditingWidget)return;
        draft.FontSize=(int)widgetSize.Value;
        draft.LineGap=(int)widgetGap.Value;
        draft.Bold=widgetBold.IsChecked==true;
        WidgetTypeLabels();
        preview.Build(draft,catalog);
        RefreshWidgetPreview();
        WidgetSaveStatus();
    }
}
