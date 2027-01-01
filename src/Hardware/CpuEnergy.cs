using System;
using System.Diagnostics;
using System.Reflection;
using LibreHardwareMonitor.PawnIo;

// RAPL on the local 14700KF only. The ordinary IntelMsr wrapper can return
// zero-filled data on a failed request; require a successful ioctl and one result.
sealed class EnergyPoint {
    public double ms, span;
    public uint? pkg, ia, pp1;
    public int pkgHr, iaHr, pp1Hr;
}
sealed class EnergyReader {
    readonly PawnIo module;
    readonly long[] address=new long[1], output=new long[1];
    public readonly int? exponent;
    public EnergyReader(IntelMsr msr) {
        var field=typeof(IntelMsr).GetField("_pawnIO",BindingFlags.NonPublic|BindingFlags.Instance);
        module=field==null?null:field.GetValue(msr) as PawnIo;
        if(module==null || !module.IsLoaded)throw new NotSupportedException("IntelMSR 不可用");
        int hr;
        var unit=Register(0x606,out hr);
        if(unit.HasValue){
            int exp=(int)((unit.Value>>8)&31);
            if(exp>0 && exp<=24)exponent=exp;
        }
    }
    uint? Register(uint index,out int hr){
        uint n;
        address[0]=index;output[0]=0;
        hr=module.ExecuteHr("ioctl_read_msr",address,1,output,1,out n);
        if(hr==0 && n!=1)hr=-1;
        return hr==0?(uint?)unchecked((uint)output[0]):null;
    }
    public EnergyPoint Snapshot(Stopwatch watch){
        var p=new EnergyPoint{ms=watch.Elapsed.TotalMilliseconds};
        p.pkg=Register(0x611,out p.pkgHr);
        p.ia=Register(0x639,out p.iaHr);
        p.pp1=Register(0x641,out p.pp1Hr);
        p.span=watch.Elapsed.TotalMilliseconds-p.ms;
        p.ms+=p.span/2;
        return p;
    }
    public static double? Watts(uint? before,uint? after,int? exp,double elapsedMs){
        if(!exp.HasValue||!before.HasValue||!after.HasValue||elapsedMs<100||elapsedMs>15000)return null;
        double w=unchecked(after.Value-before.Value)*1000.0/(elapsedMs*(1L<<exp.Value));
        return w<=1000?w:(double?)null;
    }
}
