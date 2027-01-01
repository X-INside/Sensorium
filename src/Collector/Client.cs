using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Threading;

static class CollectorClient {
    public static bool Installed {
        get{return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Sensorium","Sensorium.Collector.exe"));}
    }
    static void RequestStart(){
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"schtasks.exe"),
            "/Run /TN \"\\"+SensorWire.TaskName+"\""){UseShellExecute=false,CreateNoWindow=true};
        using(var p=Process.Start(info)){
            if(!p.WaitForExit(5000) || p.ExitCode!=0)
                throw new InvalidOperationException("无法启动 Sensorium 采集任务，请检查任务计划程序。");
        }
    }
    public static void Run(LiveEngine engine){
        int failures=0;
        while(!engine.Stopped){
            try{
                using(var pipe=new NamedPipeClientStream(".",SensorWire.Pipe,
                    PipeAccessRights.ReadData|PipeAccessRights.WriteData|PipeAccessRights.Synchronize,
                    PipeOptions.Asynchronous,TokenImpersonationLevel.Identification,HandleInheritability.None)){
                    engine.Interrupt=pipe.Dispose;
                    if(engine.Stopped)return;
                    try{pipe.Connect(250);}
                    catch(TimeoutException){
                        if(engine.Stopped)return;
                        RequestStart();
                        pipe.Connect(6500);
                    }
                    int previous=-1;
                    while(!engine.Stopped){
                        int epoch=engine.Epoch;
                        if(engine.Paused){engine.Wait(Timeout.Infinite);continue;}
                        var timer=Stopwatch.StartNew();
                        pipe.WriteByte(epoch==previous?SensorWire.Read:SensorWire.Resume);
                        previous=epoch;
                        DateTime now;long ms;string[] notes;
                        Sample sample=SensorWire.Receive(pipe,out now,out ms,out notes);
                        failures=0;engine.Connected=true;
                        if(!engine.Stopped && !engine.Paused && epoch==engine.Epoch)
                            engine.Deliver(sample,epoch,now,ms,notes);
                        if(!engine.Stopped && !engine.Paused)engine.Wait((int)Math.Max(50,engine.Interval-timer.ElapsedMilliseconds));
                    }
                }
            }catch(Exception ex){
                if(engine.Stopped)return;
                engine.Connected=false;
                if(++failures>=3)throw new InvalidOperationException("无法连接本机采集器 · "+ex.Message);
                engine.Wait(1000);
            }finally{engine.Interrupt=null;}
        }
    }
}
