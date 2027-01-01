using System;
using System.Reflection;
using LibreHardwareMonitor.Hardware;
partial class Probe {
    // LHM v0.9.6 Nct677X.cs, NCT6798D case. Read only the library's managed cache
    // populated by h.Update(). Do not perform additional I/O or modify controls.
    static readonly string[] nctLabels={
        "PECI_0","CPUTIN","SYSTIN","AUXTIN0","AUXTIN1","AUXTIN2","AUXTIN3","AUXTIN4","TSENSOR",
        "SMBUSMASTER0","SMBUSMASTER1","PECI_1","PCH_CHIP_CPU_MAX_TEMP","PCH_CHIP_TEMP",
        "PCH_CPU_TEMP","PCH_MCH_TEMP","AGENT0_DIMM0","AGENT0_DIMM1","AGENT1_DIMM0","AGENT1_DIMM1",
        "BYTE_TEMP0","BYTE_TEMP1","PECI_0_CAL","PECI_1_CAL","VIRTUAL_TEMP","SPARE_TEMP","SPARE_TEMP2"
    };
    static object ReadCachedBoardValues(IHardware h,Sample sample,string dev) {
        if(run.libVersion!="0.9.6.0") {Note("Board detail requires LHM 0.9.6");return null;}
        var field=h.GetType().GetField("_superIO",BindingFlags.NonPublic|BindingFlags.Instance);
        if(field==null) {Note("SuperIO cache unavailable");return null;}
        object chip=field.GetValue(h);
        if(chip==null)return null;
        foreach(string prop in new[]{"Temperatures","Voltages"}) {
            bool temp=prop=="Temperatures";
            var info=chip.GetType().GetProperty(prop,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
            var cache=info==null?null:info.GetValue(chip,null) as float?[];
            if(cache==null || (temp && cache.Length!=nctLabels.Length)) {Note("Unexpected NCT cache: "+prop);continue;}
            for(int i=0;i<cache.Length;i++) {
                sample.Put("LHM cache",dev,"cache/nct6798d/"+(temp?"temp/":"volt/")+i,
                    temp?nctLabels[i]:"ADC #"+i,temp?"Temperature":"Voltage",temp?"°C":"V",cache[i]);
            }
        }
        return chip;
    }
}
