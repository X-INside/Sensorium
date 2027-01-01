using System;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Reflection;
using LibreHardwareMonitor.Hardware.Motherboard.Lpc.EC;
using LibreHardwareMonitor.Hardware;

partial class Probe {
    const string ZBoard="ROG STRIX Z790-A GAMING WIFI S";
    const string ZKey="z790a-s/";
    static bool ProfileEnabled {
        get {return run.board==ZBoard && run.manufacturer=="ASUSTeK COMPUTER INC." &&
            run.bios=="2107" && run.libVersion=="0.9.6.0" && run.admin && run.pawnInstalled;}
    }
    // LHM 0.9.6 WindowsEmbeddedControllerIO.Read() switches memory banks.
    // Use only the protected read primitive, never write a register or select a bank.
    sealed class Asus700Reader : WindowsEmbeddedControllerIO {
        public double? ReadVrm() {
            byte bank, value, after;
            if(!ReadByteOp(0xff,out bank) || bank!=0 ||
               !ReadByteOp(0x33,out value) || !ReadByteOp(0xff,out after) || after!=bank)
                return null;
            if(value==0 || value>=127)return null;
            return value;
        }
    }
    class Rail {
        public string key,label;
        public int input;
        public double gain;
        public Rail(string id,string name,int index,double factor) {
            key=id;label=name;input=index;gain=factor;
        }
    }
    // Frozen before the validation capture. ADC channel IDs are zero-based.
    static readonly Rail[] rails={
        new Rail("VCPU","CPU Vcore",0,1.11),new Rail("V33V","+3.3 V",3,2),
        new Rail("VP5V","+5 V",1,5),new Rail("VP12V","+12 V",4,12),
        new Rail("V3VSB","+3.3 V Standby",7,2),new Rail("VBAT","VBAT",8,2),
        new Rail("VVCCSA","VCCSA",13,2),new Rail("VVCCINAUX","VCCIN Aux",14,2),
        new Rail("VVDD","VDD",10,2.22)
    };
    // A constant match only checks the level, not the identity of a physical rail.
    static bool IsCandidateRail(string key) {
        return key=="VP12V" || key=="VBAT" || key=="VVCCSA";
    }
    // LHM 0.9.6 keeps the named Windows mutexes on an internal type.
    static class BoardLocks {
        static readonly Type mt=typeof(Computer).Assembly.GetType("LibreHardwareMonitor.Hardware.Mutexes",true);
        static Func<int,bool> WaitMethod(string name) {
            return (Func<int,bool>)Delegate.CreateDelegate(typeof(Func<int,bool>),mt.GetMethod(name));
        }
        static Action ReleaseMethod(string name) {
            return (Action)Delegate.CreateDelegate(typeof(Action),mt.GetMethod(name));
        }
        public static readonly Func<int,bool> WaitIsa=WaitMethod("WaitIsaBus"),WaitEc=WaitMethod("WaitEc");
        public static readonly Action ReleaseIsa=ReleaseMethod("ReleaseIsaBus"),ReleaseEc=ReleaseMethod("ReleaseEc");
    }
    // This board assigns source 28 to multiple fan monitor registers. The first
    // (0x073) can track a second thermal input. LHM de-duplicates by source, so
    // Temperatures[22] is not necessarily the dedicated 0x4F4 PECI calibration.
    // Use the pinned LHM backend and its own ISA mutex, with no fan/control writes.
    static double? BoardCpuTemperature(object io) {
        if(!ProfileEnabled || io==null ||
           io.GetType().FullName!="LibreHardwareMonitor.Hardware.Motherboard.Lpc.Nct677X" ||
           io.GetType().Assembly!=typeof(Computer).Assembly)return null;
        var read=(Func<ushort,byte>)Delegate.CreateDelegate(typeof(Func<ushort,byte>),io,
            io.GetType().GetMethod("ReadByte",BindingFlags.NonPublic|BindingFlags.Instance));
        if(!BoardLocks.WaitIsa(60))return null;
        try {
            byte value=read(0x4F4);
#if VALIDATE
            boardReadTime=DateTime.Now;
            if(auditRoutes!=null)AuditTemperatureSources(read,value);
#endif
            return value>0 && value<=125 ? (double?)value : null;
        } finally {BoardLocks.ReleaseIsa();}
    }
    static void ReadZ790(Sample s,object superIo) {
        string dev=ZBoard+" / NCT6798D";
        double? boardCpu=null;
        Guard("NCT6798D PECI",()=>boardCpu=BoardCpuTemperature(superIo));
        s.Put("NCT6798D PECI",dev,ZKey+"TCPU","CPU 主板读数","Temperature","°C",boardCpu);
        foreach(var r in rails) {
            var raw=s.readings.FirstOrDefault(x=>x.source=="LHM cache" && x.id=="cache/nct6798d/volt/"+r.input);
            double? voltage=null;
            if(raw!=null && raw.value>0) voltage=Math.Round(raw.value.Value*r.gain,5);
            s.Put("Z790 ADC",dev,ZKey+r.key,r.label,"Voltage","V",voltage);
        }
        double? vrm=null;
        Guard("EC VRM",delegate {
            // WindowsEmbeddedControllerIO waits only 10 ms after opening its module.
            // Reserve that same reentrant mutex before opening. Both acquisitions
            // are paired on this thread, with no ISA mutex held during this wait.
            if(!BoardLocks.WaitEc(120))return;
            try {
                using(var ec=new Asus700Reader()) vrm=ec.ReadVrm();

            } finally {BoardLocks.ReleaseEc();}
        });
        s.Put("ASUS EC",ZBoard+" / EC",ZKey+"TVRM","VRM","Temperature","°C",vrm);
    }
}
