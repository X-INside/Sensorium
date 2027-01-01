using System;
using System.Linq;
using System.Collections.Generic;

sealed partial class Catalog {
    public const string Cpu="处理器", Board="主板", Card="显卡", Memory="内存", Disk="硬盘";
    public const string Temp="温度", Fan="风扇", Volt="电压", Amp="电流", Power="功耗", Clock="频率", Usage="使用率", Size="容量", Speed="传输速率";
    public const string Other="其他";
    public static readonly string[] Devices={Cpu,Board,Card,Memory,Disk};
    public static readonly string[] Groups={Temp,Fan,Volt,Amp,Power,Clock,Usage,Size,Speed,Other};
    public const string C="i7-14700kf/", G="gpu/0/", N="/gpu-nvidia/0/", L="/intelcpu/0/", B="z790a-s/", M="/lpc/nct6798d/0/";
    public const string BoardCpu=B+"TCPU", CTemp=C+"package", CPower=C+"power/pkg", GTemp=G+"temp", GPower=G+"input/board/power";
    // Keep the original card ID even when its value comes from the NVML memory snapshot.
    public const string VramLoad=N+"load/3/GPU Memory";
    readonly Dictionary<string,Metric> known=new Dictionary<string,Metric>();
    Dictionary<string,Reading> input=new Dictionary<string,Reading>();
    readonly HardwareProfiles config;
    SensorFrame frame;
    public bool HasCpuProfile,HasBoardProfile,HasGpuProfile;
    public Catalog():this(HardwareProfiles.Current){}
    public Catalog(HardwareProfiles profiles){config=profiles;}
    readonly HashSet<string> seen=new HashSet<string>();
    public readonly List<Metric> Items=new List<Metric>();
    public Metric Get(string id){Metric m;return known.TryGetValue(id,out m)?m:null;}
    public bool Update(Sample s,double stamp) {
        // An in-flight frame may have been queued before the editor committed.
        frame=s.Prepared!=null && s.Prepared.Config==config?s.Prepared:new SensorFrame(s,config,Probe.Host);
        input=frame.Input;
        RememberRaw(s,stamp);
        bool discover=Items.Count==0 || (frame.Cpu && !HasCpuProfile) || (frame.Board && !HasBoardProfile) || (frame.Gpu && !HasGpuProfile);
        HasCpuProfile|=frame.Cpu;HasBoardProfile|=frame.Board;HasGpuProfile|=frame.Gpu;
        ResolveVramLoad();
        frame.ResolveRule(VramLoad,Probe.Host);
        foreach(string id in input.Keys)if(seen.Add(id))discover=true;
        int old=Items.Count;
        if(discover)Register();
        foreach(var m in Items) {
            Reading r;
            double? value=input.TryGetValue(m.Id,out r) && r.source==m.Source && r.device==m.Origin && DisplayUnit(m.Kind,r)==m.Unit
                ? frame.Value(r):null;
            // RAM and VRAM use the Windows capacity convention (1024 MiB per displayed GB).
            if(value.HasValue && m.Kind==Size && r.unit=="MiB")value/=1024.0;
            m.Update(value,stamp);
        }
        return old!=Items.Count;
    }
    void ResolveVramLoad() {
        // Choose a single source per session. A failed NVML read must leave a gap.
        var current=Get(VramLoad);
        if(current!=null && current.Source!="NVML")return;
        Reading used,total;
        if(!input.TryGetValue(G+"used",out used) || !input.TryGetValue(G+"total",out total) ||
           used.source!="NVML" || total.source!="NVML" || used.device!=total.device || used.unit!=total.unit) {
            if(current!=null)input.Remove(VramLoad);
            return;
        }
        double? percent=total.value>0 && used.value>=0 && used.value<=total.value
            ? 100.0*used.value/total.value : null;
        input[VramLoad]=new Reading{id=VramLoad,device=used.device,source="NVML",unit="%",value=percent};
    }
    static string DisplayUnit(string kind,Reading r){
        return kind==Size && (r.unit=="MiB" || r.unit=="GiB")?"GB":r.unit;
    }
    void Add(string id,string title,string dev,string kind,string note="",string sub="") {
        Reading r;
        if(known.ContainsKey(id) || !input.TryGetValue(id,out r))return;
        HardwareProfiles.Rule rule;
        if(frame!=null && frame.Rules.TryGetValue(id,out rule)){
            if(rule.Hide)return;
            title=rule.Name??title;
            if(rule.Scale!=1 || rule.Offset!=0)note=(note+"  ·  配置换算 × "+rule.Scale+" + "+rule.Offset).Trim();
        }
        var m=new Metric{Id=id,OriginalName=title,Device=dev,Kind=kind,Unit=DisplayUnit(kind,r),Source=r.source,Origin=r.device,Sub=sub,Note=note};
        names.TryGetValue(id,out m.CustomName);
        known.Add(id,m);Items.Add(m);
    }
}
