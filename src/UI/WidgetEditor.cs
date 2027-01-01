using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

partial class Dashboard {
    WidgetLayout draft;
    bool EditingWidget { get {return page==WidgetPage && draft!=null;} }
    TextBlock widgetNavStatus;
    readonly WidgetPanel preview=new WidgetPanel();
    readonly Dictionary<WidgetItem,TextBlock> draftValues=new Dictionary<WidgetItem,TextBlock>();
    StackPanel editorRows;
    ScrollViewer editorScroll;
    Slider blur,outline;
    bool savedInEditor;
    Popup colors;
    void InitWidgetEditor(){
        editorRows=Find<StackPanel>("LayoutRows");
        editorScroll=Find<ScrollViewer>("LayoutScroll");
        Find<Border>("LayoutPreview").Child=preview;
        blur=Find<Slider>("LayoutBlur");
        outline=Find<Slider>("LayoutOutline");
        Btn("LayoutAdd").Click+=(s,e)=>OpenPicker();
        Btn("LayoutSave").Click+=(s,e)=>SaveWidgetLayout();
        Btn("LayoutCancel").Click+=(s,e)=>{
            draft=layout.Copy();
            savedInEditor=false;
            BuildWidgetEditor();
        };
        Btn("LayoutReset").Click+=(s,e)=>{
            draft=WidgetLayout.ForCatalog(catalog);
            BuildWidgetEditor();
            editorScroll.ScrollToTop();
        };
        blur.ValueChanged+=(s,e)=>{
            if(!EditingWidget)return;
            draft.Blur=(int)blur.Value;
            UpdateBlur();
            preview.Restyle(draft);
            WidgetSaveStatus();
        };
        outline.ValueChanged+=(s,e)=>{
            if(!EditingWidget)return;
            draft.OutlineTenths=(int)Math.Round(outline.Value*10);
            UpdateBlur();
            preview.Restyle(draft);
            WidgetSaveStatus();
        };
        InitWidgetColors();
        InitWidgetType();
    }
    void UpdateBlur(){
        Label("LayoutBlurValue").Text=draft.Blur==0?"关闭":draft.Blur+" px";
        Label("LayoutOutlineValue").Text=draft.OutlineTenths==0?"关闭":(draft.OutlineTenths/10.0).ToString("0.0")+" px";
    }
    void WidgetSaveStatus(){
        bool dirty=!draft.SameAs(layout);
        Btn("LayoutCancel").IsEnabled=dirty;
        UpdateWidgetNav();
        var status=Label("LayoutError");
        status.Foreground=Art.Ink(dirty?Art.Muted:Art.Accent);
        status.Text=dirty?"有未保存的修改":savedInEditor?"已保存":"";
    }
    void SaveWidgetLayout(){
        colors.IsOpen=false;fontPopup.IsOpen=false;
        try{
#if !VALIDATE
            draft.Save(layoutPath);
#endif
        }catch(Exception ex){
            Label("LayoutError").Foreground=Art.Ink("Error");
            Label("LayoutError").Text="保存失败 · "+ex.Message;
            return;
        }
        // Keep the draft and its controls alive. Further edits must not leak
        // into the desktop or change the last saved state when cancelled.
        initialLayout=false;
        layout=draft.Copy();
        widget.SetLayout(layout,catalog);
        RefreshWidget();
        savedInEditor=true;
        WidgetSaveStatus();
    }
    void UpdateWidgetNav(){
        if(widgetNavStatus==null)return;
        bool pending=draft!=null && !draft.SameAs(layout);
        widgetNavStatus.Text=pending?"未保存":layout.Items.Count.ToString();
        widgetNavStatus.Foreground=Art.Ink(pending?Art.Accent:Art.Muted);
    }
    void RefreshWidgetPreview(){
        if(PickerOpen)return;
        preview.Refresh(catalog,engine.Paused,failed,frames==0);
        foreach(var pair in draftValues){
            var metric=catalog.Get(pair.Key.Id);
            pair.Value.Text=metric==null || failed?"—":metric.Text(metric.Current);
        }
    }
    void BuildWidgetEditor(){
        editorRows.Children.Clear();
        draftValues.Clear();
        foreach(var item in draft.Items)AddWidgetRow(item);
        Label("LayoutCount").Text=draft.Items.Count+" 项";
        Label("LayoutEmpty").Visibility=draft.Items.Count==0?Visibility.Visible:Visibility.Collapsed;
        preview.SetSurface(widgetGlass.IsChecked==true && !widget.Glass.Unavailable,shade.Value);
        SyncWidgetType();
        preview.Build(draft,catalog);
        blur.Value=draft.Blur;
        outline.Value=draft.OutlineTenths/10.0;
        UpdateBlur();
        RefreshWidgetPreview();
        WidgetSaveStatus();
    }
    void AddWidgetRow(WidgetItem item){
        var m=catalog.Get(item.Id);
        var row=new DockPanel();
        var frame=new Border{Height=39,BorderThickness=new Thickness(0,1,0,1),BorderBrush=Brushes.Transparent,
            Background=Art.Ink(editorRows.Children.Count%2==0?"Card":"RowTint"),Child=row};
        var grip=new Thumb{Width=39,Cursor=Cursors.SizeNS,Template=(ControlTemplate)win.FindResource("DragGrip"),ToolTip="上下拖动调整顺序"};
        row.Children.Add(grip);
        BindWidgetDrag(grip,frame,item);
        var remove=new Button{Content=Glyph(0xE711,11),Width=38,Height=29,Style=(Style)win.FindResource("Bare"),ToolTip="从小组件移除"};
        System.Windows.Automation.AutomationProperties.SetName(remove,"移除 "+item.Name(m));
        remove.Click+=(s,e)=>{draft.Items.Remove(item);BuildWidgetEditor();};
        DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
        foreach(bool shadow in new[]{true,false}){
            var chip=new Border{Width=27,Height=17,CornerRadius=new CornerRadius(5),BorderThickness=new Thickness(1),
                BorderBrush=Art.Ink("Track"),Background=Art.Ink(shadow?item.ShadowColor:item.TextColor)};
            var button=new Button{Content=chip,Width=54,Height=30,Style=(Style)win.FindResource("Bare"),
                ToolTip=shadow?"设置阴影和描边颜色":"设置文字颜色"};
            bool editShadow=shadow;
            System.Windows.Automation.AutomationProperties.SetName(button,item.Name(m)+(shadow?" 阴影颜色":" 文字颜色"));
            button.Click+=(s,e)=>OpenWidgetColor(item,editShadow,button,chip);
            DockPanel.SetDock(button,Dock.Right);row.Children.Add(button);
        }
        var value=Text("",13,Art.Muted,true);
        value.Margin=new Thickness(0,0,12,0);value.Width=114;value.TextAlignment=TextAlignment.Right;
        DockPanel.SetDock(value,Dock.Right);row.Children.Add(value);
        draftValues[item]=value;
        if(m!=null){
            var icon=Art.Icon(m.Device,Art.Muted,15);icon.Margin=new Thickness(3,0,9,0);
            row.Children.Add(icon);
        }
        var title=Text(item.Name(m));
        title.ToolTip=m==null?item.Id:m.Device+"  ·  "+m.Kind+"  ·  "+m.NameInfo;
        row.Children.Add(title);
        editorRows.Children.Add(frame);
    }
    void BindWidgetDrag(Thumb grip,Border row,WidgetItem item){
        Border marker=null;
        int gap=-1;
        double start=0;
        Action clear=()=>{
            if(marker!=null){
                marker.BorderBrush=Brushes.Transparent;
                marker.BorderThickness=new Thickness(0,1,0,1);
                marker=null;
            }
        };
        grip.DragStarted+=(s,e)=>{
            start=grip.TranslatePoint(new Point(0,e.VerticalOffset),editorRows).Y;
            gap=-1;row.Opacity=0.55;
        };
        grip.DragDelta+=(s,e)=>{
            double y=start+e.VerticalChange,visibleY=y-editorScroll.VerticalOffset;
            if(visibleY<28)editorScroll.ScrollToVerticalOffset(editorScroll.VerticalOffset-16);
            if(visibleY>editorScroll.ActualHeight-28)editorScroll.ScrollToVerticalOffset(editorScroll.VerticalOffset+16);
            int target=(int)Math.Floor(y/row.ActualHeight+0.5);
            gap=Math.Max(0,Math.Min(draft.Items.Count,target));
            clear();
            bool end=gap==draft.Items.Count;
            marker=(Border)editorRows.Children[end?gap-1:gap];
            marker.BorderThickness=end?new Thickness(0,0,0,2):new Thickness(0,2,0,0);
            marker.BorderBrush=Art.Ink(Art.Accent);
        };
        grip.DragCompleted+=(s,e)=>{
            clear();row.Opacity=1;
            if(e.Canceled || gap<0)return;
            draft.Move(item,gap);
            BuildWidgetEditor();
        };
    }

