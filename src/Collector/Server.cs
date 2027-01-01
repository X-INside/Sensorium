using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

[assembly: AssemblyTitle("Sensorium Collector")]
[assembly: AssemblyProduct("Sensorium")]

sealed class Collector : IDisposable {
    readonly string address;
    Collector(string address){this.address=address;}
    NamedPipeServerStream pipe;
    readonly LiveEngine engine=new LiveEngine();
    readonly Stopwatch last=new Stopwatch();

    static int Main(string[] args){
        try{
            if(args.Length!=0)return 2;
            Probe.Identify();
            if(!Probe.Host.admin)return 3;
            using(var server=new Collector(SensorWire.Pipe))server.Run();
            return 0;
        }catch(Exception){return 1;}
    }
    void Run(){
        if(!Connect(15000))return;
        engine.Publish=(sample,epoch,now,ms,notes)=>{
            try{SensorWire.Send(pipe,sample,now,ms,notes);}
            catch(IOException){Disconnect();}
        };
        engine.NextRequest=()=>{
            if(!ReadRequest() && !Connect(6000))return false;
            int delay=900-(int)Math.Min(900L,last.ElapsedMilliseconds);
            if(delay>0)Thread.Sleep(delay);
            last.Restart();
            return true;
        };
        last.Start();
        Probe.MonitorLoop(engine);
    }
    bool Connect(int timeout){
        Disconnect();
        var acl=new PipeSecurity();
        acl.SetAccessRuleProtection(true,false);
        acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),
            PipeAccessRights.FullControl,AccessControlType.Deny));
        acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(SensorWire.User),
            PipeAccessRights.ReadWrite|PipeAccessRights.Synchronize,AccessControlType.Allow));
        pipe=new NamedPipeServerStream(address,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,1024,65536,acl);
        var pending=pipe.BeginWaitForConnection(null,null);
        using(var ready=pending.AsyncWaitHandle){
            if(!ready.WaitOne(timeout))return false;
            pipe.EndWaitForConnection(pending);
        }
        return ReadRequest();
    }
    bool ReadRequest(){
        if(pipe==null)return false;
        try{
            int request=pipe.ReadByte();
            if(request==SensorWire.Resume)engine.Epoch++;
            return request==SensorWire.Read || request==SensorWire.Resume;
        }catch(IOException){return false;}
    }
    void Disconnect(){if(pipe!=null){pipe.Dispose();pipe=null;}}
    public void Dispose(){Disconnect();}
}
