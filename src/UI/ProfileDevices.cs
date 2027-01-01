using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Xml;

partial class Dashboard {
    XmlElement ProfilePanel(string module){
        // Older local files predate <views>. Leave the user's rules intact.
        var views=ProfileRoot["views"]??HardwareProfiles.Defaults().Edit().DocumentElement["views"];
        return ChildrenOf(views,"panel").Single(p=>p.GetAttribute("module").Trim()==module);
    }
    void DeviceBanner(string module,Func<string> title,Func<Catalog,bool> active){
        string description=ProfilePanel(module).GetAttribute("description");
        var data=ProfileRoot[module];
        var panel=new StackPanel();
        var row=ProfileLine(-1,118,140);
        row.Height=65;
        var heading=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        var name=ProfileLive(title,Art.White,15);
        name.FontWeight=FontWeights.SemiBold;
        heading.Children.Add(name);
        var detail=SmallLabel(description);
        profileLive.Add(()=>{
            string reason=null;
            if(catalog.HasSample && !active(catalog)){
                var settings=catalog.Profiles;
                if(module=="board" && settings.Board){
                    if(Probe.Host.board!=settings.Model || Probe.Host.bios!=settings.Bios)
                        reason="未匹配 · 需要 "+settings.Model+" 及 BIOS "+settings.Bios;
                    else reason="未收到主板专属通道，请检查 NCT6798D、PawnIO 和采集权限";
                }else if(module=="cpu" && settings.Cpu)reason="未匹配 · "+description;
                else if(module=="gpu" && settings.Gpu)reason="未匹配 · "+description;
            }
            detail.Text=reason??description;
            detail.Foreground=Art.Ink(reason==null?Art.Muted:"Orange");
            detail.ToolTip=reason==null?description:reason+"\n"+description;
        });
        detail.Margin=new Thickness(0,4,6,0);heading.Children.Add(detail);
        Cell(row,heading,0);
        var state=ProfileLive(()=>!profileDirty?"":profilePreview==null?"待校验":active(profilePreview)?"预览 · 匹配":"预览 · 通用","Secondary",12);
        state.TextAlignment=TextAlignment.Right;
        Cell(row,state,1);
        Cell(row,ProfileToggle(data,"enabled","启用适配"),2);
        panel.Children.Add(row);
        profileBody.Children.Add(ProfileCard(panel,16));
    }
    static Border ProfileRow(Grid line,int index,int height=41){
        return new Border{Height=height,Child=line,Background=Art.Ink(index%2==0?"RowTint":"Card"),
            BorderThickness=new Thickness(0,1,0,0),BorderBrush=Art.Ink("Divider")};
    }
    void ProfileSection(string title,string action,Action handler){
        var row=ProfileLine(-1,150);row.Height=49;
        Cell(row,Text(title,15,Art.White,true),0);
        if(action!=null){
            var b=ProfileButton(action,handler);b.Foreground=Art.Ink(Art.Accent);
            b.HorizontalAlignment=HorizontalAlignment.Right;Cell(row,b,1);
        }
        profileBody.Children.Add(row);
    }
    void DrawBoardProfile(){
        var board=ProfileRoot["board"];
        DeviceBanner("board",()=>(Probe.Host.board??"未识别主板")+"   ·   BIOS "+(Probe.Host.bios??"—"),c=>c.HasBoardProfile);
        var bar=ProfileLine(104,104,108,-1,122);bar.Height=51;
        string[] labels={"电压换算","风扇映射","温度来源"};
        for(int i=0;i<labels.Length;i++){
            int idx=i;
            var button=ProfileButton(labels[i],()=>{boardTab=idx;DrawProfiles(true);});
            if(boardTab==idx){button.Foreground=Art.Ink(Art.Accent);button.Background=Art.Ink("AccentSoft");}
            button.Margin=new Thickness(0,0,7,0);
            Cell(bar,button,i);
        }
        var condition=ProfileButton(showBoardMatch?"收起条件  ▴":"匹配条件  ▾",()=>{showBoardMatch=!showBoardMatch;DrawProfiles(true);});
        condition.HorizontalAlignment=HorizontalAlignment.Right;
        Cell(bar,condition,4);
        if(boardTab<2){
            var add=ProfileButton(boardTab==0?"＋ 添加电压":"＋ 添加风扇",()=>AddBoardRule(boardTab==0));
            add.Foreground=Art.Ink(Art.Accent);add.HorizontalAlignment=HorizontalAlignment.Right;
            Cell(bar,add,3);
        }
        profileBody.Children.Add(bar);
        if(showBoardMatch){
            var block=new StackPanel{Margin=new Thickness(0,0,0,10)};
            double[] sizes={-1,120};
            block.Children.Add(ProfileLabels(sizes,"主板型号（完全匹配）","BIOS 版本"));
            var fields=ProfileLine(sizes);
            Cell(fields,ProfileInput(board,"model","主板型号"),0);
            Cell(fields,ProfileInput(board,"bios","BIOS 版本"),1);
            block.Children.Add(fields);
            var note=SmallLabel("还需通过采集器的芯片、驱动和 BIOS 检查。更改此处条件不会修改主板。");
            note.Margin=new Thickness(0,8,0,0);block.Children.Add(note);
            var card=ProfileCard(block);card.Margin=new Thickness(0,0,0,10);profileBody.Children.Add(card);
        }
        if(boardTab==2){
            DeviceTable("board");
            return;
        }
        var group=new StackPanel();
        int index=0;
        if(boardTab==0){
            double[] sizes={-1.5,79,81,86,-1,-1,86,32};
            group.Children.Add(ProfileLabels(sizes,"电压名称","标识","ADC","倍率","当前值","预览值","候选线路",""));
            foreach(var item in ChildrenOf(board,"rail")){
                var row=ProfileLine(sizes);
                string id=Catalog.B+item.GetAttribute("id");
                Cell(row,ProfileInput(item,"name","电压名称"),0);
                if(catalog.Profiles.Rails.Any(r=>Catalog.B+r.Id==id))Cell(row,SmallLabel(item.GetAttribute("id")),1);
                else Cell(row,ProfileInput(item,"id","V 开头的唯一标识"),1);
                Cell(row,ProfileInput(item,"input","ADC 通道 · 0–15",false,2),2);
                Cell(row,ProfileInput(item,"gain","电压倍率 · 0.01–32",false,14),3);
                Cell(row,ProfileLive(()=>ReadingText(catalog,id)),4);
                Cell(row,ProfileLive(()=>ReadingText(profilePreview,Catalog.B+item.GetAttribute("id")),"Blue"),5);
                var candidate=ProfileToggle(item,"candidate","",false);candidate.Width=54;
                candidate.HorizontalAlignment=HorizontalAlignment.Left;
                candidate.ToolTip="尚未核实物理线路，保留候选标记";
                AutomationProperties.SetName(candidate,"候选线路");
                Cell(row,candidate,6);
                Cell(row,ProfileRemove(item),7);
                group.Children.Add(ProfileRow(row,index++));
            }
        }else{
            double[] sizes={111,-1.6,-1.25,-1,-1,32};
            group.Children.Add(ProfileLabels(sizes,"转速通道","默认名称","个人别名","转速预览","占空比",""));
            foreach(var item in ChildrenOf(board,"fan")){
                var row=ProfileLine(sizes);
                Func<string> channel=()=>item.GetAttribute("index");
                Func<string> id=()=>Catalog.M+"fan/"+channel();
                Cell(row,ProfileInput(item,"index","转速通道 · 0–31",false,2),0);
                Cell(row,ProfileInput(item,"name","风扇默认名称"),1);
                Cell(row,ProfileLive(()=>catalog.Get(id())==null?null:catalog.Get(id()).CustomName,Art.Muted),2);
                Cell(row,ProfileLive(()=>ReadingText(profilePreview,id()),"Green"),3);
                Cell(row,ProfileLive(()=>ReadingText(profilePreview,Catalog.M+"control/"+channel())),4);
                Cell(row,ProfileRemove(item),5);
                group.Children.Add(ProfileRow(row,index++,46));
            }
        }
        profileBody.Children.Add(ProfileCard(group));
        var help=SmallLabel(boardTab==0?"候选线路尚未核实物理接线。倍率作用于原始 ADC 读数，预览与当前值使用同一轮数据。":
            "转速通道按芯片编号排列。个人别名优先显示，可在传感器列表中右键修改。");
        help.Margin=new Thickness(2,10,0,0);profileBody.Children.Add(help);
    }
    void AddBoardRule(bool rail){
        var board=ProfileRoot["board"];
        string kind=rail?"rail":"fan",key=rail?"input":"index";
        var used=new HashSet<string>(ChildrenOf(board,kind).Select(v=>v.GetAttribute(key)));
        var next=Enumerable.Range(0,rail?16:32).Select(i=>i.ToString()).FirstOrDefault(i=>!used.Contains(i));
        if(next==null){ProfileFailure("当前模块的通道已全部使用");return;}
        var child=profileDoc.CreateElement(kind);
        child.SetAttribute(key,next);
        child.SetAttribute("name",(rail?"电压 ":"风扇 ")+next);
        if(rail){
            string id="VADC"+next;
            while(ChildrenOf(board,"rail").Any(r=>r.GetAttribute("id")==id))id+="X";
            child.SetAttribute("id",id);child.SetAttribute("gain","1");child.SetAttribute("candidate","true");
        }
        board.AppendChild(child);
        ProfileChanged();DrawProfiles(false);profileScroll.ScrollToBottom();
    }
    void DeviceTable(string module){
        double[] sizes={-1.25,-1.45,-1,120,100};
        var table=new StackPanel();
        table.Children.Add(ProfileLabels(sizes,"传感器","采集来源","读取规则","实时读数",""));
        int index=0;
        foreach(var rec in ChildrenOf(ProfilePanel(module),"row")){
            var row=ProfileLine(sizes);string id=rec.GetAttribute("id").Trim();
            Cell(row,Text(rec.GetAttribute("name"),13),0);Cell(row,SmallLabel(rec.GetAttribute("source")),1);Cell(row,SmallLabel(rec.GetAttribute("rule")),2);
            Cell(row,ProfileLive(()=>ReadingText(catalog,id),"Blue"),3);
            var b=ProfileButton("自定义",()=>CustomizeChannel(id));b.ToolTip=id;
            b.Foreground=Art.Ink(Art.Accent);
            profileLive.Add(()=>b.IsEnabled=catalog.Channel(id)!=null);
            Cell(row,b,4);table.Children.Add(ProfileRow(row,index++,45));
        }
        profileBody.Children.Add(ProfileCard(table));
    }
    void DrawCpuProfile(){
        DeviceBanner("cpu",()=>Probe.Host.cpu??"未识别处理器",c=>c.HasCpuProfile);
        ProfileSection("处理器读取规则","＋ 自定义规则",()=>ChooseRule(null));
        DeviceTable("cpu");
        ProfileSection("逐核采样",null,null);
        var table=new StackPanel();
        double[] sizes={-1,-1,-1,-1};
        table.Children.Add(ProfileLabels(sizes,"物理核心","温度","请求电压","频率"));
        for(int n=1;n<=catalog.Profiles.P+catalog.Profiles.E;n++){
            int i=n;
            var row=ProfileLine(sizes);
            Cell(row,Text(i<=catalog.Profiles.P?"P-Core #"+i:"E-Core #"+(i-catalog.Profiles.P),13),0);
            Cell(row,ProfileLive(()=>ReadingText(catalog,Catalog.C+"core/"+i+"/temp"),"Blue"),1);
            Cell(row,ProfileLive(()=>ReadingText(catalog,Catalog.C+"core/"+i+"/vid")),2);
            Cell(row,ProfileLive(()=>catalog.HasCpuProfile?ReadingText(catalog,Catalog.L+"clock/"+i):"—"),3);
            table.Children.Add(ProfileRow(row,n));
        }
        profileBody.Children.Add(ProfileCard(table));
    }
    void DrawGpuProfile(){
        var gpu=ProfileRoot["gpu"];
        DeviceBanner("gpu",()=>String.IsNullOrEmpty(catalog.GpuModel)?"等待显卡信息":catalog.GpuModel,c=>c.HasGpuProfile);
        ProfileSection("分路供电","＋ 自定义规则",()=>ChooseRule(null));
        var table=new StackPanel();
        double[] sizes={112,-1.8,-1,-1,-1};
        table.Children.Add(ProfileLabels(sizes,"供电接口","默认名称","电压","电流","功率"));
        int i=0;
        foreach(string key in ChildrenOf(gpu,"input").Select(e=>e.GetAttribute("id").Trim()).Union(new[]{"pcie","12vhpwr"})){
            string path=Catalog.G+"input/"+key+"/";
            var item=ChildrenOf(gpu,"input").FirstOrDefault(x=>x.GetAttribute("id").Trim()==key);
            var row=ProfileLine(sizes);
            Cell(row,Text(key=="pcie"?"PCIe":"12VHPWR",13),0);
            if(item!=null)Cell(row,ProfileInput(item,"name","供电分路名称"),1);
            else Cell(row,ProfileButton("添加此分路",()=>{
                var el=profileDoc.CreateElement("input");el.SetAttribute("id",key);
                el.SetAttribute("name",key=="pcie"?"GPU PCIe 插槽":"GPU 12VHPWR");gpu.AppendChild(el);
                ProfileChanged();DrawProfiles(false);
            }),1);
            Cell(row,ProfileLive(()=>ReadingText(catalog,path+"voltage"),"Purple"),2);
            Cell(row,ProfileLive(()=>ReadingText(catalog,path+"current"),"Blue"),3);
            Cell(row,ProfileLive(()=>ReadingText(catalog,path+"power"),"Orange"),4);
            table.Children.Add(ProfileRow(row,i++,51));
        }
        profileBody.Children.Add(ProfileCard(table));
        ProfileSection("显卡传感器",null,null);
        DeviceTable("gpu");
    }
}
