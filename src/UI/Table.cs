using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Collections.Generic;

partial class Dashboard {
    const string Home="主页",WidgetPage="桌面小组件",SettingsPage="设置",ProfilePage="硬件适配";
    string page=Home;
    readonly Dictionary<string,Button> nav=new Dictionary<string,Button>();
    readonly HashSet<string> folded=new HashSet<string>(),opened=new HashSet<string>();
    List<Metric> filtered=new List<Metric>();
    bool Matches(Metric m,string key){
        return key==m.Device || key==m.Kind || (key==Home && pins.Contains(m.Id));
    }
    void Navigate(string key){
        if(page==WidgetPage && key!=WidgetPage){
            colors.IsOpen=false;fontPopup.IsOpen=false;
        }
        bool changed=page!=key;
        page=key;
        if(search.Text.Length>0)search.Clear();else Rebuild(true);
        if(changed && win.IsVisible && SystemParameters.ClientAreaAnimation){
            var view=Find<Grid>(key==WidgetPage?"WidgetEditor":key==ProfilePage?"ProfileEditor":key==SettingsPage?"SettingsView":"MonitorPage");
            var shift=new TranslateTransform();
            view.RenderTransform=shift;
            shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(8,0,TimeSpan.FromMilliseconds(170)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        }
    }
    bool compact;
    bool? manualPane;
    readonly List<TextBlock> navGroups=new List<TextBlock>();
    void UpdatePane(){
        bool small=manualPane??(Find<Grid>("Root").ActualWidth>0 && Find<Grid>("Root").ActualWidth<1100);
        if(compact==small)return;
        compact=small;
        Find<ColumnDefinition>("PaneWidth").Width=new GridLength(compact?64:212);
        foreach(var heading in navGroups)heading.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
        Btn("PaneToggle").ToolTip=compact?"展开导航栏":"收起导航栏";
        DrawNav();
    }
    void InitNav(){
        var stack=Find<StackPanel>("Navigation");
        foreach(string k in new[]{Home,WidgetPage}.Concat(Catalog.Devices).Concat(Catalog.Groups)){
            string key=k;
            if(key==Catalog.Cpu || key==Catalog.Temp){
                var label=Text(key==Catalog.Cpu?"按设备":"按类型",12,Art.Muted,true);
                label.Margin=new Thickness(13,14,0,6);stack.Children.Add(label);navGroups.Add(label);
            }
            var b=new Button{Height=36,Margin=new Thickness(0,1,0,1),BorderThickness=new Thickness(0),Padding=new Thickness(0),
                HorizontalContentAlignment=HorizontalAlignment.Stretch};
            System.Windows.Automation.AutomationProperties.SetName(b,key);
            nav[key]=b;b.Click+=(s,e)=>Navigate(key);stack.Children.Add(b);
        }
        nav[SettingsPage]=Btn("SettingsNav");
        Btn("SettingsNav").Click+=(s,e)=>Navigate(SettingsPage);
        Btn("OpenProfiles").Click+=(s,e)=>{SyncProfileFile(false);Navigate(ProfilePage);};
        Btn("BackToSettings").Click+=(s,e)=>Navigate(SettingsPage);
        foreach(int rate in new[]{1,2,5})
            Btn("SampleRate"+rate).Click+=(s,e)=>SetSampleRate(rate);
        Btn("PaneToggle").Click+=(s,e)=>{manualPane=!compact;UpdatePane();};
        Find<Grid>("Root").SizeChanged+=(s,e)=>{if(e.WidthChanged)UpdatePane();};
        DrawNav();
    }
    void DrawNav(){
        foreach(var pair in nav){
            string key=pair.Key;
            bool on=key==page || (key==SettingsPage && page==ProfilePage);
            var b=pair.Value;
            if(key==Catalog.Other)b.Visibility=catalog.Items.Any(m=>m.Kind==Catalog.Other)?Visibility.Visible:Visibility.Collapsed;
            b.Background=on?Art.Ink("Selected"):Brushes.Transparent;
            b.ToolTip=compact?(key==SettingsPage && profileDirty?"设置 · 硬件适配未保存":key):null;
            var p=new DockPanel();
            p.Children.Add(new Border{Background=on?Art.Ink(Art.Accent):Brushes.Transparent,
                Width=3,Height=16,CornerRadius=new CornerRadius(2)});
            var icon=Art.Icon(key,Art.White,17);
            icon.Margin=compact?new Thickness(0,0,3,0):new Thickness(10,0,13,0);
            p.Children.Add(icon);
            if(!compact){
                var count=Text(key==WidgetPage?"":catalog.Items.Count(m=>Matches(m,key)).ToString(),12,Art.Muted);
                if(key==WidgetPage){widgetNavStatus=count;UpdateWidgetNav();}
                if(key==SettingsPage){profileNav=count;UpdateProfileNav();}
                count.Margin=new Thickness(4,0,13,0);
                DockPanel.SetDock(count,Dock.Right);p.Children.Add(count);
                p.Children.Add(Text(key,14,Art.White));
            }
            b.Content=p;
        }
    }
    void SetSampleRate(int seconds){
        if(engine.Interval==seconds*1000)return;
        engine.Rate(seconds);
        Tool("Rate","time",seconds+" 秒");
        SaveSettings();
        if(page==SettingsPage)UpdateRateButtons();
    }
    void UpdateRateButtons(){
        foreach(int seconds in new[]{1,2,5}){
            bool selected=engine.Interval==seconds*1000;
            var option=Btn("SampleRate"+seconds);
            option.Background=selected?Art.Ink("AccentSoft"):Brushes.Transparent;
            option.Foreground=Art.Ink(selected?Art.Accent:Art.White);
            option.BorderBrush=selected?Art.Ink(Art.Accent):Art.Ink("Divider");
            System.Windows.Automation.AutomationProperties.SetItemStatus(option,selected?"已选中":"");
        }
    }
    void UpdateSettingsSummary(){
        var status=Label("SettingsProfileStatus");
        int matched=(catalog.HasCpuProfile?1:0)+(catalog.HasBoardProfile?1:0)+(catalog.HasGpuProfile?1:0);
        status.ToolTip=profileFileIssue;
        status.Text=profileFileIssue!=null?"请检查配置":profileDirty?"有未保存的更改":!catalog.HasSample?"等待采样":matched==0?"通用采集":"已匹配 "+matched+" / 3";
        status.Foreground=Art.Ink(profileFileIssue!=null?"Warning":profileDirty?Art.Accent:matched>0?"Success":Art.Muted);
    }
    class Values {
        public Metric M;
        public TextBlock[] Fields;
        public Spark Chart;
        public void Refresh(){
            Fields[0].Text=M.Text(M.Current);
            Fields[1].Text=M.Text(M.Low);
            Fields[2].Text=M.Text(M.High);
            Fields[3].Text=M.Text(M.Average);
            Chart.InvalidateVisual();
        }
    }
    readonly List<Values> rows=new List<Values>();
    readonly string[] headers={"当前值","最低值","最高值","平均值"};
    StackPanel body;
    ScrollViewer scroll;
    static void Layout(Grid g) {
        foreach(var weight in new[]{3.17,1.12,1.08,1.08,1.08,1.28})
            g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(weight,GridUnitType.Star)});
    }
    static void Cell(Grid g,UIElement element,int column){Grid.SetColumn(element,column);g.Children.Add(element);}
    void InitTable(){
        body=Find<StackPanel>("Rows");scroll=Find<ScrollViewer>("Scroll");
        var columns=Find<Grid>("Columns");Layout(columns);
        for(int i=0;i<6;i++){
            var t=Text(i==0?"传感器名称":i==5?"最近 60 秒":headers[i-1],12,i==1?Art.White:Art.Muted,true);
            t.TextAlignment=i==0?TextAlignment.Left:i==5?TextAlignment.Center:TextAlignment.Right;
            t.Margin=new Thickness(i==0?18:0,0,i==5?0:10,0);
            Cell(columns,t,i);
        }
    }
    void Rebuild(bool top) {
        var editor=Find<Grid>("WidgetEditor");
        bool showWidget=page==WidgetPage;
        bool showProfiles=page==ProfilePage;
        bool showSettings=page==SettingsPage;
        Find<Grid>("SettingsView").Visibility=showSettings?Visibility.Visible:Visibility.Collapsed;
        Find<Grid>("ProfileEditor").Visibility=showProfiles?Visibility.Visible:Visibility.Collapsed;
        var monitor=showWidget || showProfiles || showSettings?Visibility.Collapsed:Visibility.Visible;
        Find<Grid>("MonitorPage").Visibility=Find<Border>("SearchBar").Visibility=monitor;
        editor.Visibility=showWidget?Visibility.Visible:Visibility.Collapsed;
        if(showSettings){
            UpdateRateButtons();
            UpdateSettingsSummary();
            DrawNav();
            return;
        }
        if(showProfiles){
            OpenProfiles();
            DrawNav();
            return;
        }
        if(showWidget){
            if(draft==null)draft=layout.Copy();
            // The first sample can arrive after the user has opened this page.
            // Populate newly discovered device icons and names without losing edits.
            if(!PickerOpen)BuildWidgetEditor();
            DrawNav();
            return;
        }
        double offset=scroll.VerticalOffset;body.Children.Clear();rows.Clear();
        string term=search.Text.Trim();
        bool home=page==Home;
        var items=home?pins.Select(catalog.Get).Where(m=>m!=null):catalog.Items.Where(m=>Matches(m,page));
        filtered=items.Where(m=>term.Length==0 || m.Contains(term)).ToList();
        Find<Grid>("HomeArea").Visibility=Btn("AddCards").Visibility=home?Visibility.Visible:Visibility.Collapsed;
        Find<Border>("TableArea").Visibility=Find<UniformGrid>("Tiles").Visibility=home?Visibility.Collapsed:Visibility.Visible;
        Label("Hint").Text=home?"搜索主页卡片":"搜索"+page+"传感器";
        Btn("AddCards").IsEnabled=catalog.Items.Count>0;
        Label("Heading").Text=page;
        Label("Matches").Text=filtered.Count+" 项";
        Btn("Export").IsEnabled=filtered.Count>0;
        DrawNav();
        if(home){BuildCards(top);return;}
        cards.Children.Clear();liveCards.Clear();
        foreach(var refresh in tiles)refresh();
        var empty=Label("Empty");
        empty.Visibility=filtered.Count==0?Visibility.Visible:Visibility.Collapsed;
        empty.Text=frames==0?"正在读取本机传感器…":term.Length!=0?"当前分类中没有匹配项":"当前分类暂无可用传感器";
        foreach(var kind in Catalog.Groups) {
            var group=filtered.Where(m=>m.Kind==kind).ToList();
            if(group.Count==0)continue;
            bool show=term.Length>0 || !folded.Contains(kind);
            Section(kind,group.Count,show,false,term.Length>0);
            if(!show)continue;
            foreach(var m in group.Where(m=>m.Sub==""))Row(m);
            foreach(var part in group.Where(m=>m.Sub!="").GroupBy(m=>m.Sub)){
                bool always=term.Length>0;
                bool expand=always || opened.Contains(part.Key);
                Section(part.Key,part.Count(),expand,true,always);
                if(expand)foreach(var m in part)Row(m);
            }
        }
        scroll.ScrollToVerticalOffset(top?0:offset);
    }
    void Section(string title,int count,bool expanded,bool sub,bool locked){
        var p=new StackPanel{Orientation=Orientation.Horizontal};
        string color=sub?Art.Muted:Art.Tone(title);
        if(!locked){
            var arrow=Art.Icon(expanded?"down":"right",Art.Muted,16);
            arrow.Margin=new Thickness(0,0,9,0);p.Children.Add(arrow);
        }
        if(!sub){
            var icon=Art.Icon(title,color,17);icon.Margin=new Thickness(0,0,8,0);p.Children.Add(icon);
        }
        p.Children.Add(Text(title,14,Art.White,true));
        var total=Text(count.ToString(),12,Art.Muted);total.Margin=new Thickness(10,0,0,0);p.Children.Add(total);
        var b=new Button{Content=p,Height=sub?35:39,Background=Art.Ink(sub?"RowTint":"Selected"),BorderThickness=new Thickness(0),
            HorizontalContentAlignment=HorizontalAlignment.Left,Padding=new Thickness(sub?39:12,0,0,0)};
        if(!locked)b.Click+=(sender,e)=>{
            var set=sub?opened:folded;if(!set.Add(title))set.Remove(title);Rebuild(false);
        };
        else {b.Cursor=Cursors.Arrow;b.IsHitTestVisible=false;}
        body.Children.Add(b);
    }
    void Row(Metric m) {
        var grid=new Grid{Height=36,Background=Brushes.Transparent};
        Layout(grid);
        var name=new DockPanel();
        name.Children.Add(PinButton(m));
        var glyph=Art.Icon(m.Device,Art.Muted,15);glyph.Margin=new Thickness(0,0,10,0);name.Children.Add(glyph);
        var t=Text(m.Name,14,Art.White);t.Margin=new Thickness(0,0,6,0);
        t.ToolTip=m.NameInfo+"  ·  "+m.Source+(m.Note.Length>0?"\n"+m.Note:"")+"\n点击查看详情 · 右键重命名";
        name.Children.Add(t);Cell(grid,name,0);
        var v=new Values{M=m,Fields=new TextBlock[4],Chart=new Spark(CardColor(m)){Model=m,Margin=new Thickness(12,5,13,5)}};
        for(int i=0;i<4;i++){
            var tb=Text("",13,i==0?Art.White:Art.Muted,i==0);
            tb.TextAlignment=TextAlignment.Right;tb.Margin=new Thickness(0,0,10,0);
            tb.Typography.NumeralAlignment=FontNumeralAlignment.Tabular;
            Cell(grid,tb,i+1);v.Fields[i]=tb;
        }
        Cell(grid,v.Chart,5);rows.Add(v);v.Refresh();
        var border=new Border{Child=grid,BorderThickness=new Thickness(0,0,0,1),BorderBrush=Art.Ink("Divider"),Cursor=Cursors.Hand};
        grid.MouseEnter+=(s,e)=>grid.Background=Art.Ink("Hover");
        grid.MouseLeave+=(s,e)=>grid.Background=Brushes.Transparent;
        grid.MouseLeftButtonUp+=(s,e)=>{if(grid.IsMouseOver)Inspect(m);};
        grid.MouseRightButtonUp+=(s,e)=>{e.Handled=true;EditName(m);};
        body.Children.Add(border);
    }
    readonly List<Action> tiles=new List<Action>();
    void InitTiles(){
        Tile(Catalog.CTemp,"CPU 封装温度",Catalog.Cpu,"Blue",null);
        Tile(Catalog.CPower,"CPU 封装功耗",Catalog.Power,Art.Amber,null);
        Tile(Catalog.GTemp,"GPU 核心温度",Catalog.Card,"Teal",null);
        Tile(Catalog.GPower,"GPU 整卡功耗",Catalog.Power,Art.Purple,Catalog.G+"power");
    }
    void Tile(string id,string title,string icon,string color,string fallback) {
        var p=new Grid{ClipToBounds=true};
        p.RowDefinitions.Add(new RowDefinition{Height=new GridLength(26)});
        p.RowDefinitions.Add(new RowDefinition());
        var heading=new DockPanel();
        var glyph=Art.Icon(icon,color,17);glyph.Margin=new Thickness(0,0,8,0);heading.Children.Add(glyph);
        var caption=Text(title,14,Art.White,true);
        heading.Children.Add(caption);p.Children.Add(heading);
        var line=new DockPanel();Grid.SetRow(line,1);p.Children.Add(line);
        var n=Text("—",27,Art.White,true);line.Children.Add(n);
        var u=Text("",14,Art.Muted);u.Margin=new Thickness(5,8,0,0);line.Children.Add(u);
        var chart=new Spark(color){Margin=new Thickness(9,6,0,2)};line.Children.Add(chart);
        var tile=new Button{Content=p,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,
            Padding=new Thickness(15,9,13,10),Margin=new Thickness(5,0,5,0),Height=Double.NaN,
            Style=(Style)win.FindResource("CardStyle")};
        tile.Click+=(s,e)=>{if(chart.Model!=null)Inspect(chart.Model);};
        tile.MouseRightButtonUp+=(s,e)=>{if(chart.Model!=null){e.Handled=true;EditName(chart.Model);}};
        Find<UniformGrid>("Tiles").Children.Add(tile);
        tiles.Add(()=>{
            var board=id==Catalog.CTemp?catalog.Get(Catalog.BoardCpu):null;
            var m=board??catalog.Primary(id);
            caption.Text=m!=null && (m.CustomName!=null || m.Id!=id && m.Id!=fallback)?m.Name:title;
            tile.ToolTip=m==null?null:m.NameInfo+"  ·  "+m.Kind+"\n右键重命名";
            chart.Model=m;n.Text=m==null?"—":m.Text(m.Current,false);u.Text=m==null?"":m.Unit;
            chart.InvalidateVisual();
            tile.Cursor=m==null?Cursors.Arrow:Cursors.Hand;
        });
    }
    Metric detail;
    Values detailView;
    void Inspect(Metric m){
        CloseNameEditor();
        var overlay=Find<Grid>("Overlay");
        detail=m;
        if(m==null){overlay.Visibility=Visibility.Collapsed;detailView=null;return;}
        overlay.Visibility=Visibility.Visible;
        ShowPin(Btn("DetailPin"),m);
        Btn("Dismiss").Focus();
        var color=CardColor(m);
        Label("DetailName").Text=m.Name+"  ·  "+m.Kind;
        Label("DetailName").ToolTip=m.NameInfo;
        Label("DetailSource").Text=(m.Name==m.OriginalName?"":m.OriginalName+"    /    ")+m.Origin+"    /    "+m.Source;
        Label("DetailNote").Text=m.Note;
        Label("DetailID").Text=m.Id;
        var chart=new Spark(color,true){Model=m};
        var plot=Find<Grid>("Plot");plot.Children.Clear();plot.Children.Add(chart);
        var stats=Find<UniformGrid>("DetailStats");stats.Children.Clear();
        detailView=new Values{Chart=chart,M=m,Fields=new TextBlock[4]};
        for(int i=0;i<4;i++){
            var col=new StackPanel();col.Children.Add(Text(headers[i],12,Art.Muted));
            var val=Text("",20,i==0?color:Art.White,true);val.Margin=new Thickness(0,5,0,0);
            col.Children.Add(val);stats.Children.Add(col);detailView.Fields[i]=val;
        }
        RefreshValues();
    }
    void RefreshValues(){
        RefreshWidget();
        if(page==SettingsPage){UpdateSettingsSummary();return;}
        if(page==ProfilePage){RefreshProfiles();return;}
        if(page==WidgetPage){
            if(PickerOpen)foreach(var f in pickerRefresh)f();
            return;
        }
        foreach(var v in rows)v.Refresh();
        if(page==Home){foreach(var card in liveCards)card.Update();}
        else foreach(var f in tiles)f();
        if(PickerOpen)foreach(var f in pickerRefresh)f();
        if(detailView!=null){
            detailView.Refresh();
            Label("DetailCount").Text="累计有效样本  "+detail.Count;
            double range=detail.Timeline.Count==0?0:detail.Timeline.Last().Item1-detail.Timeline.Peek().Item1;
            Label("DetailRange").Text=range<0.5?"当前采样":("最近 "+Math.Round(range)+" 秒");
        }
    }
}
