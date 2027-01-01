#if VALIDATE
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

partial class Probe {
    static DateTime boardReadTime;
    public static int AuditTemperatures(){
        var engine=new LiveEngine();
        var catalog=new Catalog();
        int frames=0;
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Temperatures-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv");
        using(var log=new StreamWriter(path,false,Encoding.UTF8)){
            log.AutoFlush=true;
            log.WriteLine("frame,boardTime,publishTime,board,package,ia,cache22,Disk0,Disk0TS2,Disk1,Disk1TS2,Disk2,Disk2TS2");
            engine.Publish=(s,epoch,now,duration,notes)=>{
                catalog.Update(s,++frames);
                Func<string,string> text=id=>{
                    var m=catalog.Get(id);
                    return m==null?"":Convert.ToString(m.Current,CI);
                };
                var old=s.readings.FirstOrDefault(r=>r.id=="cache/nct6798d/temp/22");
                log.WriteLine(String.Join(",",frames.ToString(),
                    boardReadTime==default(DateTime)?"":boardReadTime.ToString("HH:mm:ss.fff",CI),
                    now.ToString("HH:mm:ss.fff",CI),text(Catalog.BoardCpu),text(Catalog.CTemp),text(Catalog.C+"ia"),
                    old==null?"":Convert.ToString(old.value,CI),
                    text("disk/0/temp/0"),text("disk/0/temp/2"),text("disk/1/temp/0"),text("disk/1/temp/2"),
                    text("disk/2/temp/0"),text("disk/2/temp/2")));
                boardReadTime=default(DateTime);
                if(frames>=36)engine.Stop();
            };
            MonitorLoop(engine);
            File.WriteAllLines(Path.ChangeExtension(path,"txt"),catalog.Items.Where(m=>m.Device==Catalog.Disk)
                .Select(m=>m.Id+" "+m.Name).Concat(run.notes),Encoding.UTF8);
        }
        var cpu=catalog.Get(Catalog.BoardCpu);
        return cpu!=null && cpu.Count>0 && frames==36?0:2;
    }
    // Check build only. The caller already holds the same ISA lock as the 0x4F4 read.
    static List<string> auditRoutes;
    static void AuditTemperatureSources(Func<ushort,byte> read,byte cpu) {
        ushort[] select={0x100,0x200,0x300,0x800,0x900,0xA00,0xB00,0x621,0x622,0xC26,0xC27,0xC28,0xC29,0xC2A,0xC2B,0xC00};
        ushort[] actual={0x073,0x075,0x077,0x079,0x07B,0x07D,0x4A0,0x027,0x150,0x670,0x672,0x674,0x676,0x678,0x67A,0x4A2};
        auditRoutes.Add("4F4,fixed,"+cpu);
        auditRoutes.Add("490,fixed,"+read(0x490));
        auditRoutes.Add("401,fixed,"+read(0x401));
        for(int i=0;i<actual.Length;i++)
            auditRoutes.Add(actual[i].ToString("X3")+","+(read(select[i])&31)+","+read(actual[i]));
    }
    static string Field(string s) { return "\""+s.Replace("\"","\"\"")+"\""; }
    public static int AuditChannels() {
        string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Channels-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(dir);
        var catalog=new Catalog();
        int frames=0,duplicates=0,routeFrames=0;
        var engine=new LiveEngine();
        auditRoutes=new List<string>();
        using(var paths=new StreamWriter(Path.Combine(dir,"routes.csv"),false,Encoding.UTF8))
        using(var data=new StreamWriter(Path.Combine(dir,"channels.csv"),false,Encoding.UTF8)){
            paths.WriteLine("frame,register,source,rawByte");
            data.WriteLine("frame,source,id,label,unit,value,displayName,displayUnit,displayValue,displaySource");
            engine.Publish=(s,epoch,now,duration,notes)=>{
                frames++;
                catalog.Update(s,frames);
                duplicates+=s.readings.GroupBy(r=>r.id).Count(g=>g.Count()>1);
                if(auditRoutes.Count>0)routeFrames++;
                foreach(string row in auditRoutes)paths.WriteLine(frames+","+row);
                auditRoutes.Clear();
                foreach(var r in s.readings) {
                    var m=catalog.Get(r.id);
                    data.WriteLine(String.Join(",",frames.ToString(),Field(r.source),Field(r.id),Field(r.label),
                        Field(r.unit),Convert.ToString(r.value,CI),Field(m==null?"":m.Name),
                        Field(m==null?"":m.Unit),m==null?"":Convert.ToString(m.Current,CI),Field(m==null?"":m.Source)));
                }
                paths.Flush();data.Flush();
                if(frames>=18)engine.Stop();
            };
            MonitorLoop(engine);
        }
        string summary=String.Format("admin={0} frames={1} routes={2} duplicateIDs={3} displayed={4}",
            run.admin,frames,routeFrames,duplicates,catalog.Items.Count);
        File.WriteAllLines(Path.Combine(dir,"summary.txt"),new[]{summary}.Concat(run.notes),Encoding.UTF8);
        return frames==18 && routeFrames>0 && duplicates==0 ? 0:2;
    }
}
#endif
