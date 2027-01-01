using System;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.Hardware.Cpu;

partial class Probe {
    const string RKey="i7-14700kf/";
    static RaptorLake raptor;
    static EnergyReader energy;
    static EnergyPoint previousEnergy;
    static readonly Stopwatch cpuClock=Stopwatch.StartNew();
    static void StartEnergy() {
        energy=raptor.Energy();
        run.energyExponent=energy.exponent;
        if(!energy.exponent.HasValue) {
            Note("RAPL 能量单位不可用，跳过功耗差额。");energy=null;return;
        }
        previousEnergy=run.energyStart=energy.Snapshot(cpuClock);
    }
    static void CaptureEnergy(Sample s) {
        var prev=previousEnergy;
        var now=previousEnergy=s.energy=energy.Snapshot(cpuClock);
        if(prev==null)return;
        double dt=now.ms-prev.ms;
        if(now.span>5 || prev.span>5){Note("RAPL 读取间隔过长，已跳过受影响的功耗。");return;}
        var pkg=EnergyReader.Watts(prev.pkg,now.pkg,energy.exponent,dt);
        var ia=EnergyReader.Watts(prev.ia,now.ia,energy.exponent,dt);
        var pp1=EnergyReader.Watts(prev.pp1,now.pp1,energy.exponent,dt);
        if(prev.pkg==now.pkg || prev.ia==now.ia){pkg=null;ia=null;}
        Action<string,string,double?> emit=(key,label,w)=>s.Put("Intel RAPL",run.cpu,RKey+"power/"+key,label,"Power","W",w);
        emit("pkg","CPU Package",pkg);
        emit("ia","CPU IA Cores",ia);
        emit("pp1","PP1 计数增量折算",pp1);
        emit("other","封装差额 (Package − IA)",pkg>=ia ? pkg-ia : null);
    }
    static void StartCpu(Computer pc) {
        if(!run.admin || !run.pawnInstalled || !run.cpu.Contains("14700KF"))return;
        raptor=new RaptorLake(pc.Hardware.OfType<GenericCpu>().Single());
        run.cpuLayout=raptor.layout;

        if(!raptor.layout.pp0)Note("未加载 IntelMCHBAR，IA 温度将留空。");
        Console.WriteLine("Intel 14700KF | 8P + 12E | PP0={0} | TjMax {1} C",raptor.layout.pp0,raptor.layout.target[0]);
    }

    static void AddCpu(Sample s,CpuPoint p) {
        s.cpuFrame=p;
        string name=run.cpu;
        s.Put("Intel PP0",name,RKey+"ia","CPU IA Cores","Temperature","°C",p.ia);
        s.Put("Intel DTS",name,RKey+"package","CPU Package","Temperature","°C",p.package);
        bool allTemp=true,allVid=true;
        double?[] vids=new double?[20];
        for(int i=0;i<20;i++){
            string label=i<8?"P-Core #"+(i+1):"E-Core #"+(i-7);
            string prefix=RKey+"core/"+(i+1)+"/";
            s.Put("Intel DTS",name,prefix+"temp",label,"Temperature","°C",p.cores[i]);
            if(!p.cores[i].HasValue)allTemp=false;
            // IA32_PERF_STATUS bits 47:32. Keep original integer samples including zeros.
            if(p.vidRaw[i]>0 && p.vidRaw[i]<16384)vids[i]=p.vidRaw[i].Value/8192.0;
            else allVid=false;
            s.Put("Intel VID",name,prefix+"vid",label+" VID","Voltage","V",vids[i]);
        }
        s.Put("Intel DTS",name,RKey+"max","Core Max","Temperature","°C",allTemp?p.cores.Max():null);
        s.Put("Intel VID",name,RKey+"vid-max","CPU VID Max (20 cores)","Voltage","V",allVid?vids.Max():null);
        s.Put("Intel VID",name,RKey+"vid-mean","CPU VID Mean (20 cores)","Voltage","V",allVid?vids.Average():null);
    }

    static void CaptureCpu(Sample s) {
        if(raptor==null)return;
        AddCpu(s,raptor.Scan(cpuClock,false));
        if(energy!=null)Guard("RAPL",()=>CaptureEnergy(s));
    }
}
