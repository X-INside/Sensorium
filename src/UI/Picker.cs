using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

partial class Dashboard {
    Grid picker;
    TextBox pickerQuery;
    string pickerDevice="";
    bool PickerOpen {get{return picker!=null && picker.Visibility==Visibility.Visible;}}
    readonly List<Action> pickerRefresh=new List<Action>();
    readonly Dictionary<string,Button> options=new Dictionary<string,Button>();
    void InitPicker(){
        picker=Find<Grid>("Picker");
        pickerQuery=Find<TextBox>("PickerQuery");
        picker.MouseDown+=(s,e)=>{if(e.OriginalSource==picker)ClosePicker();};
        Btn("PickerClose").Content=Glyph(0xE8BB);
        Btn("PickerClose").Click+=(s,e)=>ClosePicker();
        Btn("PickerDone").Click+=(s,e)=>ClosePicker();
        Btn("PickerClear").Content=Glyph(0xE8BB,11);
        Btn("PickerClear").Click+=(s,e)=>{pickerQuery.Clear();pickerQuery.Focus();};
        pickerQuery.TextChanged+=(s,e)=>{
            bool empty=pickerQuery.Text.Length==0;
            Label("PickerHint").Visibility=empty?Visibility.Visible:Visibility.Collapsed;
            Btn("PickerClear").Visibility=empty?Visibility.Collapsed:Visibility.Visible;
            if(PickerOpen)FillPicker();
        };
        var devices=Find<StackPanel>("PickerDevices");
        foreach(string d in new[]{""}.Concat(Catalog.Devices)){
            string device=d;
            var b=new Button{Content=device==""?"所有设备":device,Tag=device,Height=32,Margin=new Thickness(0,0,8,0)};
            b.Click+=(s,e)=>{pickerDevice=device;FillPicker();};
            devices.Children.Add(b);
        }
    }
    void OpenPicker(){
        Label("PickerTitle").Text=EditingWidget?"选择小组件传感器":"添加卡片";
        pickerDevice="";
        pickerQuery.Clear();
        picker.Visibility=Visibility.Visible;FillPicker();pickerQuery.Focus();
    }
    void ClosePicker(){
        picker.Visibility=Visibility.Collapsed;options.Clear();pickerRefresh.Clear();
        Find<StackPanel>("PickerList").Children.Clear();
        if(EditingWidget){BuildWidgetEditor();Btn("LayoutAdd").Focus();}
        else Btn("AddCards").Focus();
    }
    void PickerStatus(){
        Label("PickerStatus").Text="匹配 "+options.Count+" 项     ·     "+
            (EditingWidget?"小组件已选 "+draft.Items.Count:"已固定 "+pins.Count(id=>catalog.Get(id)!=null))+" 项";
    }
    void FillPicker(){
        foreach(Button b in Find<StackPanel>("PickerDevices").Children){
            bool current=(string)b.Tag==pickerDevice;
            b.Foreground=Art.Ink(current?"OnAccent":Art.White);
            b.Background=Art.Ink(current?Art.Accent:"Fill");b.BorderBrush=Art.Ink(current?Art.Accent:"ButtonEdge");
        }
        string q=pickerQuery.Text.Trim();
        var list=Find<StackPanel>("PickerList");list.Children.Clear();
        options.Clear();pickerRefresh.Clear();
        var matches=catalog.Items.Where(m=>(pickerDevice.Length==0||m.Device==pickerDevice)
            && q.Split(new[]{' ','　'},StringSplitOptions.RemoveEmptyEntries).All(m.Contains));
        foreach(var group in matches.GroupBy(v=>v.Kind)){
            var heading=Text(group.Key,12,Art.Tone(group.Key),true);heading.Margin=new Thickness(10,8,0,5);
            list.Children.Add(heading);
            foreach(var metric in group){
                Metric m=metric;
                var row=new DockPanel();
                var pin=new ContentControl{Width=27,VerticalAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Right};
                var val=Text("",13,Art.Muted,true);val.TextAlignment=TextAlignment.Right;val.Width=120;
                DockPanel.SetDock(pin,Dock.Right);row.Children.Add(pin);
                DockPanel.SetDock(val,Dock.Right);row.Children.Add(val);
                var icon=Art.Icon(m.Device,Art.Muted,16);icon.Margin=new Thickness(0,0,10,0);row.Children.Add(icon);
                row.Children.Add(Text(m.Name));
                var b=new Button{Content=row,Height=37,BorderThickness=new Thickness(0),Padding=new Thickness(10,0,14,0),
                    HorizontalContentAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,1,3,1)};
                Action show=()=>{
                    bool on=EditingWidget?draft.Find(m.Id)!=null:pins.Contains(m.Id);
                    b.Background=on?Art.Ink("AccentSoft"):System.Windows.Media.Brushes.Transparent;
                    if(EditingWidget){
                        var glyph=Glyph(on?0xE73E:0xE710,14);
                        glyph.Foreground=Art.Ink(on?Art.Accent:"Tertiary");pin.Content=glyph;
                    }else pin.Content=Art.Icon("tack",on?Art.Accent:"Tertiary",17,on);
                    string action=EditingWidget?(on?"从小组件移除":"添加到小组件"):(on?"从主页移除":"固定到主页");
                    b.ToolTip=action+"  ·  "+m.NameInfo+"  ·  "+m.Kind;
                };
                b.Click+=(s,e)=>{
                    if(EditingWidget)draft.Toggle(m);
                    else{
                        if(search.Text.Length>0)search.Clear();
                        TogglePin(m);
                    }
                    show();PickerStatus();
                };
                Action update=()=>val.Text=m.Text(m.Current);
                show();update();pickerRefresh.Add(update);
                options[m.Id]=b;list.Children.Add(b);
            }
        }
        PickerStatus();Label("PickerEmpty").Visibility=options.Count==0?Visibility.Visible:Visibility.Collapsed;
        Find<ScrollViewer>("PickerScroll").ScrollToTop();
    }
}
