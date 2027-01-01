using System;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.Hardware.Cpu;
using LibreHardwareMonitor.PawnIo;

class CpuPoint {
    public double ms, duration;
    public int? ia, package;
    public int?[] cores=new int?[20], vidRaw=new int?[20], sibling;
}
class CpuLayout {
    public int[] threads, secondary, apic, target;
    public uint family,model,stepping;
    public bool pp0;
}

// Only runs with the verified single-group 8P + 12E layout. No MSR or MMIO writes.
sealed partial class RaptorLake : IDisposable {
    readonly IntelMsr msr;
    public EnergyReader Energy() { return new EnergyReader(msr); }
    readonly PawnIo mch;
    public readonly CpuLayout layout;
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] static extern UIntPtr SetThreadAffinityMask(IntPtr thread, UIntPtr mask);
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessorNumber();
    static int ThreadIndex(CpuId id) {
        if(id.Affinity.Group!=0 || id.Thread<0 || id.Thread>=28 || id.Affinity.Mask!=(1UL<<id.Thread))
            throw new NotSupportedException("逻辑处理器掩码不匹配");
        return id.Thread;
    }
    public RaptorLake(GenericCpu cpu) {
        if(cpu==null || !cpu.Name.Contains("14700KF") || typeof(Computer).Assembly.GetName().Version.ToString()!="0.9.6.0")
            throw new NotSupportedException("未匹配 14700KF 和 LHM 0.9.6");
        var ids=cpu.CpuId;
        if(ids.Length!=20 || ids.SelectMany(x=>x).Select(ThreadIndex).Distinct().Count()!=28 ||
            !ids.Select((c,i)=>c.Length==(i<8?2:1) &&
               c.All(x=>x.Family==6 && x.Model==0xB7 && x.CoreType==(i<8?CoreType.Performance:CoreType.Efficient))).All(x=>x))
            throw new NotSupportedException("CPU 拓扑与 14700KF 预期不一致");
        layout=new CpuLayout {family=ids[0][0].Family,model=ids[0][0].Model,stepping=ids[0][0].Stepping,
            threads=ids.Select(c=>ThreadIndex(c[0])).ToArray(),
            secondary=ids.Take(8).Select(c=>ThreadIndex(c[1])).ToArray(),
            apic=ids.Select(c=>(int)c[0].ApicId).ToArray(),target=new int[20]};
        msr=new IntelMsr();
        try {
            for(int i=0;i<20;i++){
                uint lo,hi;
                if(!msr.ReadMsr(0x1A2,out lo,out hi,ids[i][0].Affinity))throw new InvalidOperationException("无法读取温度目标");
                int target=(int)((lo>>16)&255);
                if(target<70 || target>125)throw new InvalidOperationException("温度目标无效");
                layout.target[i]=target;
            }
            var asm=Assembly.GetExecutingAssembly();
            if(asm.GetManifestResourceNames().Contains("IntelMCHBAR.bin")){
                var loader=typeof(PawnIo).GetMethod("LoadModuleFromResource",BindingFlags.Static|BindingFlags.NonPublic);
                if(loader!=null) mch=(PawnIo)loader.Invoke(null,new object[]{asm,"IntelMCHBAR.bin"});
                layout.pp0=mch!=null && mch.IsLoaded;
            }
        } catch {Dispose();throw;}
    }
    int? ReadDts(uint address, int target) {
        uint lo,hi;
        if(!msr.ReadMsr(address,out lo,out hi) || (lo&0x80000000)==0)return null;
        int value=target-(int)((lo>>16)&127);
        return value>=0?(int?)value:null;
    }
    int? ReadIa() {
        if(!layout.pp0)return null;
        uint count;var data=new long[1];
        // PP0_TEMPERATURE[7:0] only. Reject unknown layouts, never substitute package or Core Max.
        int hr=mch.ExecuteHr("ioctl_read_dword",new long[]{0x597C},1,data,1,out count);
        if(hr!=0 || count!=1 || data[0]<=0 || data[0]>125)return null;
        return (int)data[0];
    }
    public CpuPoint Scan(Stopwatch clock,bool siblings) {
        var p=new CpuPoint {ms=clock.Elapsed.TotalMilliseconds,sibling=siblings?new int?[8]:null};
        p.ia=ReadIa();
        var th=GetCurrentThread();
        UIntPtr original=UIntPtr.Zero;
        try {
            for(int j=0;j<20;j++) {
                int lp=layout.threads[j];
                var prev=SetThreadAffinityMask(th,new UIntPtr(1UL<<lp));
                if(prev==UIntPtr.Zero)continue;
                if(original==UIntPtr.Zero)original=prev;
                if(GetCurrentProcessorNumber()!=lp)continue;
                p.cores[j]=ReadDts(0x19C,layout.target[j]);
                uint lo,hi;
                if(msr.ReadMsr(0x198,out lo,out hi))p.vidRaw[j]=(int)(hi&0xffff);
                if(j==0)p.package=ReadDts(0x1B1,layout.target[0]);
                if(siblings && j<8) {
                    int other=layout.secondary[j];
                    if(SetThreadAffinityMask(th,new UIntPtr(1UL<<other))!=UIntPtr.Zero && GetCurrentProcessorNumber()==other)
                        p.sibling[j]=ReadDts(0x19C,layout.target[j]);
                }
            }
        } finally {
            if(original!=UIntPtr.Zero && SetThreadAffinityMask(th,original)==UIntPtr.Zero)
                throw new InvalidOperationException("无法恢复采集线程亲和性");
        }
        p.duration=clock.Elapsed.TotalMilliseconds-p.ms;
        p.ms+=p.duration/2;
        return p;
    }
    public void Dispose(){if(mch!=null)mch.Close();if(msr!=null)msr.Close();}
}
