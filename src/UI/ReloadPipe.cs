using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading.Tasks;

// A new UI listens only during --reload. The old UI remains the session owner
// until the new one has decoded and applied a complete, bounded snapshot.
static class ReloadPipe {
    const int MaxBytes=4*1024*1024, Timeout=4000;
    const byte Accepted=1;
    public static NamedPipeServerStream Listen(string name){
        var acl=new PipeSecurity();
        acl.SetAccessRuleProtection(true,false);
        acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),
            PipeAccessRights.FullControl,AccessControlType.Deny));
        acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(SensorWire.User),
            PipeAccessRights.ReadWrite|PipeAccessRights.Synchronize,AccessControlType.Allow));
        return new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,65536,1024,acl);
    }
    static void Finish(Task io,Stopwatch clock){
        if(!io.Wait((int)Math.Max(0L,Timeout-clock.ElapsedMilliseconds)))throw new TimeoutException();
    }
    static void Write(Stream stream,byte[] bytes,Stopwatch clock){
        Finish(stream.WriteAsync(bytes,0,bytes.Length),clock);
    }
    static byte[] Read(Stream stream,int size,Stopwatch clock){
        if(size<1 || size>MaxBytes)throw new InvalidDataException();
        var data=new byte[size];
        for(int offset=0;offset<size;){
            var io=stream.ReadAsync(data,offset,size-offset);
            Finish(io,clock);
            int n=io.Result;
            if(n<=0)throw new EndOfStreamException();
            offset+=n;
        }
        return data;
    }
    public static void Send(string name,byte[] bytes){
        using(var pipe=new NamedPipeClientStream(".",name,
            PipeAccessRights.ReadData|PipeAccessRights.WriteData|PipeAccessRights.Synchronize,
            PipeOptions.Asynchronous,TokenImpersonationLevel.Identification,HandleInheritability.None)){
            pipe.Connect(500);
            var clock=Stopwatch.StartNew();
            Write(pipe,BitConverter.GetBytes(bytes.Length),clock);
            Write(pipe,bytes,clock);
            if(Read(pipe,1,clock)[0]!=Accepted)throw new InvalidDataException();
        }
    }
    public static void Receive(NamedPipeServerStream pipe,Action<byte[]> restore){
        var clock=Stopwatch.StartNew();
        int length=BitConverter.ToInt32(Read(pipe,4,clock),0);
        restore(Read(pipe,length,clock));
        Write(pipe,new[]{Accepted},clock);
    }
}
