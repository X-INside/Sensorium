using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Xml;

partial class Dashboard {
    string profilePath=HardwareProfiles.PathName,profileDisk,profileNotice,profileError;
    XmlDocument profileDoc;
    XmlElement ProfileRoot {get{return profileDoc.DocumentElement;}}
    HardwareProfiles proposed;
    Catalog profilePreview;
    bool profileDirty,showBoardMatch;
    int profileTab=1,boardTab;
    TextBlock profileNav;
    readonly List<Action> profileLive=new List<Action>();
    readonly List<Action> profileTabUpdates=new List<Action>();
    StackPanel profileBody;
    ScrollViewer profileScroll;
    bool RulePickerOpen {get{return Find<Grid>("RulePicker").Visibility==Visibility.Visible;}}

    void InitProfiles(){
        profileBody=Find<StackPanel>("ProfileContent");
        profileScroll=Find<ScrollViewer>("ProfileScroll");
        InitProfileFile();
        Btn("ProfileUndo").Click+=(s,e)=>{
            BeginProfileDraft(catalog.Profiles);
            SyncProfileFile(false);
        };
        Btn("ProfileDefaults").Click+=(s,e)=>{
            BeginProfileDraft(HardwareProfiles.Defaults());
            if(profileDirty){profileNotice="已载入内置规则，保存后会移除自定义规则";RefreshProfiles();}
        };
        Btn("ProfileSave").Click+=(s,e)=>SaveProfiles();
        Btn("RulePickerClose").Content=Glyph(0xE8BB,12);
        Btn("RulePickerClose").Click+=(s,e)=>CloseRulePicker();
        Btn("RuleManual").Click+=(s,e)=>SelectRule(null);
        Find<TextBox>("RuleSearch").TextChanged+=(s,e)=>{if(RulePickerOpen)ListChannels();};
        var picker=Find<Grid>("RulePicker");
        picker.MouseDown+=(s,e)=>{if(e.OriginalSource==picker)CloseRulePicker();};
    }
    void UpdateProfileNav(){
        if(profileNav==null)return;
        profileNav.Text=profileDirty?"未保存":profileFileIssue!=null?"配置异常":"";
        profileNav.Foreground=Art.Ink(profileFileIssue!=null?"Warning":Art.Accent);
    }
    void OpenProfiles(){
        Find<System.Windows.Documents.Hyperlink>("ProfileFileLink").ToolTip="在记事本中打开配置文件\n"+profilePath;
        if(profileDoc==null)BeginProfileDraft(catalog.Profiles);
        else RefreshProfiles();
    }
    void BeginProfileDraft(HardwareProfiles settings){
        profileDoc=settings.Edit();
        profileNotice=profileError=null;
        if(settings.Warning!=null)profileNotice=settings.Warning;
        ProfileChanged(false);
        DrawProfiles(true);
    }
    void ProfileChanged(bool clear=true){
        if(clear){profileNotice=profileError=null;}
        proposed=null;
        profileDirty=true;
        try{
            proposed=HardwareProfiles.Validate(profileDoc);
            profileDirty=proposed.Fingerprint!=catalog.Profiles.Fingerprint;
        }catch(Exception ex){profileError=ex.Message;}
        UpdateProfileNav();
        RefreshProfiles();
    }
    void ProfileFailure(string message){
        profileError=message;
        RefreshProfiles();
    }
    void RefreshProfiles(){
        if(profileDoc==null || page!=ProfilePage)return;
        string error=failed?"采集已停止，暂时无法应用配置":profileFileIssue??profileError;
        profilePreview=null;
        if(proposed!=null && catalog.HasSample){
            try{profilePreview=profileDirty?catalog.Preview(proposed):catalog;}
            catch(Exception ex){error=ex.Message;}
        }
        foreach(var update in profileTabUpdates)update();
        foreach(var update in profileLive)update();
        var status=Label("ProfileStatus");
        var count=new[]{catalog.HasCpuProfile,catalog.HasBoardProfile,catalog.HasGpuProfile}.Count(x=>x);
        Label("ProfileCount").Text=catalog.HasSample?"专属适配 "+count+" / 3   ·   "+catalog.Items.Count+" 项传感器":"等待实时采样";
        Btn("ProfileUndo").IsEnabled=profileDirty;
        Btn("ProfileSave").IsEnabled=profileDirty && profilePreview!=null && error==null;
        string msg=error??profileNotice;
        string color=error!=null?"Error":profileDirty?"Warning":profileNotice!=null?"Success":"Secondary";
        if(msg==null){
            msg="保存后立即应用，外部修改会自动同步";
            if(!catalog.HasSample)msg="等待采样数据，暂停时请先恢复监控";
            else if(profileDirty && profilePreview!=null){
                int retained=catalog.Retained(profilePreview,false);
                int reset=profilePreview.Items.Count(x=>catalog.Get(x.Id)!=null)-retained;
                int removed=catalog.Items.Count(x=>profilePreview.Get(x.Id)==null);
                int added=profilePreview.Items.Count-retained-reset;
                msg="未保存  ·  保留 "+retained+" 项统计"+(reset>0?"  ·  重置 "+reset+" 项":"")+
                    (removed>0?"  ·  移出 "+removed+" 项":"")+(added>0?"  ·  新增 "+added+" 项":"");
            }
        }
        status.Text=msg;status.ToolTip=msg+"\n"+profilePath;status.Foreground=Art.Ink(color);
    }
    void SaveProfiles(){
        if(!profileDirty || page!=ProfilePage || RulePickerOpen)return;
        SyncProfileFile(false);
        RefreshProfiles();
        if(!Btn("ProfileSave").IsEnabled)return;
        int retained;
        try{
            // Stage all recalculation before replacing the file. Sampling continues
            // through the dispatcher and uses the new config on its next frame.
            retained=catalog.Retained(profilePreview,true);
            profileDisk=proposed.Commit(profilePath,profileDisk);
        }catch(Exception ex){
            SyncProfileFile(false);
            if(profileFileIssue==null)ProfileFailure("未保存 · "+ex.Message);
            return;
        }
        UseProfile(profilePreview,"已保存并应用",retained);
    }
    void DrawProfiles(bool top){
        double offset=profileScroll.VerticalOffset;
        profileLive.Clear();profileTabUpdates.Clear();
        profileBody.Children.Clear();
        var tabs=Find<UniformGrid>("ProfileTabs");tabs.Children.Clear();
        AddProfileTab(tabs,0,Catalog.Cpu,"处理器","Blue","cpu",()=>catalog.HasCpuProfile);
        AddProfileTab(tabs,1,Catalog.Board,"主板","Purple","board",()=>catalog.HasBoardProfile);
        AddProfileTab(tabs,2,Catalog.Card,"显卡","Teal","gpu",()=>catalog.HasGpuProfile);
        AddProfileTab(tabs,3,ProfilePage,"自定义规则","Orange",null,null);
        if(profileTab==0)DrawCpuProfile();
        if(profileTab==1)DrawBoardProfile();
        if(profileTab==2)DrawGpuProfile();
        if(profileTab==3)DrawCustomProfiles();
        RefreshProfiles();
        profileScroll.ScrollToVerticalOffset(top?0:offset);
    }
    void AddProfileTab(UniformGrid tabs,int index,string icon,string name,string tone,string module,Func<bool> match){
        bool selected=index==profileTab;
        var b=new Button{Style=(Style)win.FindResource("CardStyle"),Height=Double.NaN,
            Padding=new Thickness(14,0,10,0),Margin=new Thickness(4,0,4,0),HorizontalContentAlignment=HorizontalAlignment.Stretch};
        if(selected){b.BorderBrush=Art.Ink(Art.Accent);b.Background=Art.Ink("AccentSoft");}
        var line=ProfileLine(38,-1);
        Cell(line,Art.Icon(icon,tone,23),0);
        var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        words.Children.Add(Text(name,15,Art.White,true));
        var note=Text("",12,Art.Muted);note.Margin=new Thickness(0,3,0,0);
        words.Children.Add(note);Cell(line,words,1);
        profileTabUpdates.Add(()=>{
            if(module==null){
                int rules=ProfileRoot.GetElementsByTagName("channel").Count;
                note.Text=rules==0?"添加通道规则":rules+" 条规则";
            }else{
                bool enabled=module=="cpu"?catalog.Profiles.Cpu:module=="board"?catalog.Profiles.Board:catalog.Profiles.Gpu;
                bool applied=match();
                note.Text=!enabled?"已关闭":!catalog.HasSample?"等待采样":applied?"已匹配":"通用采集";
                note.Foreground=Art.Ink(enabled && catalog.HasSample && applied?"Success":"Secondary");
            }
        });
        b.Content=line;
        AutomationProperties.SetName(b,name+"适配");
        b.Click+=(s,e)=>{profileTab=index;DrawProfiles(true);};
        tabs.Children.Add(b);
    }
    static Grid ProfileLine(params double[] widths){
        var g=new Grid();
        foreach(double width in widths)g.ColumnDefinitions.Add(new ColumnDefinition{
            Width=width<0?new GridLength(-width,GridUnitType.Star):new GridLength(width)});
        return g;
    }
    static Border ProfileCard(UIElement child,int pad=14){
        return new Border{CornerRadius=new CornerRadius(8),Background=Art.Ink("Card"),BorderBrush=Art.Ink("CardEdge"),
            BorderThickness=new Thickness(1),Padding=new Thickness(pad,0,pad,0),Child=child};
    }
    Button ProfileButton(string title,Action click,string style="Command"){
        var b=new Button{Content=title,Style=(Style)win.FindResource(style)};
        b.Click+=(s,e)=>click();return b;
    }
    CheckBox ProfileToggle(XmlElement element,string key,string title,bool defaultValue=true){
        var box=new CheckBox{Style=(Style)win.FindResource("WidgetOption"),Content=title,
            IsChecked=element.HasAttribute(key)?String.Equals(element.GetAttribute(key),"true",StringComparison.OrdinalIgnoreCase):defaultValue,
            VerticalAlignment=VerticalAlignment.Center};
        box.Click+=(s,e)=>{
            element.SetAttribute(key,box.IsChecked==true?"true":"false");ProfileChanged();
        };
        return box;
    }
    Border ProfileInput(XmlElement element,string key,string hint,bool optional=false,int limit=180){
        var field=new Border{Style=(Style)win.FindResource("Field"),Height=30,Margin=new Thickness(0,0,10,0),Padding=new Thickness(7,0,7,0)};
        var box=new TextBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),Foreground=Art.Ink(Art.White),
            CaretBrush=Art.Ink(Art.White),VerticalContentAlignment=VerticalAlignment.Center,MaxLength=limit,FontSize=13,
            ToolTip=hint,Text=element.GetAttribute(key),Tag=key};
        AutomationProperties.SetName(box,hint);
        box.TextChanged+=(s,e)=>{
            if(optional && String.IsNullOrWhiteSpace(box.Text))element.RemoveAttribute(key);
            else element.SetAttribute(key,box.Text.Trim());
            ProfileChanged();
        };
        field.Child=box;
        return field;
    }
    static TextBlock SmallLabel(string title){
        var t=Text(title,12,Art.Muted);t.Margin=new Thickness(0,0,6,0);return t;
    }
    static Grid ProfileLabels(double[] widths,params string[] labels){
        var row=ProfileLine(widths);row.Height=32;
        for(int i=0;i<labels.Length;i++)Cell(row,SmallLabel(labels[i]),i);
        return row;
    }
    TextBlock ProfileLive(Func<string> value,string color=Art.White,int size=13){
        var t=Text("",size,color);
        t.Margin=new Thickness(0,0,5,0);
        profileLive.Add(()=>{t.Text=value()??"—";t.ToolTip=t.Text;});
        return t;
    }
    static string ReadingText(Catalog c,string id){
        var m=c==null?null:c.Get(id);
        return m==null?"—":m.Text(m.Current);
    }
    static IEnumerable<XmlElement> ChildrenOf(XmlElement node,string tag){
        return node.ChildNodes.OfType<XmlElement>().Where(e=>e.Name==tag);
    }
    Button ProfileRemove(XmlElement node){
        var b=ProfileButton("",()=>{
            node.ParentNode.RemoveChild(node);
            ProfileChanged();DrawProfiles(false);
        },"Bare");
        b.Content=Glyph(0xE74D,12);
        b.ToolTip="移除规则";AutomationProperties.SetName(b,"移除规则");
        return b;
    }
}
