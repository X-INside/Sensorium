using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using LibreHardwareMonitor.Hardware;

partial class Probe {
    sealed class Provider {
        public string Name;
        public Action<Sample> Read;
        public Action Resume;
        public Provider(string name,Action<Sample> read,Action resume=null){Name=name;Read=read;Resume=resume;}
    }
    // Hardware access stays inside fixed read-only providers. One failure must
    // not suppress unrelated hardware. Keep the original order for energy deltas.
    static List<Provider> OpenProviders(Computer pc){
        Guard("温度设备",ScanDisks);
        Guard("LHM",pc.Open);
        Guard("CPU",()=>StartCpu(pc));
        // Native libraries are optional. An AMD-only machine does not have to
        // supply the NVIDIA driver to use the generic providers.
        if(File.Exists(Path.Combine(Environment.SystemDirectory,"nvml.dll")))Guard("NVML",Nv.Open);
        if(File.Exists(Path.Combine(Environment.SystemDirectory,"nvapi64.dll")))Guard("NVAPI",GpuInput.Open);
        if(raptor!=null)Guard("RAPL",StartEnergy);
        var providers=new List<Provider>();
        providers.Add(new Provider("LHM",s=>{
            foreach(IHardware h in pc.Hardware)ReadLhm(h,s,"");
        }));
        foreach(Disk d in disks)providers.Add(new Provider("磁盘 "+d.number,d.Read));
        providers.Add(new Provider("NVML",Nv.Read));
        if(raptor!=null)providers.Add(new Provider("CPU",CaptureCpu,()=>{
            if(energy!=null)Guard("RAPL",()=>previousEnergy=energy.Snapshot(cpuClock));
        }));
        if(run.gpu!=null)providers.Add(new Provider("GPU",GpuInput.CaptureFrame));
        return providers;
    }
}

partial class Probe {
    public static Capture Host { get {return run;} }
    public static void Identify() { IdentifyHost(); }
    public static void MonitorLoop(LiveEngine engine) {
        var pc=new Computer {IsCpuEnabled=true, IsMemoryEnabled=true, IsGpuEnabled=true,
            IsMotherboardEnabled=true, IsStorageEnabled=false, IsNetworkEnabled=false, IsControllerEnabled=false};
        try {
            var providers=OpenProviders(pc);
            int lastEpoch=0;
            while(!engine.Stopped) {
                int epoch=engine.Epoch;
                if(engine.Paused){engine.Wait(Timeout.Infinite);continue;}
                if(lastEpoch!=epoch)foreach(var p in providers)if(p.Resume!=null)Guard(p.Name,p.Resume);
                lastEpoch=epoch;
                var timer=Stopwatch.StartNew();
                var s=new Sample();
                foreach(var provider in providers){
                    if(engine.Stopped)break;
                    Guard(provider.Name,()=>provider.Read(s));
                }
                if(engine.Stopped)break;
                var now=DateTime.Now;
                var elapsed=timer.ElapsedMilliseconds;
                if(!engine.Stopped && !engine.Paused && epoch==engine.Epoch)
                    engine.Deliver(s,epoch,now,elapsed,run.notes.ToArray());
#if COLLECTOR
                if(!engine.NextRequest())break;
#else
                if(!engine.Stopped && !engine.Paused)engine.Wait((int)Math.Max(50,engine.Interval-timer.ElapsedMilliseconds));
#endif
            }
        } finally {
            if(raptor!=null)Guard("CPU close",raptor.Dispose);
            Guard("NVAPI close",GpuInput.Close);
            Guard("NVML close",Nv.Close);
            Guard("LHM close",pc.Close);
        }
    }
}
