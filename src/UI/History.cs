using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

sealed partial class Catalog {
    // Rebuild the current UI's names, links and category definitions from stable
    // channel identifiers. Restoring a snapshot must never count as a new reading.
    public void RestoreMetrics(Dictionary<string,Metric> history,int version){
        if(Items.Count!=0)throw new InvalidOperationException();
        if(version>=2){
            foreach(var m in history.Values){
                names.TryGetValue(m.Id,out m.CustomName);
                known.Add(m.Id,m);Items.Add(m);seen.Add(m.Id);
            }
            if(HasBoardProfile)foreach(int i in config.Fans.Keys){
                var control=Get(M+"control/"+i);
                if(control!=null)control.FanSpeed=Get(M+"fan/"+i);
            }
            return;
        }
        // Original v1 handovers had only type, unit and source, but did carry
        // the IDs reserved for validated providers.
        HasCpuProfile=history.ContainsKey(CTemp);
        HasBoardProfile=history.ContainsKey(BoardCpu);
        HasGpuProfile=history.ContainsKey(GPower);
        foreach(var m in history.Values){
            input.Add(m.Id,new Reading{id=m.Id,unit=m.Unit,device=m.Origin,source=m.Source});
            seen.Add(m.Id);
        }
        Register();
        input.Clear();
        foreach(var m in Items){
            var old=history[m.Id];
            if(m.Kind!=old.Kind || m.Unit!=old.Unit)throw new InvalidDataException("传感器口径已变化");
            m.Current=old.Current;m.Low=old.Low;m.High=old.High;
            m.Average=old.Average;m.Count=old.Count;
            foreach(var point in old.Timeline)m.Timeline.Enqueue(point);
        }
    }
}

