using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Collections.Generic;

// Board-specific telemetry, not a general mapping for all RTX 4070 SUPER boards.
// Protocol reference: JustAMan/pynvraw nvapi_api.py, power monitor info V3 / status V1.
class GpuProfile {
    public string name, deviceId, subsystemId, vbios, driver, mask;
    public int pcie, aux, total;
}
class InputReading {
    public uint uV,mA,mW;
}
class PowerFrame {
    public string time;
    public InputReading pcie,aux;
    public uint board_mW;
}
partial class Probe {
    static class GpuInput {
        const int InfoSize=3240, StatusSize=1436;
        const uint InfoVersion=0x30CA8,StatusVersion=0x1059C;
        const uint Device=0x278310de, Subsystem=0x15007377;
        [DllImport("nvapi64.dll",EntryPoint="nvapi_QueryInterface",ExactSpelling=true,CallingConvention=CallingConvention.Cdecl)]
        static extern IntPtr Query(uint key);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Simple();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int EnumGpu([Out] IntPtr[] devices,out int count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int GetPci(IntPtr gpu,out uint device,out uint sub,out uint rev,out uint ext);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int GetText(IntPtr gpu,[Out]StringBuilder data);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int GetDriver(out uint version,[Out]StringBuilder branch);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Monitor(IntPtr gpu,[In,Out] byte[] packet);
        static T Api<T>(uint id) where T:class {
            var ptr=Query(id);
            if(ptr==IntPtr.Zero)throw new NotSupportedException("NVAPI 未提供所需的监测入口");
            return (T)(object)Marshal.GetDelegateForFunctionPointer(ptr,typeof(T));
        }
        static void Check(int ret,string action) {
            if(ret!=0)throw new InvalidOperationException(action+" 返回 "+ret);
        }
        static uint U(byte[] bytes,int offset){return BitConverter.ToUInt32(bytes,offset);}
        static void WriteUInt(byte[] packet,int offset,uint value){Buffer.BlockCopy(BitConverter.GetBytes(value),0,packet,offset,4);}
        static Simple unload;
        static IntPtr handle;
        static Monitor status;
        static uint mask;
        static int Find(byte[] info,uint type,uint rail,int provider) {
            int found=-1;
            for(int i=0;i<32;i++) {
                if((mask & (1u<<i))==0)continue;
                int start=40+60*i;
                if(U(info,start+12)!=type || U(info,start+16)!=rail)continue;
                if(provider>=0 && (info[start+44]!=0 || info[start+45]!=provider || U(info,start+20)!=0))continue;
                if(found!=-1)throw new NotSupportedException("供电通道标识重复");
                found=i;
            }
            if(found<0)throw new NotSupportedException("供电通道配置不匹配，未启用板卡专用映射");
            return found;
        }
        public static void Open() {
            var release=Api<Simple>(0xd22bdd7e);
            Check(Api<Simple>(0x0150e828)(),"NVAPI Init");unload=release;
            var devices=new IntPtr[64]; int count;
            Check(Api<EnumGpu>(0xe5ac921f)(devices,out count),"EnumPhysicalGPUs");
            if(count!=1 || devices[0]==IntPtr.Zero){Note("仅对单张目标显卡启用分路监控");return;}
            handle=devices[0];uint dev,sub,rev,ext,driver;
            Check(Api<GetPci>(0x2ddfb66e)(handle,out dev,out sub,out rev,out ext),"PCI ID");
            if(dev!=Device || sub!=Subsystem){Note("显卡或子系统 ID 不匹配，无本机分路映射");return;}
            StringBuilder name=new StringBuilder(256),vb=new StringBuilder(256),branch=new StringBuilder(256);
            Check(Api<GetText>(0xceee8e9f)(handle,name),"GPU Name");
            Check(Api<GetText>(0xa561fd7d)(handle,vb),"VBIOS");
            Check(Api<GetDriver>(0x2926aaad)(out driver,branch),"Driver");
            var info=new byte[InfoSize];WriteUInt(info,0,InfoVersion);
            Check(Api<Monitor>(0xc12eb19e)(handle,info),"PowerMonitorGetInfo V3");
            if(U(info,0)!=InfoVersion || info[4]!=1)throw new NotSupportedException("不兼容的 NVAPI 供电监控信息");
            mask=U(info,16);
            // Require both the rail and the hardware provider, not a guessed channel index.
            int slot=Find(info,8,255,0),aux=Find(info,8,218,1),total=Find(info,1,245,-1);
            if(slot!=4 || aux!=5 || total!=0)throw new NotSupportedException("供电拓扑已改变，需重新核对");
            status=Api<Monitor>(0xf40238ef);
            run.gpu=new GpuProfile {name=name.ToString(),deviceId=dev.ToString("X8"),subsystemId=sub.ToString("X8"),
                vbios=vb.ToString(),driver=(driver/100)+"."+(driver%100).ToString("00"),mask=mask.ToString("X8"),
                pcie=slot,aux=aux,total=total};
            Console.WriteLine("{0} | {1} | PCIe ch {2} | AUX ch {3} | VBIOS {4}",name,run.gpu.driver,slot,aux,vb);
        }
        public static void Close() {
            if(unload!=null)unload();
            unload=null;status=null;handle=IntPtr.Zero;
        }
        static InputReading ReadInput(byte[] bytes,int ch) {
            int offset=28+44*ch;
            var v=new InputReading {mW=U(bytes,offset),mA=U(bytes,offset+12),uV=U(bytes,offset+16)};
            // Broad protocol checks only. Retain real zero currents and zero powers.
            if(v.uV==0 || v.uV>30000000 || v.mA>200000 || v.mW>2000000)
                throw new InvalidOperationException("无效 NVAPI 分路样本，已跳过");
            return v;
        }
        static PowerFrame Read() {
            if(status==null || run.gpu==null)return null;
            var packet=new byte[StatusSize];
            WriteUInt(packet,0,StatusVersion);WriteUInt(packet,4,mask);
            Check(status(handle,packet),"PowerMonitorGetStatus V1");
            if(U(packet,0)!=StatusVersion || (U(packet,4)&0x31)!=0x31)throw new InvalidOperationException("分路状态位缺失");
            var b=U(packet,28+44*run.gpu.total);
            if(b>2000000)throw new InvalidOperationException("整卡输入功耗无效");
            return new PowerFrame {time=DateTimeOffset.Now.ToString("o"),pcie=ReadInput(packet,run.gpu.pcie),
                aux=ReadInput(packet,run.gpu.aux),board_mW=b};
        }
        static void AddInput(Sample s,string key,string label,InputReading data) {
            string prefix="gpu/0/input/"+key+"/";
            s.Put("NVAPI",run.gpu.name,prefix+"voltage",label+" 电压","Voltage","V",data.uV/1e6);
            s.Put("NVAPI",run.gpu.name,prefix+"current",label+" 电流","Current","A",data.mA/1000.0);
            s.Put("NVAPI",run.gpu.name,prefix+"power",label+" 功耗","Power","W",data.mW/1000.0);
        }
        public static void CaptureFrame(Sample s) {
            s.gpuFrame=Read();
            if(s.gpuFrame==null)return;
            AddInput(s,"pcie","PCIe 插槽",s.gpuFrame.pcie);
            AddInput(s,"12vhpwr","12VHPWR",s.gpuFrame.aux);
            s.Put("NVAPI",run.gpu.name,"gpu/0/input/board/power","整卡输入","Power","W",s.gpuFrame.board_mW/1000.0);
        }
    }
}
