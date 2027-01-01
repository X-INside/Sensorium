using System;
using System.Collections.Generic;
using System.Linq;

sealed partial class Catalog {
    IEnumerable<int> Indices(string prefix,string suffix){
        var found=new SortedSet<int>();
        foreach(string key in input.Keys){
            if(!key.StartsWith(prefix,StringComparison.Ordinal) || !key.EndsWith(suffix,StringComparison.Ordinal))continue;
            int length=key.Length-prefix.Length-suffix.Length,n;
            if(length>0 && Int32.TryParse(key.Substring(prefix.Length,length),out n) && n>=0 && n<65536)found.Add(n);
        }
        return found;
    }
    static string DeviceOf(string id){
        if(id.StartsWith("gpu/") || id.StartsWith("/gpu-") || id.StartsWith("/gpu/"))return Card;
        if(id.StartsWith("/intelcpu/") || id.StartsWith("/amdcpu/") || id.StartsWith("/cpu/") || id.StartsWith("/genericcpu/"))return Cpu;
        if(id.StartsWith("/memory/") || id.StartsWith("/ram/") || id.StartsWith("/vram/"))return Memory;
        if(id.StartsWith("disk/") || id.StartsWith("/nvme/") || id.StartsWith("/hdd/") || id.StartsWith("/ssd/"))return Disk;
        return Board;
    }
    static string KindOf(Reading r){
        switch(r.type){
            case "Temperature":return Temp;
            case "Fan":case "Control":return Fan;
            case "Voltage":return Volt;
            case "Current":return Amp;
            case "Power":return Power;
            case "Frequency":case "Clock":return Clock;
            case "Load":case "Level":return Usage;
            case "Data":case "SmallData":return Size;
            case "Throughput":return Speed;
        }
        switch(r.unit){
            case "°C":return Temp;
            case "RPM":return Fan;
            case "V":return Volt;
            case "A":return Amp;
            case "W":return Power;
            case "MHz":case "Hz":return Clock;
            case "%":return Usage;
            case "MiB":case "GiB":case "GB":return Size;
            case "B/s":case "KB/s":return Speed;
        }
        return Other;
    }
    // Prefer one provider only for known equivalents on the same single GPU.
    // Physical ordering can differ between NVML and LHM on multi-GPU systems.
    static readonly Dictionary<string,string> NvAliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
        {"Temperature/GPU Core","temp"},{"Power/GPU Package","power"},{"Clock/GPU Core","clock/0"},
        {"Clock/GPU Memory","clock/2"},{"Load/GPU Core","load"},{"SmallData/GPU Memory Used","used"},
        {"SmallData/GPU Memory Free","free"},{"SmallData/GPU Memory Total","total"}
    };
    bool Suppressed(Reading r,bool singleGpu){
        var id=r.id;
        if(frame!=null && frame.Rules.ContainsKey(id))return false;
        if(HasCpuProfile && id.StartsWith(L))return true;
        if(HasBoardProfile && id.StartsWith(M))return true;
        if(HasGpuProfile && (id.StartsWith(N) || id==G+"power"))return true;
        // SPD metadata and virtual memory are not additional live module
        // temperatures or physical RAM. Explicit device rules may expose them.
        if(id.StartsWith("/vram/"))return true;
        if(id.StartsWith("/memory/dimm/") && (id.Contains("/timing/") || id.Contains("/data/")
            || (r.label??"").Contains("Sensor Resolution") || (r.label??"").EndsWith(" Limit")))return true;
        if(singleGpu && id.StartsWith(N)){
            string alias;
            Reading nv;
            if(NvAliases.TryGetValue(r.type+"/"+r.label,out alias) && input.TryGetValue(G+alias,out nv)
                && nv.source=="NVML" && nv.device==r.device && nv.unit==r.unit)return true;
        }
        return false;
    }
    void RegisterGeneric(){
        bool single=!input.Keys.Any(k=>(k.StartsWith("gpu/") && !k.StartsWith(G)) ||
            (k.StartsWith("/gpu-nvidia/") && !k.StartsWith(N)));
        foreach(var r in input.Values.OrderBy(x=>x.id,StringComparer.Ordinal)){
            if(known.ContainsKey(r.id) || (r.source!="LHM" && r.source!="NVML" && r.source!="Storage") ||
               Suppressed(r,single))continue;
            string dev=DeviceOf(r.id),kind=KindOf(r);
            string label=String.IsNullOrWhiteSpace(r.label)?r.id:r.label;
            var parts=r.id.TrimStart('/').Split('/');
            int n;
            if((dev==Card || dev==Cpu) && parts.Length>1 && Int32.TryParse(parts[1],out n) && (n!=0 || (dev==Card && !single)))
                label=(dev==Card?"GPU ":"CPU ")+(n+1)+" · "+label;
            if(dev==Memory && parts.Length>2 && parts[1]=="dimm" && Int32.TryParse(parts[2],out n))
                label="DIMM "+(n+1)+" · "+label;
            Add(r.id,label,dev,kind,"自动识别 · "+r.source+" · "+r.label);
        }
    }
    public Metric Primary(string id){
        Metric m=Get(id);
        if(m!=null)return m;
        if(id==GPower && Get(G+"power")!=null)return Get(G+"power");
        bool cpu=id==CTemp || id==CPower;
        string[] choices=cpu
            ? new[]{"CPU Package","CPU Package Power","CPU (Tctl/Tdie)","CPU Tctl/Tdie","CPU Die (average)","CPU Core (Tctl/Tdie)","CPU PPT","CPU Cores"}
            : new[]{"GPU Core","GPU Package","GPU Power","Board Power","GPU Total Board Power"};
        string kind=id==CTemp || id==GTemp?Temp:Power;
        var candidates=Items.Where(x=>x.Device==(cpu?Cpu:Card) && x.Kind==kind);
        foreach(string label in choices){
            m=candidates.FirstOrDefault(x=>x.OriginalName.Equals(label,StringComparison.OrdinalIgnoreCase));
            if(m!=null)return m;
        }
        return null;
    }
    public bool LocalDefaults {get{return HasCpuProfile && HasBoardProfile && HasGpuProfile;}}
    public IEnumerable<Metric> Recommended(){
        var chosen=new List<Metric>();
        foreach(var m in new[]{Get(BoardCpu),Primary(CTemp),Primary(CPower),Primary(GTemp),Primary(GPower),Get("/ram/load/0")})
            if(m!=null && !chosen.Contains(m))chosen.Add(m);
        foreach(string device in Devices)
            foreach(string kind in new[]{Usage,Temp,Power,Fan,Size,Clock}){
                if(chosen.Any(x=>x.Device==device && x.Kind==kind))continue;
                var m=Items.FirstOrDefault(x=>x.Device==device && x.Kind==kind && x.Current.HasValue);
                if(m!=null)chosen.Add(m);
            }
        return chosen.Concat(Items).Distinct().Take(12);
    }
}
