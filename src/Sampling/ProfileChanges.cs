using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;

sealed partial class HardwareProfiles {
    XmlDocument document;
    public XmlDocument Edit(){return (XmlDocument)document.CloneNode(true);}
    static byte[] Serialize(XmlDocument doc){
        using(var bytes=new MemoryStream()){
            var options=new XmlWriterSettings{Indent=true,Encoding=new UTF8Encoding(false,true)};
            using(var writer=XmlWriter.Create(bytes,options))doc.Save(writer);
            return bytes.ToArray();
        }
    }
    public static HardwareProfiles Validate(XmlDocument doc){
        using(var bytes=new MemoryStream(Serialize(doc)))return Parse(bytes);
    }
    public static string DiskKey(string path){
        if(!File.Exists(path))return "";
        using(var stream=File.OpenRead(path))return HashFile(stream);
    }
    // Commit only a previously validated snapshot, on the same volume. Keep the
    // previous bytes in case a valid calibration turns out to be inappropriate.
    public string Commit(string path,string expected){
        if(Warning!=null)throw new InvalidDataException(Warning);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            var bytes=Serialize(document);
            File.WriteAllBytes(temp,bytes);
            string key=DiskKey(temp);
            if(Read(temp).Fingerprint!=Fingerprint)throw new InvalidDataException("保存前校验失败");
            if(expected!=DiskKey(path))throw new IOException("配置文件已在外部更改，请采用文件后再编辑");
            if(expected.Length>0)File.Replace(temp,path,path+".bak",true);
            else File.Move(temp,path);
            return key;
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}

sealed partial class Catalog {
    // Cache only the last raw observations in memory. A draft can be evaluated
    // against exactly the same frame without touching hardware or live statistics.
    Sample latest;
    readonly Dictionary<string,Reading> descriptors=new Dictionary<string,Reading>();
    double latestStamp;
    public HardwareProfiles Profiles {get{return config;}}
    public bool HasSample {get{return latest!=null && latest.readings.Count>0;}}
    public IEnumerable<string> ProfileIssues {get{return frame==null?Enumerable.Empty<string>():frame.Issues;}}
    public IEnumerable<Reading> Channels {get{return input.Values;}}
    public Reading Channel(string id){Reading r;return input.TryGetValue(id,out r)?r:null;}
    public string GpuModel {
        get{
            var gpu=Channel(GPower)??Channel(GTemp)??Channels.FirstOrDefault(r=>r.id.StartsWith("/gpu-"));
            return gpu==null?"":gpu.device;
        }
    }
    void RememberRaw(Sample s,double stamp){
        latest=s;latestStamp=stamp;
        foreach(var r in s.readings){
            if(String.IsNullOrEmpty(r.id) || descriptors.ContainsKey(r.id) || !input.ContainsKey(r.id))continue;
            descriptors.Add(r.id,new Reading{source=r.source,device=r.device,id=r.id,label=r.label,type=r.type,unit=r.unit});
        }
    }
    public Catalog Preview(HardwareProfiles next){
        if(!HasSample)throw new InvalidOperationException("请等待首轮采样完成");
        var preview=new Catalog(next){names=names};
        // A skipped driver read must not erase that channel's history on Save.
        // Keep only its definition, never fill a gap with an earlier value.
        var sample=new Sample();
        sample.readings.AddRange(latest.readings);
        var present=new HashSet<string>(latest.readings.Select(r=>r.id));
        foreach(var pair in descriptors)if(!present.Contains(pair.Key))sample.readings.Add(pair.Value);
        preview.Update(sample,latestStamp);
        if(preview.ProfileIssues.Any())throw new InvalidDataException(preview.ProfileIssues.First());
        return preview;
    }
    static bool SameConversion(Catalog old,Catalog next,string id){
        HardwareProfiles.Rule a,b;
        if(!old.frame.Rules.TryGetValue(id,out a) && !old.input.ContainsKey(id)){
            List<HardwareProfiles.Rule> rules;
            var channel=next.Channel(id);
            if(channel!=null && old.config.Rules.TryGetValue(id,out rules))
                a=rules.FirstOrDefault(r=>r.Matches(Probe.Host,channel));
        }
        next.frame.Rules.TryGetValue(id,out b);
        if((a==null?1:a.Scale)!=(b==null?1:b.Scale) || (a==null?0:a.Offset)!=(b==null?0:b.Offset))return false;
        if(!id.StartsWith(B+"V",StringComparison.Ordinal))return true;
        var x=old.config.Rails.FirstOrDefault(v=>B+v.Id==id);
        var y=next.config.Rails.FirstOrDefault(v=>B+v.Id==id);
        return x==null || y==null?x==y:x.Input==y.Input && x.Gain==y.Gain;
    }
    bool Retain(Metric m,Catalog next){
        var old=Get(m.Id);
        return old!=null && old.Origin==m.Origin && old.Source==m.Source && old.Kind==m.Kind && old.Unit==m.Unit
            && SameConversion(this,next,m.Id);
    }
    public int Retained(Catalog next,bool transfer){
        int count=0;
        foreach(var m in next.Items){
            if(!Retain(m,next))continue;
            count++;
            if(!transfer)continue;
            var old=Get(m.Id);
            m.Current=old.Current;m.Count=old.Count;m.Low=old.Low;m.High=old.High;m.Average=old.Average;
            m.Timeline.Clear();
            foreach(var point in old.Timeline)m.Timeline.Enqueue(point);
        }
        return count;
    }
}
