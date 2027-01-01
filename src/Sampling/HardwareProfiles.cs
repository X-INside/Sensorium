using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Xml;

// Deliberately compiled only into the ordinary sampler. No script, register,
// provider path or hardware command can be supplied through this format.
sealed partial class HardwareProfiles {
    public sealed class Rail {
        public string Id,Name;
        public int Input;
        public double Gain;
        public bool Candidate;
    }
    public sealed class Rule {
        public string Board,Bios,Cpu,Device,Id,Unit,Name;
        public bool Hide;
        public double Scale,Offset;
        public bool Matches(Capture host,Reading r){
            return (Board==null || Board==host.board) && (Bios==null || Bios==host.bios)
                && (Cpu==null || Cpu==host.cpu) && (Device==null || Device==r.device) && Unit==r.unit;
        }
    }
    public bool Cpu,Board,Gpu;
    public string Model,Bios,Fingerprint,SamplingFingerprint,Warning;
    public string DiskHash {get;private set;}
    public int P,E,Threads;
    public readonly List<Rail> Rails=new List<Rail>();
    public readonly SortedDictionary<int,string> Fans=new SortedDictionary<int,string>();
    public readonly Dictionary<string,string> Inputs=new Dictionary<string,string>();
    public readonly Dictionary<string,List<Rule>> Rules=new Dictionary<string,List<Rule>>();
    public static readonly string PathName=Path.Combine(Path.GetDirectoryName(typeof(HardwareProfiles).Assembly.Location),"profiles","hardware.xml");
    static readonly Lazy<HardwareProfiles> current=new Lazy<HardwareProfiles>(Load);
    public static HardwareProfiles Current {get{return current.Value;}}
    static HardwareProfiles Load(){
        try{
            if(File.Exists(PathName))return Read(PathName);
        }catch(Exception e){
            var defaults=Defaults();
            defaults.Warning="硬件配置无效，已使用内置配置 · "+e.Message;
            return defaults;
        }
        return Defaults();
    }
    public static HardwareProfiles Defaults(){
        using(var stream=typeof(HardwareProfiles).Assembly.GetManifestResourceStream("hardware.xml"))return Parse(stream);
    }
    public static HardwareProfiles Read(string path){
        return ReadChanged(path,null);
    }
    // Hash and parse one immutable snapshot, including when an editor replaces the path.
    public static HardwareProfiles ReadChanged(string path,string previous){
        using(var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
            string key=HashFile(stream);
            if(key==previous)return null;
            stream.Position=0;
            var result=Parse(stream);
            result.DiskHash=key;
            return result;
        }
    }
    static string HashFile(Stream stream){
        Require(stream.Length<=262144,"硬件配置文件应小于 256 KiB");
        using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(stream));
    }
    static string ContentKey(XmlElement root){
        using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(root.OuterXml)));
    }
    static void CheckViews(XmlElement views){
        Check(views,"","panel");
        var required=new HashSet<string>{"cpu","board","gpu"};
        foreach(XmlElement panel in views.ChildNodes){
            Check(panel,"module description","row");
            Require(required.Remove(Value(panel,"module")),"适配页模块重复或未知");
            Value(panel,"description");
            var ids=new HashSet<string>();
            foreach(XmlElement row in panel.ChildNodes){
                Check(row,"id name source rule");
                Require(ids.Add(Value(row,"id")),"适配页同一模块中的通道不能重复");
                Value(row,"name");Value(row,"source");Value(row,"rule");
            }
        }
        Require(required.Count==0,"适配页缺少模块 "+String.Join("、",required));
    }
    static void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    static string Field(XmlElement element,string key){
        string subject=element.GetAttribute("name");
        if(String.IsNullOrEmpty(subject))subject=element.GetAttribute("id");
        string title;
        switch(key){
            case "index":title="风扇通道";break;
            case "input":title="ADC 通道";break;
            case "scale":case "gain":title="倍率";break;
            case "offset":title="偏移";break;
            case "name":title="名称";break;
            case "id":title="通道标识";break;
            case "unit":title="原始单位";break;
            case "model":title="设备名称";break;
            default:title=key;break;
        }
        return String.IsNullOrEmpty(subject)?title:subject+" · "+title;
    }
    static string Value(XmlElement element,string key,string fallback=null){
        if(!element.HasAttribute(key) && fallback!=null)return fallback;
        var s=element.GetAttribute(key).Trim();
        Require(s.Length>0 && s.Length<=180 && !s.Any(Char.IsControl),Field(element,key)+" 为空或格式错误");
        return s;
    }
    static string Optional(XmlElement e,string key){return e.HasAttribute(key)?Value(e,key):null;}
    static int Index(XmlElement e,string key,int max){
        int n;
        Require(Int32.TryParse(Value(e,key),NumberStyles.None,CultureInfo.InvariantCulture,out n) && n>=0 && n<=max,Field(e,key)+" 需要 0 至 "+max+" 的整数");
        return n;
    }
    static double Number(XmlElement e,string key,string fallback,double min,double max){
        double n;
        Require(Double.TryParse(Value(e,key,fallback),NumberStyles.Float,CultureInfo.InvariantCulture,out n) && n>=min && n<=max,
            Field(e,key)+" 请输入 "+min+" 至 "+max+" 的数字");
        return n;
    }
    static bool Flag(XmlElement element,string name,bool fallback){
        bool value;
        Require(Boolean.TryParse(Value(element,name,fallback?"true":"false"),out value),element.Name+" · "+name+" 只能为 true 或 false");
        return value;
    }
    static void Check(XmlElement e,string attributes,string children=""){
        var keys=attributes.Split(' ');
        foreach(XmlAttribute a in e.Attributes)Require(keys.Contains(a.Name),"未知属性 "+e.Name+"."+a.Name);
        var names=children.Split(' ');
        foreach(XmlNode n in e.ChildNodes)
            Require(n is XmlElement && names.Contains(n.Name),"未知元素 "+e.Name+"."+n.Name);
    }
    static HardwareProfiles Parse(Stream stream){
        Require(stream!=null && stream.Length<=262144,"硬件配置文件应小于 256 KiB");
        var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,IgnoreComments=false,
            IgnoreWhitespace=true,MaxCharactersInDocument=262144};
        var doc=new XmlDocument{XmlResolver=null};
        using(var reader=XmlReader.Create(stream,settings))doc.Load(reader);
        var p=new HardwareProfiles();
        p.document=(XmlDocument)doc.CloneNode(true);
        foreach(XmlNode comment in doc.SelectNodes("//comment()").Cast<XmlNode>().ToArray())comment.ParentNode.RemoveChild(comment);
        var root=doc.DocumentElement;
        Require(root.Name=="profiles" && Value(root,"version")=="1","不兼容的硬件配置版本");
        Check(root,"version","cpu board gpu device views");
        p.Fingerprint=ContentKey(root);
        // UI descriptions and row order do not affect history compatibility.
        Require(root.GetElementsByTagName("views").Count<=1,"适配页只能有一个 views 节点");
        if(root["views"]!=null){
            CheckViews(root["views"]);
            root.RemoveChild(root["views"]);
        }
        p.SamplingFingerprint=ContentKey(root);
        foreach(string section in new[]{"cpu","board","gpu"})
            Require(root.GetElementsByTagName(section).Count==1,section+" 适配模块必须且只能出现一次");
        var cpu=root["cpu"];
        Check(cpu,"adapter enabled pCores eCores threadsPerP");
        Require(Value(cpu,"adapter")=="i7-14700kf","未知 CPU 模块");
        p.Cpu=Flag(cpu,"enabled",true);
        p.P=Index(cpu,"pCores",128);p.E=Index(cpu,"eCores",128);p.Threads=Index(cpu,"threadsPerP",2);
        Require(p.P==8 && p.E==12 && p.Threads==2,"14700KF 模块只支持已验证的 8P+12E、28 线程配置");
        var board=root["board"];
        Check(board,"adapter enabled model bios","rail fan");
        Require(Value(board,"adapter")=="z790a-s","未知主板模块");
        p.Board=Flag(board,"enabled",true);
        p.Model=Value(board,"model");p.Bios=Value(board,"bios");
        foreach(XmlElement item in board.ChildNodes){
            if(item.Name=="fan"){
                Check(item,"index name");
                int channel=Index(item,"index",31);
                Require(!p.Fans.ContainsKey(channel),"风扇通道 "+channel+" 重复，请检查接口编号");
                p.Fans.Add(channel,Value(item,"name"));
            }else{
                Check(item,"id input gain name candidate");
                var rail=new Rail{Id=Value(item,"id"),Input=Index(item,"input",15),Name=Value(item,"name"),
                    Gain=Number(item,"gain",null,0.01,32),Candidate=Flag(item,"candidate",false)};
                Require(rail.Id.StartsWith("V",StringComparison.Ordinal) && rail.Id.All(Char.IsLetterOrDigit)
                    && !p.Rails.Any(r=>r.Id==rail.Id || r.Input==rail.Input),"电压 ID 或 ADC 重复或无效 · "+rail.Id);
                p.Rails.Add(rail);
            }
        }
        var gpu=root["gpu"];
        Check(gpu,"adapter enabled","input");
        Require(Value(gpu,"adapter")=="rtx4070-super","未知显卡模块");
        p.Gpu=Flag(gpu,"enabled",true);
        foreach(XmlElement item in gpu.ChildNodes){
            Check(item,"id name");
            string id=Value(item,"id");
            Require(id=="pcie" || id=="12vhpwr","未知显卡供电通道");
            Require(!p.Inputs.ContainsKey(id),"显卡分路重复 · "+id);
            p.Inputs.Add(id,Value(item,"name"));
        }
        foreach(XmlElement match in root.GetElementsByTagName("device")){
            Check(match,"cpu board bios model enabled","channel");
            Require(match.HasAttribute("cpu") || match.HasAttribute("board") || match.HasAttribute("model"),"来源设备、处理器和主板至少填写一项");
            var ids=new HashSet<string>();
            foreach(XmlElement e in match.ChildNodes){
                Check(e,"id unit name scale offset hide");
                var r=new Rule{Board=Optional(match,"board"),Bios=Optional(match,"bios"),Cpu=Optional(match,"cpu"),Device=Optional(match,"model"),
                    Id=Value(e,"id"),Unit=Value(e,"unit"),Name=Optional(e,"name"),Hide=Flag(e,"hide",false),
                    Scale=Number(e,"scale","1",0.001,1000),Offset=Number(e,"offset","0",-1000,1000)};
                Require(ids.Add(r.Id),"重复通道 "+r.Id);
                Require(r.Unit!="RPM" || r.Offset==0,"风扇不能偏移 0 RPM");
                if(!Flag(match,"enabled",true))continue;
                if(!p.Rules.ContainsKey(r.Id))p.Rules.Add(r.Id,new List<Rule>());
                p.Rules[r.Id].Add(r);
            }
        }
        return p;
    }
}
