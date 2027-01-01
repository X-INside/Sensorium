using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;

// Both processes ship this small data format. Only the UI reads frames.
// The collector accepts exactly one byte per request, never a path or a command.
static class SensorWire {
    public const byte Read=1, Resume=2;
    const int Magic=0x31524E53, MaxFrame=1024*1024;
    public static readonly string User=WindowsIdentity.GetCurrent().User.Value;
    public static readonly string Pipe="Sensorium.Samples.1."+User+"."+Process.GetCurrentProcess().SessionId;
    public static readonly string TaskName="Sensorium Collector "+User;
    public static void Send(Stream output,Sample sample,DateTime time,long duration,string[] notes){
        using(var buffer=new MemoryStream())
        using(var w=new BinaryWriter(buffer,Encoding.UTF8)){
            w.Write(Magic);w.Write(0);
            w.Write(time.ToBinary());w.Write(duration);
            w.Write(notes.Length);
            foreach(string note in notes)w.Write(note);
            w.Write(sample.readings.Count);
            foreach(Reading r in sample.readings){
                w.Write(r.source??"");w.Write(r.device??"");w.Write(r.id??"");
                w.Write(r.label??"");w.Write(r.type??"");w.Write(r.unit??"");
                w.Write(r.value.HasValue);
                if(r.value.HasValue)w.Write(r.value.Value);
            }
            int length=checked((int)buffer.Length);
            if(length>MaxFrame)throw new InvalidDataException();
            buffer.Position=4;w.Write(length-8);
            output.Write(buffer.GetBuffer(),0,length);
        }
    }
    static int Count(BinaryReader r,int limit){
        int n=r.ReadInt32();
        if(n<0 || n>limit)throw new InvalidDataException();
        return n;
    }
    public static Sample Receive(Stream input,out DateTime time,out long duration,out string[] notes){
        using(var header=new BinaryReader(input,Encoding.UTF8,true)){
            if(header.ReadInt32()!=Magic)throw new InvalidDataException("采集协议不兼容");
            int length=Count(header,MaxFrame-8);
            byte[] data=header.ReadBytes(length);
            if(data.Length!=length)throw new EndOfStreamException();
            using(var r=new BinaryReader(new MemoryStream(data,false),Encoding.UTF8)){
                time=DateTime.FromBinary(r.ReadInt64());duration=r.ReadInt64();
                notes=new string[Count(r,64)];
                for(int i=0;i<notes.Length;i++)notes[i]=r.ReadString();
                var sample=new Sample();
                int count=Count(r,4096);
                for(int i=0;i<count;i++){
                    var item=new Reading{source=r.ReadString(),device=r.ReadString(),id=r.ReadString(),
                        label=r.ReadString(),type=r.ReadString(),unit=r.ReadString()};
                    if(r.ReadBoolean()){
                        double v=r.ReadDouble();
                        if(!Double.IsNaN(v) && !Double.IsInfinity(v))item.value=v;
                    }
                    sample.readings.Add(item);
                }
                if(r.BaseStream.Position!=length)throw new InvalidDataException();
                return sample;
            }
        }
    }
}
