using System;
using System.Collections.Generic;
using System.Linq;

// The pipe transports raw, immutable observations. Resolve them once on the sampler
// thread. Offline replay uses the same path, including the original 2.0 collector.
partial class Sample {
    public SensorFrame Prepared;
}
sealed class SensorFrame {
    public readonly HardwareProfiles Config;
    public readonly Dictionary<string,Reading> Input=new Dictionary<string,Reading>();
    public readonly Dictionary<string,HardwareProfiles.Rule> Rules=new Dictionary<string,HardwareProfiles.Rule>();
    public readonly List<string> Issues=new List<string>();
    public readonly bool Cpu,Board,Gpu;
    readonly HashSet<string> conflicts=new HashSet<string>();
    public SensorFrame(Sample s,HardwareProfiles config,Capture host){
        Config=config;
        foreach(var r in s.readings){
            if(String.IsNullOrEmpty(r.id))continue;
            if(Input.ContainsKey(r.id))conflicts.Add(r.id);
            else Input.Add(r.id,r);
        }
        // Do not pick a winner based on enumeration order.
        foreach(string id in conflicts)Input.Remove(id);
        Cpu=config.Cpu && From(Catalog.CTemp,"Intel DTS");
        Board=config.Board && From(Catalog.BoardCpu,"NCT6798D PECI")
            && (String.IsNullOrEmpty(host.board) || host.board==config.Model)
            && (String.IsNullOrEmpty(host.bios) || host.bios==config.Bios);
        Gpu=config.Gpu && From(Catalog.GPower,"NVAPI");
        if(Board)TranslateAdc(config);
        if(config.Warning!=null)Issues.Add(config.Warning);
        foreach(var pair in config.Rules){
            // The VRAM channel may be synthesized from NVML later in the catalog.
            if(pair.Key!=Catalog.VramLoad)ResolveRule(pair.Key,host);
        }
    }
    public void ResolveRule(string key,Capture host){
        Reading r;
        List<HardwareProfiles.Rule> options;
        if(!Config.Rules.TryGetValue(key,out options) || !Input.TryGetValue(key,out r))return;
        var matched=options.Where(rule=>rule.Matches(host,r)).Take(2).ToList();
        if(matched.Count>1){Issues.Add("适配规则冲突，保留原值 · "+r.id);return;}
        if(matched.Count==1)Rules[key]=matched[0];
    }
    bool From(string id,string source){
        Reading r;
        return Input.TryGetValue(id,out r) && r.source==source;
    }
    void TranslateAdc(HardwareProfiles config){
        // A legacy export may contain only the converted voltage. A full raw frame
        // must never replace an absent ADC with a different, precomputed channel.
        if(!Input.Keys.Any(k=>k.StartsWith("cache/nct6798d/volt/",StringComparison.Ordinal)) &&
            !conflicts.Any(k=>k.StartsWith("cache/nct6798d/volt/",StringComparison.Ordinal)))return;
        var board=Input[Catalog.BoardCpu];
        foreach(var rail in config.Rails){
            string id=Catalog.B+rail.Id;
            if(conflicts.Contains(id))continue;
            Reading raw;
            double? voltage=null;
            if(Input.TryGetValue("cache/nct6798d/volt/"+rail.Input,out raw) && raw.source=="LHM cache" &&
                raw.unit=="V" && raw.value>0)voltage=Math.Round(raw.value.Value*rail.Gain,5);
            Input[id]=new Reading{id=id,device=board.device,source="Z790 ADC",type="Voltage",
                unit="V",label=rail.Name,value=voltage};
        }
    }
    public double? Value(Reading r){
        HardwareProfiles.Rule rule;
        if(!r.value.HasValue || !Rules.TryGetValue(r.id,out rule))return r.value;
        double result=r.value.Value*rule.Scale+rule.Offset;
        return Double.IsInfinity(result) || Double.IsNaN(result)?(double?)null:result;
    }
}
