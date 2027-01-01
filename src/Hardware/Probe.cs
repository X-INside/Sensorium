using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Principal;
using Microsoft.Win32;
using LibreHardwareMonitor.Hardware;
[assembly:System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

class Reading {
    public string source, device, id, label, type, unit;
    public double? value;
}
partial class Sample {
    public PowerFrame gpuFrame;
    public CpuPoint cpuFrame;
    public EnergyPoint energy;
    public List<Reading> readings = new List<Reading>();
    public void Put(string source,string device,string id,string label,string type,string unit,double? value) {
        if (value.HasValue && (Double.IsInfinity(value.Value) || Double.IsNaN(value.Value))) value=null;
        readings.Add(new Reading {source=source, device=device,id=id,label=label,type=type,unit=unit,
            value=value.HasValue ? (double?)Math.Round(value.Value,source=="NVAPI" || source=="Intel VID"?6:5) : null});
    }
}
class Capture {
    public CpuLayout cpuLayout;
    public EnergyPoint energyStart;
    public int? energyExponent;
    public GpuProfile gpu;
    public string start, cpu, board, libVersion, bios, manufacturer;
    public bool admin, pawnInstalled;
    public List<string> notes=new List<string>();
}
partial class Probe {
    static Capture run = new Capture();
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;
    static void Note(string message) {
        if(run.notes.Count>=40)return;
        if(!run.notes.Contains(message)) {run.notes.Add(message); Console.WriteLine(message);}
    }
    static void Guard(string name,Action read) {
        try { read(); } catch(Exception e) {Note(name+" · "+e.GetBaseException().GetType().Name+" "+e.GetBaseException().Message);}
    }
    static readonly Dictionary<string,string> units=new Dictionary<string,string>{
        {"Voltage","V"},{"Current","A"},{"Power","W"},{"Clock","MHz"},{"Temperature","°C"},
        {"Load","%"},{"Frequency","Hz"},{"Fan","RPM"},{"Control","%"},{"Level","%"},{"Factor","×"},
        {"Data","GiB"},{"SmallData","MiB"},{"Throughput","B/s"},{"Flow","L/h"},{"Energy","mWh"},
        {"Humidity","%"},{"Noise","dBA"},{"TimeSpan","s"},{"Timing","ns"},{"Conductivity","µS/cm"}
    };
    // The NVIDIA thermal indices depend on the number of targets reported by
    // the driver. Keep the original pin IDs, but assign them by sensor identity.
    static string LhmKey(string id,string type,string label) {
        const string gpu="/gpu-nvidia/0/";
        if(!id.StartsWith("/gpu-nvidia/",StringComparison.Ordinal))return id;
        if(id.StartsWith(gpu,StringComparison.Ordinal)) {
            if(type=="Temperature") {
                if(label=="GPU Hot Spot")return gpu+"temperature/2";
                if(label=="GPU Memory Junction")return gpu+"temperature/3";
                // A regular thermal target can occupy one of our reserved IDs.
                if(id==gpu+"temperature/2" || id==gpu+"temperature/3")return id+"/"+label;
            }
            if(type=="Load" && label=="GPU Board Power")return gpu+"load/5/GPU Board Power";
        }
        // LHM 0.9.6 assigns the same load index to GPU Bus and GPU Memory.
        return type=="Load"?id+"/"+label:id;
    }
    static void ReadLhm(IHardware h,Sample sample,string parent) {
        string dev=h.Name;
        if(parent.Length>0) dev=parent+" / "+dev;
        Guard("LHM "+dev,delegate {
            h.Update();
            if(sample==null) return;
            foreach(ISensor sensor in h.Sensors) {
                // The UI owns its rolling chart. Don't keep a second, day-long history.
                if(sensor.ValuesTimeWindow!=TimeSpan.Zero)sensor.ValuesTimeWindow=TimeSpan.Zero;
                string type=sensor.SensorType.ToString(), unit;
                if(!units.TryGetValue(type,out unit)) unit="";
                string key=LhmKey(sensor.Identifier.ToString(),type,sensor.Name);
                if(key.StartsWith("/nvme/") && type=="Data")unit="GB";
                if(sensor.Name=="Power On Hours")unit="h";
                if(sensor.Name=="Power On Count")unit="次";
                sample.Put("LHM",dev,key,sensor.Name,type,unit,sensor.Value);
            }
            if(ProfileEnabled && h.Identifier.ToString()=="/lpc/nct6798d/0") {
                object superIo=ReadCachedBoardValues(h,sample,dev);
                ReadZ790(sample,superIo);
            }
        });
        foreach(IHardware sub in h.SubHardware) ReadLhm(sub,sample,dev);
    }
    static string Reg(string path,string key) {return Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\"+path,key,""),CI).Trim();}
    static void IdentifyHost() {
        run.start=DateTimeOffset.Now.ToString("o");
        run.cpu=Reg(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString");
        run.board=Reg(@"HARDWARE\DESCRIPTION\System\BIOS","BaseBoardProduct");
        run.manufacturer=Reg(@"HARDWARE\DESCRIPTION\System\BIOS","BaseBoardManufacturer");
        run.bios=Reg(@"HARDWARE\DESCRIPTION\System\BIOS","BIOSVersion");
        run.libVersion=typeof(Computer).Assembly.GetName().Version.ToString();
        run.admin=new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO")) run.pawnInstalled=key!=null;
    }
}
