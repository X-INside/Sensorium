using System;
using System.Threading;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

sealed class LiveEngine {
    public volatile int Interval=1000;
    public volatile bool Stopped=false,Paused=false;
    public volatile int Epoch;
    readonly AutoResetEvent changed=new AutoResetEvent(false);
    public Action<Sample,int,DateTime,long,string[]> Publish;
    public void Deliver(Sample sample,int epoch,DateTime time,long ms,string[] notes){
#if !COLLECTOR
        sample.Prepared=new SensorFrame(sample,Profiles,Probe.Host);
#endif
        Publish(sample,epoch,time,ms,notes);
    }
#if COLLECTOR
    public Func<bool> NextRequest;
    public void Wait(int ms){changed.WaitOne(ms);}
#else
    public volatile HardwareProfiles Profiles=HardwareProfiles.Current;
    public volatile bool Connected;
    public volatile Action Interrupt;
    public Action<string> Failed;
    public Action Closed;
    public void Start() {
        var worker=new Thread(()=>{
            try {
                if(!Probe.Host.admin && CollectorClient.Installed)CollectorClient.Run(this);
                else Probe.MonitorLoop(this);
            }
            catch(Exception e){ if(!Stopped)Failed(e.GetBaseException().Message); }
            finally { Closed(); }
        }){Name="Sensorium sampler",IsBackground=true};
        worker.Start();
    }
    public void Wait(int ms){changed.WaitOne(ms);}
    public void Pause(bool on){Paused=on;Epoch++;changed.Set();}
    public void Stop(){Stopped=true;changed.Set();var cancel=Interrupt;if(cancel!=null)cancel();}
    public void Rate(int seconds){Interval=seconds*1000;changed.Set();}
#endif
}

#if !COLLECTOR
sealed class Metric {
    public string Id,OriginalName,CustomName,Device,Kind,Source,Origin,Unit,Note,Sub;
    public Metric FanSpeed;
    public string DefaultName {
        get { return FanSpeed!=null && FanSpeed.CustomName!=null ? FanSpeed.Name+" 占空比" : OriginalName; }
    }
    public string Name { get { return CustomName??DefaultName; } }
    public string NameInfo { get { return Name==OriginalName?Name:Name+"  ·  "+OriginalName; } }
    public double? Current,Low,High,Average;
    public long Count;
    public readonly Queue<Tuple<double,double?>> Timeline=new Queue<Tuple<double,double?>>();
    public void Reset(){
        Current=Low=High=Average=null;Count=0;Timeline.Clear();
    }
    public void Update(double? value,double stamp) {
        Current=value;
        if(value.HasValue) {
            Count++;
            Low=Low.HasValue?Math.Min(Low.Value,value.Value):value;
            High=High.HasValue?Math.Max(High.Value,value.Value):value;
            Average=Average.HasValue?Average+(value-Average)/Count:value;
        }
        while(Timeline.Count>0 && (stamp-Timeline.Peek().Item1>60 || Timeline.Count>=128))Timeline.Dequeue();
        Timeline.Enqueue(Tuple.Create(stamp,value));
    }
    public string Text(double? v,bool unit=true) {
        if(!v.HasValue)return "—";
        string format=Unit=="V"||Unit=="A"?"0.000":Unit=="RPM"||Unit=="MHz"?"#,0":
            Unit=="W"||Unit=="GB"?"0.00":"0.0";
        return v.Value.ToString(format,ProbeFormat)+(unit?" "+Unit:"");
    }
    static readonly System.Globalization.CultureInfo ProbeFormat=System.Globalization.CultureInfo.InvariantCulture;
    public bool Contains(string q) {
        return (Name+" "+OriginalName+" "+Device+" "+Origin+" "+Kind+" "+Id+" "+Source+" "+Sub+" "+Note).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0;
    }
}
#endif