    readonly Slider[] rgb=new Slider[3];
    TextBox hex;
    WidgetItem colorItem;
    Border colorChip;
    string originalColor;
    bool coloringShadow,updatingColor;
    void InitWidgetColors(){
        colors=Find<Popup>("ColorPopup");
        colors.Placement=PlacementMode.Left;
        hex=Find<TextBox>("ColorHex");
        foreach(string code in new[]{"FFFFFF","CAD6E7","94A7BF","52657F","334259","192438","0B1019","000000",
            "FFFF80","FFFF00","FFC264","FE924F","FF8080","FF5583","EE89F2","B298FF",
            "A1F177","50E69F","58E2CB","00FFFF","67C4FF","5494FF","8288F3","5E54D6"}){
            string color=code;
            var b=new Button{Style=(Style)win.FindResource("Bare"),Width=28,Height=28,ToolTip="#"+color,
                Content=new Border{Width=21,Height=21,BorderThickness=new Thickness(1),BorderBrush=Art.Ink("Divider"),
                    Background=Art.Ink(color),CornerRadius=new CornerRadius(5)}};
            b.Click+=(s,e)=>SetWidgetColor(color);
            Find<UniformGrid>("ColorChips").Children.Add(b);
        }
        for(int i=0;i<3;i++){
            var line=new DockPanel{Height=26};
            var name=Text("RGB"[i].ToString(),12,new[]{"Rose","Green","Blue"}[i],true);name.Width=22;
            var value=Text("",12,Art.Muted);value.Width=32;value.TextAlignment=TextAlignment.Right;
            line.Children.Add(name);DockPanel.SetDock(value,Dock.Right);line.Children.Add(value);
            var slider=new Slider{Minimum=0,Maximum=255,TickFrequency=1,Style=(Style)win.FindResource("LevelSlider"),
                VerticalAlignment=VerticalAlignment.Center};
            rgb[i]=slider;line.Children.Add(slider);value.Text="0";
            slider.ValueChanged+=(s,e)=>{
                value.Text=((int)slider.Value).ToString();
                if(!updatingColor)SetWidgetColor(String.Concat(rgb.Select(r=>((int)r.Value).ToString("X2"))));
            };
            Find<StackPanel>("ColorChannels").Children.Add(line);
        }
        hex.TextChanged+=(s,e)=>{
            if(updatingColor)return;
            string code=hex.Text.Trim();
            if(code.StartsWith("#"))code=code.Substring(1);
            bool valid=WidgetItem.IsColor(code);
            ValidateHex(valid);
            if(valid)SetWidgetColor(code.ToUpperInvariant(),false);
        };
        Btn("ColorDone").Click+=(s,e)=>colors.IsOpen=false;
        colors.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape){SetWidgetColor(originalColor);colors.IsOpen=false;e.Handled=true;}
            if(e.Key==Key.Enter && Btn("ColorDone").IsEnabled){colors.IsOpen=false;e.Handled=true;}
        };
    }
    void ValidateHex(bool valid){
        Find<Border>("HexFrame").BorderBrush=Art.Ink(valid?"InputLine":"Error");
        Btn("ColorDone").IsEnabled=valid;
    }
    void PrepareWidgetColor(WidgetItem item,bool shadow,Border chip){
        colorItem=item;coloringShadow=shadow;colorChip=chip;
        originalColor=shadow?item.ShadowColor:item.TextColor;
        Label("ColorTitle").Text=(shadow?"阴影颜色":"文字颜色")+"  ·  "+item.Name(catalog.Get(item.Id));
        SetWidgetColor(originalColor);
    }
    void OpenWidgetColor(WidgetItem item,bool shadow,Button button,Border chip){
        PrepareWidgetColor(item,shadow,chip);
        preview.Reveal(item);
        colors.PlacementTarget=button;colors.IsOpen=true;
        hex.Focus();hex.SelectAll();
    }
    void SetWidgetColor(string code,bool fillHex=true){
        updatingColor=true;
        try{
            if(fillHex)hex.Text="#"+code;
            ValidateHex(true);
            var brush=Art.Ink(code);
            Find<Border>("ColorSample").Background=colorChip.Background=brush;
            rgb[0].Value=brush.Color.R;rgb[1].Value=brush.Color.G;rgb[2].Value=brush.Color.B;
            if(coloringShadow)colorItem.ShadowColor=code;else colorItem.TextColor=code;
            preview.Restyle(draft,colorItem);
            WidgetSaveStatus();
        }finally{updatingColor=false;}
    }
}
