using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Xml;

partial class Dashboard {
    XmlElement ruleTarget;
    void ChooseRule(XmlElement target){
        ruleTarget=target;
        var area=Find<Grid>("RulePicker");
        area.Visibility=Visibility.Visible;
        var search=Find<TextBox>("RuleSearch");
        search.Clear();ListChannels();search.Focus();
    }
    void CloseRulePicker(){
        Find<Grid>("RulePicker").Visibility=Visibility.Collapsed;
        Find<StackPanel>("RuleChoices").Children.Clear();
        ruleTarget=null;
    }
    void ListChannels(){
        var stack=Find<StackPanel>("RuleChoices");stack.Children.Clear();
        var query=Find<TextBox>("RuleSearch").Text.Trim();
        Label("RuleSearchHint").Visibility=query.Length==0?Visibility.Visible:Visibility.Collapsed;
        var list=catalog.Channels.Where(r=>!String.IsNullOrWhiteSpace(r.unit) &&
            (catalog.Get(r.id)!=null || r.source=="LHM" || r.source=="NVML" || r.source=="Storage"))
            .OrderBy(r=>catalog.Get(r.id)==null).ThenBy(r=>r.id,StringComparer.Ordinal);
        int count=0;
        foreach(var r in list){
            var m=catalog.Get(r.id);
            var title=m==null?r.label:m.Name+" · "+m.Kind;
            if((title+" "+r.label+" "+r.id+" "+r.device+" "+r.source).IndexOf(query,StringComparison.OrdinalIgnoreCase)<0)continue;
            count++;
            var line=ProfileLine(-1,102);
            var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            text.Children.Add(Text(title,14,Art.White,true));
            text.Children.Add(SmallLabel(r.source+"   ·   "+r.id));
            Cell(line,text,0);
            var current=Text(m==null?(r.value.HasValue?Number(r.value)+" "+r.unit:"—"):m.Text(m.Current),13,Art.Muted);
            current.TextAlignment=TextAlignment.Right;Cell(line,current,1);
            var choose=ProfileButton("",()=>SelectRule(r));
            choose.Content=line;choose.Height=53;choose.Tag=r.id;
            choose.ToolTip=title+"\n"+r.device+"\n"+r.id;
            choose.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            AutomationProperties.SetName(choose,title+" "+r.id);
            stack.Children.Add(choose);
        }
        Label("RuleCount").Text=count+" 个可选通道  ·  按当前设备匹配";
        Find<ScrollViewer>("RuleListScroll").ScrollToTop();
    }
    void CustomizeChannel(string id){
        var r=catalog.Channel(id);
        if(r!=null){ruleTarget=null;SelectRule(r);}
    }
    void SelectRule(Reading r){
        var parent=ruleTarget;
        CloseRulePicker();
        profileTab=3;
        if(parent==null){
            if(r!=null){
                foreach(XmlElement device in ChildrenOf(ProfileRoot,"device")){
                    if(!ChildrenOf(device,"channel").Any(e=>e.GetAttribute("id")==r.id))continue;
                    if(!MatchesRuleDevice(device,r))continue;
                    DrawProfiles(true);
                    profileScroll.Dispatcher.BeginInvoke(new Action(()=>{
                        foreach(FrameworkElement el in profileBody.Children)
                            if(el.Tag==device)el.BringIntoView();
                    }));
                    profileNotice="该设备已存在此通道规则";RefreshProfiles();return;
                }
            }
            parent=profileDoc.CreateElement("device");
            parent.SetAttribute("enabled","true");
            if(r!=null && !String.IsNullOrEmpty(r.device))parent.SetAttribute("model",r.device);
            else if(!String.IsNullOrEmpty(Probe.Host.board))parent.SetAttribute("board",Probe.Host.board);
            ProfileRoot.AppendChild(parent);
        }
        var node=profileDoc.CreateElement("channel");
        node.SetAttribute("id",r==null?"":r.id);
        node.SetAttribute("unit",r==null?"":r.unit);
        node.SetAttribute("scale","1");node.SetAttribute("offset","0");
        parent.AppendChild(node);
        ProfileChanged();DrawProfiles(false);
        foreach(FrameworkElement child in profileBody.Children)
            if(child.Tag==parent)child.Dispatcher.BeginInvoke(new Action(()=>child.BringIntoView()));
    }
    static bool MatchesRuleDevice(XmlElement device,Reading reading){
        return (!device.HasAttribute("cpu") || device.GetAttribute("cpu")==Probe.Host.cpu)
            && (!device.HasAttribute("board") || device.GetAttribute("board")==Probe.Host.board)
            && (!device.HasAttribute("bios") || device.GetAttribute("bios")==Probe.Host.bios)
            && (!device.HasAttribute("model") || device.GetAttribute("model")==reading.device);
    }
    void DrawCustomProfiles(){
        var bar=ProfileLine(-1,140);bar.Height=36;
        Cell(bar,Text("自定义通道规则",16,Art.White,true),0);
        var add=ProfileButton("＋ 添加规则",()=>ChooseRule(null));
        add.Foreground=Art.Ink(Art.Accent);add.HorizontalAlignment=HorizontalAlignment.Right;Cell(bar,add,1);
        profileBody.Children.Add(bar);
        var help=SmallLabel("填写的条件须全部匹配。预览值按原始单位计算，先乘倍率再加偏移。个人别名优先于默认名称。");
        help.Margin=new Thickness(0,2,0,14);profileBody.Children.Add(help);
        var devices=ChildrenOf(ProfileRoot,"device").ToList();
        if(devices.Count==0){
            var center=new StackPanel{Margin=new Thickness(12,48,12,48),HorizontalAlignment=HorizontalAlignment.Center};
            var icon=Art.Icon(ProfilePage,Art.Accent,32);icon.HorizontalAlignment=HorizontalAlignment.Center;center.Children.Add(icon);
            var empty=Text("为传感器设置专属规则",17,Art.White,true);empty.HorizontalAlignment=HorizontalAlignment.Center;
            empty.Margin=new Thickness(0,13,0,8);center.Children.Add(empty);
            center.Children.Add(Text("从本机读数中选择通道，再调整名称、倍率、偏移或可见性。",13,Art.Muted));
            var create=ProfileButton("选择传感器",()=>ChooseRule(null),"Primary");
            create.HorizontalAlignment=HorizontalAlignment.Center;create.Margin=new Thickness(0,20,0,0);center.Children.Add(create);
            profileBody.Children.Add(ProfileCard(center));
        }
        foreach(var device in devices){
            var content=new StackPanel{Margin=new Thickness(0,8,0,14)};
            var head=ProfileLine(-1,136,114,32);head.Height=36;
            var name=ProfileLive(()=>device.GetAttribute("model").Length>0?device.GetAttribute("model"):
                (device.HasAttribute("board")?device.GetAttribute("board"):device.GetAttribute("cpu")),Art.White,15);
            name.FontWeight=FontWeights.SemiBold;Cell(head,name,0);
            var plus=ProfileButton("＋ 添加通道",()=>ChooseRule(device));plus.Foreground=Art.Ink(Art.Accent);Cell(head,plus,1);
            Cell(head,ProfileToggle(device,"enabled","启用"),2);Cell(head,ProfileRemove(device),3);
            content.Children.Add(head);
            double[] layout={-1.35,-1,-1,112};
            content.Children.Add(ProfileLabels(layout,"来源设备","处理器","主板","BIOS"));
            var match=ProfileLine(layout);
            Cell(match,ProfileInput(device,"model","来源设备全名（可选）",true),0);
            Cell(match,ProfileInput(device,"cpu","处理器全名（可选）",true),1);
            Cell(match,ProfileInput(device,"board","主板型号（可选）",true),2);
            Cell(match,ProfileInput(device,"bios","BIOS 版本（可选）",true),3);
            content.Children.Add(match);
            foreach(var rule in ChildrenOf(device,"channel"))DrawRuleLine(content,device,rule);
            var card=ProfileCard(content);card.Tag=device;card.Margin=new Thickness(0,0,0,12);
            profileBody.Children.Add(card);
        }
    }
    void DrawRuleLine(StackPanel block,XmlElement device,XmlElement rule){
        Func<string> id=()=>rule.GetAttribute("id");
        var line=new StackPanel();
        var divider=new Border{Height=1,Background=Art.Ink("Divider"),Margin=new Thickness(0,15,0,0)};
        block.Children.Add(divider);block.Children.Add(line);
        double[] cols={-1.55,82,-1,110,34};
        line.Children.Add(ProfileLabels(cols,"通道 ID","原始单位","默认名称（可选）","匹配预览",""));
        var top=ProfileLine(cols);
        Cell(top,ProfileInput(rule,"id","传感器通道 ID"),0);
        Cell(top,ProfileInput(rule,"unit","原始单位"),1);
        Cell(top,ProfileInput(rule,"name","留空沿用传感器原名",true),2);
        Cell(top,ProfileLive(()=>{
            if(device.GetAttribute("enabled").Equals("false",StringComparison.OrdinalIgnoreCase))return "已关闭";
            var r=catalog.Channel(id());
            if(r==null || !MatchesRuleDevice(device,r) || rule.GetAttribute("unit")!=r.unit)return "未匹配";
            if(profilePreview==null)return "待校验";
            if(rule.GetAttribute("hide").Equals("true",StringComparison.OrdinalIgnoreCase))return "已隐藏";
            return profilePreview.Get(id())==null?"模块未启用":"已匹配";
        },"Secondary"),3);
        var remove=ProfileButton("",()=>{
            device.RemoveChild(rule);
            if(!ChildrenOf(device,"channel").Any())ProfileRoot.RemoveChild(device);
            ProfileChanged();DrawProfiles(false);
        },"Bare");
        remove.Content=Glyph(0xE711,12);remove.ToolTip="移除此通道规则";AutomationProperties.SetName(remove,"移除通道");
        Cell(top,remove,4);line.Children.Add(top);
        double[] scale={-1,-1,-1.5,-1.5,114};
        line.Children.Add(ProfileLabels(scale,"倍率","偏移","当前值","预览值",""));
        var values=ProfileLine(scale);
        Cell(values,ProfileInput(rule,"scale","留空使用倍率 1",true),0);
        Cell(values,ProfileInput(rule,"offset","留空使用偏移 0",true),1);
        Cell(values,ProfileLive(()=>ReadingText(catalog,id())),2);
        Cell(values,ProfileLive(()=>ReadingText(profilePreview,id()),"Blue"),3);
        Cell(values,ProfileToggle(rule,"hide","隐藏",false),4);
        line.Children.Add(values);
    }
}
