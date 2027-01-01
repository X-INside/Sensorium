using System;
using System.Linq;

sealed partial class Catalog {
    string Core(int i){return i<=config.P?"P-Core #"+i:"E-Core #"+(i-config.P);}
    void Register() {
        if(HasBoardProfile)Add(BoardCpu,"CPU 主板温度",Board,Temp,"CPU 主板读数 · NCT6798D 0x4F4 · PECI Agent 0 Calibration · 分辨率 1 °C");
        if(HasCpuProfile)Add(CTemp,"CPU 封装",Cpu,Temp,"处理器内部的封装数字温度传感器 · Package · 与主板 CPU 温度分开采集");
        if(HasCpuProfile)Add(C+"ia","CPU IA Cores",Cpu,Temp,"处理器核心域 · PP0");
        if(HasCpuProfile)Add(C+"max","CPU 最热核心",Cpu,Temp,"当前所有物理核心温度的最大值");
        if(HasBoardProfile)Add(M+"temperature/2","主板",Board,Temp,"NCT6798D · SYSTIN");
        if(HasBoardProfile)Add(B+"TVRM","VRM 供电",Board,Temp,"ASUS EC · 仅当两次确认处于 bank 0 且数据有效时显示");
        if(HasBoardProfile)Add("cache/nct6798d/temp/13","PCH 芯片组",Board,Temp);
        Add(GTemp,"GPU 核心",Card,Temp);
        Add(N+"temperature/2","GPU 热点",Card,Temp);
        Add(N+"temperature/3","GPU 显存结温",Card,Temp);
        foreach(int i in Indices("/memory/dimm/","/temperature/0"))Add("/memory/dimm/"+i+"/temperature/0","内存 DIMM "+(i+1),Memory,Temp,"按插槽编号显示");
        foreach(var r in input.Values.Where(t=>t.id.StartsWith("disk/")).OrderBy(t=>t.id)){
            var parts=r.id.Split('/');
            if(parts.Length!=4 || parts[2]!="temp")continue;
            var title=r.device.Replace("Disk ","硬盘 ");
            int split=title.IndexOf(" · ",StringComparison.Ordinal);
            string channel=parts[3]=="0"?"综合温度":"温度 #"+parts[3];
            title=title.Insert(split<0?title.Length:split," · "+channel);
            string note=parts[3]=="0"?"此物理硬盘报告的综合温度":"同一物理硬盘上的附加温度传感器 #"+parts[3]+"，编号不代表盘序";
            Add(r.id,title,Disk,Temp,note,parts[3]=="0"||parts[3]=="2"?"":"硬盘附加温度");
        }
        if(HasBoardProfile)foreach(var fan in config.Fans){
            int i=fan.Key;
            Add(M+"fan/"+i,fan.Value,Board,Fan,"按本机转速对照映射，物理接线未单独验证");
            Add(M+"control/"+i,fan.Value+" 占空比",Board,Fan,"主板报告的控制百分比","主板风扇占空比");
            var duty=Get(M+"control/"+i);
            if(duty!=null)duty.FanSpeed=Get(M+"fan/"+i);
        }
        foreach(int i in Indices(G+"fan/","").Union(Indices(G+"duty/",""))){
            Add(G+"fan/"+i,"GPU 风扇 "+(i+1),Card,Fan,"按驱动编号显示，停转时为 0 RPM");
            Add(G+"duty/"+i,"GPU 风扇 "+(i+1)+" 百分比",Card,Fan,"按驱动编号显示");
        }
        if(HasBoardProfile)foreach(var rail in config.Rails.Where(x=>x.Id=="VCPU"))RegisterRail(rail);
        if(HasCpuProfile)Add(C+"vid-max","CPU VID 最高请求",Cpu,Volt,"本轮 20 个物理核心的最高请求电压，区别于主板 Vcore");
        if(HasCpuProfile)Add(C+"vid-mean","CPU VID 平均请求",Cpu,Volt,"本轮 20 个物理核心请求电压的算术平均值");
        if(HasBoardProfile)foreach(var rail in config.Rails.Where(x=>x.Id!="VCPU"))RegisterRail(rail);
        Add(N+"voltage/0","GPU 核心",Card,Volt);
        if(HasCpuProfile)Add(CPower,"CPU 封装",Cpu,Power,"Intel RAPL · Package 能量增量 / 时间");
        if(HasCpuProfile)Add(C+"power/ia","CPU IA Cores",Cpu,Power,"Intel RAPL · IA 核心域");
        if(HasCpuProfile)Add(C+"power/other","CPU 封装差额",Cpu,Power,"封装功耗减去 IA 核心功耗，已包含在封装中，不能归为核显功耗");
        if(HasGpuProfile)Add(GPower,"GPU 整卡输入",Card,Power,"驱动报告的整卡功耗，已包含插槽和外接供电");
        if(!HasGpuProfile)Add(G+"power","GPU 板卡",Card,Power);
        if(HasGpuProfile)foreach(string path in config.Inputs.Keys){
            string p=G+"input/"+path+"/", t=config.Inputs[path];
            string info="RTX 4070 SUPER · NVAPI 同帧输入通道";
            Add(p+"voltage",t,Card,Volt,info);
            Add(p+"current",t,Card,Amp,info);
            Add(p+"power",t,Card,Power,info);
        }
        if(HasCpuProfile)Add(L+"clock/0","CPU 基准时钟",Cpu,Clock);
        string[] clocks={"图形","SM","显存","视频"};
        for(int i=0;i<4;i++)Add(G+"clock/"+i,"GPU "+clocks[i],Card,Clock);
        if(HasCpuProfile)Add(L+"load/0","CPU 总使用率",Cpu,Usage);
        if(HasCpuProfile)Add(L+"load/1","CPU 最高线程负载",Cpu,Usage,"本轮所有逻辑处理器中最高的线程使用率");
        Add("/ram/load/0","物理内存",Memory,Usage);
        Add(G+"load","GPU 核心",Card,Usage);
        Add(G+"memio","GPU 显存读写",Card,Usage);
        Add(G+"enc","GPU 视频编码",Card,Usage);
        Add(G+"dec","GPU 视频解码",Card,Usage);
        Add(VramLoad,"GPU 显存占用",Card,Usage, input.ContainsKey(VramLoad) && input[VramLoad].source=="NVML"
            ?"同一次 NVML 采样的已用显存 / 显存总量":"驱动报告的显存占用率");
        Add(N+"load/5/GPU Board Power","GPU 整卡功耗占比",Card,Usage,"驱动报告的 Board Power 百分比，TDP 对应关系待核对");
        Add("/ram/data/0","已用物理内存",Memory,Size);
        Add("/ram/data/1","可用物理内存",Memory,Size);
        Add(G+"used","已用显存",Card,Size);
        Add(G+"free","可用显存",Card,Size);
        Add(G+"total","显存总量",Card,Size);
        Add(G+"pcie/0","GPU PCIe 发送",Card,Speed);
        Add(G+"pcie/1","GPU PCIe 接收",Card,Speed);
        if(HasCpuProfile)for(int i=1;i<=config.P+config.E;i++){
            string p=C+"core/"+i+"/";
            Add(p+"temp",Core(i),Cpu,Temp,"物理核心温度","CPU 逐核温度");
            Add(p+"vid",Core(i)+" VID",Cpu,Volt,"IA32_PERF_STATUS · 核心请求电压","CPU 逐核 VID");
            Add(L+"clock/"+i,Core(i),Cpu,Clock,"","CPU 逐核频率");
        }
        int logicalP=config.P*config.Threads;
        if(HasCpuProfile)for(int i=0;i<logicalP+config.E;i++)
            Add(L+"load/"+(i+2),i<logicalP?Core(i/config.Threads+1)+" · 线程 "+(i%config.Threads+1):Core(i-logicalP+config.P+1),Cpu,Usage,"","CPU 逻辑处理器");
        RegisterGeneric();
    }
    void RegisterRail(HardwareProfiles.Rail rail){
        string note=rail.Candidate?"候选映射 · 电压水平吻合，尚未核实物理线路":"主板 ADC · 本机分压换算";
        if(rail.Id=="VCPU" && !rail.Candidate)note="主板 NCT6798D 采样 · ADC "+rail.Input+" × "+rail.Gain.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Add(B+rail.Id,rail.Name,Board,Volt,note);
    }
}
