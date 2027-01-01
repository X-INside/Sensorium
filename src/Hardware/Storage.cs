using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
partial class Probe {
    static readonly List<Disk> disks = new List<Disk>();
    static void ScanDisks() {
        // Resolve letters at discovery, not every second. A missing partition
        // provider must not prevent the physical disk sensors from being read.
        var letters=new Dictionary<int,SortedSet<string>>();
        Guard("磁盘盘符",delegate {
            using(var query=new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage","SELECT DiskNumber, DriveLetter FROM MSFT_Partition"))
            using(var items=query.Get())
                foreach(ManagementObject p in items) {
                    if(p["DriveLetter"]==null || p["DiskNumber"]==null)continue;
                    char c=Char.ToUpperInvariant(Convert.ToChar(p["DriveLetter"]));
                    if(c<'A'||c>'Z')continue;
                    int index=Convert.ToInt32(p["DiskNumber"]);
                    if(!letters.ContainsKey(index))letters[index]=new SortedSet<string>();
                    letters[index].Add(c+":");
                }
        });
        using(var query=new ManagementObjectSearcher("SELECT Index, Model FROM Win32_DiskDrive"))
        using(var items=query.Get())
            foreach(ManagementObject drive in items) {
                int index=Convert.ToInt32(drive["Index"]);
                string volumes=letters.ContainsKey(index)?" ("+String.Join(", ",letters[index])+")":"";
                disks.Add(new Disk(index,"Disk "+index+volumes+" · "+Convert.ToString(drive["Model"]).Trim()));
            }
    }
    class Disk {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint creation,uint attributes,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool DeviceIoControl(SafeFileHandle h,uint code,byte[] input,int n,[Out]byte[] output,int capacity,out int used,IntPtr overlap);
        public int number;
        readonly string device;
        public Disk(int i,string name){number=i;device=name;}
        // IOCTL_STORAGE_QUERY_PROPERTY only. No data read/write rights on the handle.
        byte[] Query(byte[] request) {
            using(var h=CreateFile(@"\\.\PhysicalDrive"+number,0,3,IntPtr.Zero,3,0,IntPtr.Zero)) {
                byte[] b=new byte[4096]; int n=0;
                if(h.IsInvalid || !DeviceIoControl(h,0x2D1400,request,request.Length,b,b.Length,out n,IntPtr.Zero))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                Array.Resize(ref b,n);
                return b;
            }
        }
        public void Read(Sample sample) {
            byte[] b=Query(new byte[12]{52,0,0,0,0,0,0,0,0,0,0,0});
            if(b.Length<24) {Note("Disk "+number+" 未返回完整温度描述");return;}
            int count=BitConverter.ToUInt16(b,12);
            for(int i=0;i<count && (24+i*16+16)<=b.Length;i++) {
                int p=24+i*16;
                int id=BitConverter.ToUInt16(b,p); short temp=BitConverter.ToInt16(b,p+2);
                sample.Put("Storage",device,"disk/"+number+"/temp/"+id,
                    id==0?"Composite":"Sensor #"+id,"Temperature","°C",temp==short.MinValue?null:(double?)temp);
            }
        }
    }
}