partial class Dashboard {
    const int HistoryVersion=2;
    string reloadSummary;
    // Run after the UI has rebound the restored catalog, before acknowledging
    // the old process. Compare with its snapshot, not with the next live sample.
    void VerifyHistory(Dictionary<string,Metric> history){
        int points=0;
        foreach(var old in history.Values){
            var current=catalog.Get(old.Id);
            if(current==null || current.Kind!=old.Kind || current.Unit!=old.Unit ||
               current.Source!=old.Source || current.Origin!=old.Origin ||
               current.Count!=old.Count || current.Current!=old.Current ||
               current.Low!=old.Low || current.High!=old.High || current.Average!=old.Average ||
               !current.Timeline.SequenceEqual(old.Timeline))
                throw new InvalidDataException("未能完整恢复传感器记录 · "+old.Id);
            points+=current.Timeline.Count;
        }
        reloadSummary=String.Format("Verified {0} sensors, {1} frames, {2} chart points. Counts, current, minimum, maximum and mean match.",
            history.Count,frames,points);
    }
    static double? ReadValue(BinaryReader r){
        double v=r.ReadDouble();
        if(Double.IsInfinity(v))throw new InvalidDataException();
        return Double.IsNaN(v)?(double?)null:v;
    }
    static int ReadSize(BinaryReader r,int max){
        int n=r.ReadInt32();
        if(n<0 || n>max)throw new InvalidDataException();
        return n;
    }
    byte[] SaveHistory(){
        using(var bytes=new MemoryStream())
        using(var w=new BinaryWriter(bytes,Encoding.UTF8)){
            w.Write(HistoryVersion);
            w.Write(Stopwatch.GetTimestamp());
            w.Write(ActiveSeconds);
            w.Write(engine.Paused);w.Write(engine.Interval);
            w.Write(frames);w.Write(last.ToBinary());w.Write(lastDuration);
            w.Write(lastNotes.Length);
            foreach(string note in lastNotes)w.Write(note);
            w.Write(catalog.Profiles.SamplingFingerprint);
            w.Write(catalog.HasCpuProfile);w.Write(catalog.HasBoardProfile);w.Write(catalog.HasGpuProfile);
            w.Write(catalog.Items.Count);
            foreach(var m in catalog.Items){
                w.Write(m.Id);w.Write(m.Kind);w.Write(m.Unit);
                w.Write(m.Origin??"");w.Write(m.Source??"");
                w.Write(m.OriginalName);w.Write(m.Device);w.Write(m.Note??"");w.Write(m.Sub??"");
                w.Write(m.Count);
                w.Write(m.Current??Double.NaN);w.Write(m.Low??Double.NaN);
                w.Write(m.High??Double.NaN);w.Write(m.Average??Double.NaN);
                w.Write(m.Timeline.Count);
                foreach(var point in m.Timeline){
                    w.Write(point.Item1);w.Write(point.Item2??Double.NaN);
                }
            }
            return bytes.ToArray();
        }
    }
    void RestoreHistory(byte[] data){
        using(var r=new BinaryReader(new MemoryStream(data,false),Encoding.UTF8)){
            int version=r.ReadInt32();
            if(version!=1 && version!=HistoryVersion)throw new InvalidDataException("不兼容的统计数据版本");
            long sent=r.ReadInt64();
            double elapsed=r.ReadDouble();
            bool paused=r.ReadBoolean();
            int interval=r.ReadInt32();
            if(!(elapsed>=0 && elapsed<1e10) || sent<0 || sent>Stopwatch.GetTimestamp() ||
               (interval!=1000 && interval!=2000 && interval!=5000))throw new InvalidDataException();
            int received=ReadSize(r,Int32.MaxValue);
            DateTime time=DateTime.FromBinary(r.ReadInt64());
            long ms=r.ReadInt64();
            var notes=new string[ReadSize(r,64)];
            for(int i=0;i<notes.Length;i++)notes[i]=r.ReadString();
            var history=new Dictionary<string,Metric>();
            bool cpu=false,board=false,gpu=false;
            if(version>=2){
                if(r.ReadString()!=catalog.Profiles.SamplingFingerprint)throw new InvalidDataException("传感器配置已变化，请重新启动");
                cpu=r.ReadBoolean();board=r.ReadBoolean();gpu=r.ReadBoolean();
            }
            int sensors=ReadSize(r,4096);
            for(int i=0;i<sensors;i++){
                var m=new Metric{Id=r.ReadString(),Kind=r.ReadString(),Unit=r.ReadString(),
                    Origin=r.ReadString(),Source=r.ReadString()};
                if(version>=2){
                    m.OriginalName=r.ReadString();m.Device=r.ReadString();m.Note=r.ReadString();m.Sub=r.ReadString();
                    if(!Catalog.Devices.Contains(m.Device) || !Catalog.Groups.Contains(m.Kind))throw new InvalidDataException();
                }
                m.Count=r.ReadInt64();
                m.Current=ReadValue(r);m.Low=ReadValue(r);m.High=ReadValue(r);m.Average=ReadValue(r);
                if(m.Count<0 || m.Count>received || (m.Count>0)!=m.Low.HasValue ||
                   (m.Count>0)!=m.High.HasValue || (m.Count>0)!=m.Average.HasValue ||
                   (m.Current.HasValue && m.Count==0) || m.Low>m.High)throw new InvalidDataException();
                int points=ReadSize(r,128);
                double previous=0;
                for(int k=0;k<points;k++){
                    double stamp=r.ReadDouble();
                    if(!(stamp>=previous && stamp<=elapsed))throw new InvalidDataException();
                    m.Timeline.Enqueue(Tuple.Create(stamp,ReadValue(r)));
                    previous=stamp;
                }
                if(points>0 && m.Timeline.Last().Item2!=m.Current)throw new InvalidDataException();
                history.Add(m.Id,m);
            }
            if(r.BaseStream.Position!=data.Length)throw new InvalidDataException();
            catalog.HasCpuProfile=cpu;catalog.HasBoardProfile=board;catalog.HasGpuProfile=gpu;
            catalog.RestoreMetrics(history,version);
            frames=received;last=time;lastDuration=ms;lastNotes=notes;
            engine.Interval=interval;engine.Paused=paused;
            active.Reset();
            elapsedBeforeReload=elapsed;
            if(!paused){
                // Use the same monotonic clock across processes. Only a running
                // session ages across a reload, never a paused chart.
                elapsedBeforeReload+=(Stopwatch.GetTimestamp()-sent)/(double)Stopwatch.Frequency;
                active.Start();
            }
            Tool("Rate","time",interval/1000+" 秒");
            if(frames>0)PresentFrame(true);
            if(paused)ShowPause(true);
            VerifyHistory(history);
        }
    }
}
