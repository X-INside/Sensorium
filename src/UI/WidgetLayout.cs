using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// Names are not unique (e.g. the two CPU entries). Keep an ID plus display
// fallbacks so disconnected sensors can still be edited and reordered.
sealed class WidgetItem {
    public readonly string Id,Caption,Unit;
    public string TextColor,ShadowColor;
    public WidgetItem(string id,string caption,string unit="°C",string color="FFFFFF",string shadow="000000"){
        Id=id;Caption=caption;Unit=unit;TextColor=color;ShadowColor=shadow;
    }
    public WidgetItem Copy(){return (WidgetItem)MemberwiseClone();}
    public string Name(Metric m){return m==null?Caption:m.CustomName??(m.FanSpeed!=null?m.Name:Caption);}
    public static bool IsColor(string hex){return hex.Length==6 && hex.All(Uri.IsHexDigit);}
}

sealed class WidgetLayout {
    const string Fan=Catalog.M+"fan/";
    static readonly WidgetItem[] initial={
        new WidgetItem(Catalog.BoardCpu,"CPU","°C","FFFF00"),
        new WidgetItem(Catalog.B+"VCPU","CPU 核心","V","FFFF80"),
        new WidgetItem("cache/nct6798d/temp/13","PCH"),
        new WidgetItem(Catalog.B+"TVRM","VRM"),
        new WidgetItem(Catalog.N+"temperature/2","GPU Hotspot"),
        new WidgetItem(Catalog.N+"temperature/3","GPU 显存"),
        new WidgetItem("/memory/dimm/3/temperature/0","DIMM4"),
        new WidgetItem("disk/1/temp/0","ZHITAI 1"),
        new WidgetItem("disk/1/temp/2","ZHITAI 2"),
        new WidgetItem("disk/2/temp/2","Lexar","°C","FF8080"),
        new WidgetItem(Fan+"6","Pump","RPM","00FFFF"),
        new WidgetItem(Fan+"1","CPU","RPM"),
        new WidgetItem(Fan+"0","#1 VK","RPM"),
        new WidgetItem(Fan+"2","#2 Core","RPM"),
        new WidgetItem(Fan+"3","#3 Top","RPM"),
        new WidgetItem(Fan+"4","#4 HUB","RPM"),
        new WidgetItem(Fan+"5","#5 End","RPM","FE924F")
    };
    public int Blur=2,FontSize=14,LineGap=1,OutlineTenths;
    public string FontName="Segoe UI";
    public bool Bold;
    public readonly List<WidgetItem> Items=new List<WidgetItem>();
    public static WidgetLayout Default(){
        var layout=new WidgetLayout();
        layout.Items.AddRange(initial.Select(i=>i.Copy()));
        return layout;
    }
    static bool LocalDisk(Metric m){
        if(m==null || m.Device!=Catalog.Disk)return true;
        return (m.Origin??"").IndexOf(m.Id.StartsWith("disk/1/")?"ZHITAI":"Lexar",StringComparison.OrdinalIgnoreCase)>=0;
    }
    public static WidgetLayout ForCatalog(Catalog catalog){
        if(catalog.LocalDefaults && initial.All(i=>catalog.Get(i.Id)!=null && LocalDisk(catalog.Get(i.Id))))return Default();
        var layout=new WidgetLayout();
        foreach(var m in catalog.Recommended())layout.Items.Add(new WidgetItem(m.Id,m.OriginalName,m.Unit));
        return layout;
    }
    public WidgetLayout Copy(){
        var layout=new WidgetLayout{Blur=Blur,FontName=FontName,FontSize=FontSize,Bold=Bold,LineGap=LineGap,OutlineTenths=OutlineTenths};
        layout.Items.AddRange(Items.Select(i=>i.Copy()));
        return layout;
    }
    public WidgetItem Find(string id){return Items.FirstOrDefault(i=>i.Id==id);}
    public void Toggle(Metric m){
        var item=Find(m.Id);
        if(item!=null){Items.Remove(item);return;}
        var preset=initial.FirstOrDefault(i=>i.Id==m.Id && LocalDisk(m)
            && (!m.Id.StartsWith(Fan) || (m.Note??"").Contains("按本机转速")));
        Items.Add(preset==null?new WidgetItem(m.Id,m.OriginalName,m.Unit):preset.Copy());
    }
    // The insertion point is a gap in the original list, including either end.
    public void Move(WidgetItem item,int gap){
        int from=Items.IndexOf(item);
        if(from<0 || gap<0 || gap>Items.Count)return;
        Items.RemoveAt(from);
        Items.Insert(gap>from?gap-1:gap,item);
    }
    public static WidgetLayout Read(string path){
        if(!File.Exists(path))return Default();
        var lines=File.ReadLines(path,Encoding.UTF8).Take(516).ToArray();
        var layout=new WidgetLayout();
        bool outlined=lines.Length>0 && lines[0]=="layout=3";
        bool typeset=outlined || (lines.Length>0 && lines[0]=="layout=2");
        int header=typeset?3:2;
        if(lines.Length<header || lines.Length>512+header || (!typeset && lines[0]!="layout=1") || !lines[1].StartsWith("blur=") ||
            !Int32.TryParse(lines[1].Substring(5),out layout.Blur) || layout.Blur<0 || layout.Blur>12)
            throw new InvalidDataException("小组件布局格式错误");
        if(typeset){
            string[] t=lines[2].Split('\t');
            int size,gap;
            if(t.Length!=(outlined?6:5) || t[0]!="font")throw new InvalidDataException("小组件字体设置格式错误");
            if(t[1].Length>0 && t[1].Length<=256 && !t[1].Any(Char.IsControl))layout.FontName=t[1];
            if(Int32.TryParse(t[2],out size) && size>=10 && size<=32)layout.FontSize=size;
            layout.Bold=t[3]=="1";
            if(Int32.TryParse(t[4],out gap) && gap>=0 && gap<=20)layout.LineGap=gap;
            int stroke;
            if(outlined && Int32.TryParse(t[5],out stroke) && stroke>=0 && stroke<=20)layout.OutlineTenths=stroke;
        }
        foreach(string row in lines.Skip(header)){
            string[] p=row.Split('\t');
            if(p.Length!=5 || p.Any(s=>s.Length>256 || s.Any(Char.IsControl)) || p[0].Length==0 ||
                layout.Find(p[0])!=null || !WidgetItem.IsColor(p[3]) || !WidgetItem.IsColor(p[4]))
                throw new InvalidDataException("小组件传感器设置无效");
            layout.Items.Add(new WidgetItem(p[0],p[1],p[2],p[3],p[4]));
        }
        return layout;
    }
    IEnumerable<string> Lines(){
        yield return "layout=3";
        yield return "blur="+Blur;
        yield return String.Join("\t","font",FontName,FontSize.ToString(),Bold?"1":"0",LineGap.ToString(),OutlineTenths.ToString());
        foreach(var item in Items)
            yield return String.Join("\t",item.Id,item.Caption,item.Unit,item.TextColor,item.ShadowColor);
    }
    public bool SameAs(WidgetLayout other){return Lines().SequenceEqual(other.Lines());}
    public void Save(string path){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(temp,Lines(),new UTF8Encoding(false,true));
            if(File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
