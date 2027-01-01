using System;
using System.Runtime.InteropServices;
using System.Text;
partial class Probe {
    static class Nv {
        const string dll="nvml.dll";
        [StructLayout(LayoutKind.Sequential)] struct Memory { public ulong total,free,used; }
        [StructLayout(LayoutKind.Sequential)] struct Usage {public uint gpu, memory;}
        [StructLayout(LayoutKind.Sequential)] struct Fan {public uint version,index,rpm;}
        [DllImport(dll)] static extern int nvmlInit_v2();
        [DllImport(dll)] static extern int nvmlShutdown();
        [DllImport(dll)] static extern int nvmlDeviceGetCount_v2(out uint n);
        [DllImport(dll)] static extern int nvmlDeviceGetHandleByIndex_v2(uint i,out IntPtr handle);
        [DllImport(dll)] static extern int nvmlDeviceGetName(IntPtr h,StringBuilder name,uint size);
        [DllImport(dll)] static extern int nvmlDeviceGetTemperature(IntPtr h,uint type,out uint v);
        [DllImport(dll)] static extern int nvmlDeviceGetPowerUsage(IntPtr h,out uint v);
        [DllImport(dll)] static extern int nvmlDeviceGetClockInfo(IntPtr h,uint type,out uint v);
        [DllImport(dll)] static extern int nvmlDeviceGetMemoryInfo(IntPtr h,out Memory v);
        [DllImport(dll)] static extern int nvmlDeviceGetUtilizationRates(IntPtr h,out Usage v);
        [DllImport(dll)] static extern int nvmlDeviceGetNumFans(IntPtr h,out uint n);
        [DllImport(dll)] static extern int nvmlDeviceGetFanSpeed_v2(IntPtr h,uint index,out uint v);
        [DllImport(dll)] static extern int nvmlDeviceGetFanSpeedRPM(IntPtr h,ref Fan info);
        [DllImport(dll)] static extern int nvmlDeviceGetEncoderUtilization(IntPtr h,out uint v,out uint period);
        [DllImport(dll)] static extern int nvmlDeviceGetDecoderUtilization(IntPtr h,out uint v,out uint period);
        [DllImport(dll)] static extern int nvmlDeviceGetPcieThroughput(IntPtr h,uint counter,out uint v);
        static bool active;
        public static void Open(){int r=nvmlInit_v2(); active=r==0; if(!active)Note("NVML 初始化错误 "+r);}
        public static void Close(){if(active)nvmlShutdown();}
        public static void Read(Sample s) {
            if(!active)return;
            uint n;if(nvmlDeviceGetCount_v2(out n)!=0)return;
            for(uint i=0;i<n;i++) {
                IntPtr h;if(nvmlDeviceGetHandleByIndex_v2(i,out h)!=0)continue;
                var name=new StringBuilder(128); nvmlDeviceGetName(h,name,128);
                Action<string,string,string,string,double> add=(id,label,type,unit,x)=>
                    s.Put("NVML",name.ToString(),"gpu/"+i+"/"+id,label,type,unit,x);
                uint v,t;
                if(nvmlDeviceGetTemperature(h,0,out v)==0)add("temp","GPU Core","Temperature","°C",v);
                if(nvmlDeviceGetPowerUsage(h,out v)==0)add("power","Board Power","Power","W",v/1000.0);
                string[] clocks={"Graphics","SM","Memory","Video"};
                for(uint k=0;k<4;k++) if(nvmlDeviceGetClockInfo(h,k,out v)==0)add("clock/"+k,clocks[k],"Clock","MHz",v);
                Memory m;Usage u;
                if(nvmlDeviceGetMemoryInfo(h,out m)==0) {
                    add("used","VRAM Used","SmallData","MiB",m.used/1048576.0);
                    add("free","VRAM Free","SmallData","MiB",m.free/1048576.0);
                    add("total","VRAM Total","SmallData","MiB",m.total/1048576.0);
                }
                if(nvmlDeviceGetUtilizationRates(h,out u)==0) {
                    add("load","GPU Utilization","Load","%",u.gpu);
                    add("memio","Memory I/O Busy","Load","%",u.memory);
                }
                if(nvmlDeviceGetEncoderUtilization(h,out v,out t)==0)add("enc","Encoder","Load","%",v);
                if(nvmlDeviceGetDecoderUtilization(h,out v,out t)==0)add("dec","Decoder","Load","%",v);
                for(uint k=0;k<2;k++) if(nvmlDeviceGetPcieThroughput(h,k,out v)==0)add("pcie/"+k,k==0?"PCIe TX":"PCIe RX","Throughput","KB/s",v);
                uint nf;
                if(nvmlDeviceGetNumFans(h,out nf)==0) for(uint j=0;j<nf;j++){
                    var info=new Fan {version=(1u<<24)+(uint)Marshal.SizeOf(typeof(Fan)),index=j};
                    string label="GPU Fan #"+(j+1);
                    if(nvmlDeviceGetFanSpeed_v2(h,j,out v)==0)add("duty/"+j,label,"Control","%",v);
                    if(nvmlDeviceGetFanSpeedRPM(h,ref info)==0)add("fan/"+j,label,"Fan","RPM",info.rpm);
                }
            }
        }
    }
}
