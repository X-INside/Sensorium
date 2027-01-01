param([switch]$Preview)
# Synthetic provider frames only. Runs on a machine without PawnIO or a GPU.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$build=if($Preview){'Preview'}else{'Release'}
$dir="$root\bin\$build"
$null=[Reflection.Assembly]::LoadFrom("$dir\lib\LibreHardwareMonitorLib.dll")
$exe=[Reflection.Assembly]::LoadFrom("$dir\Sensorium.exe")
$profileType=$exe.GetType('HardwareProfiles',$true)
$catalogType=$exe.GetType('Catalog',$true)
$ctor=$catalogType.GetConstructor([type[]]@($profileType))
$sampleType=$exe.GetType('Sample',$true)
$probe=$exe.GetType('Probe',$true)
$machine=$probe.GetProperty('Host').GetValue($null)
$machine.board='ExampleBoard'
$machine.bios='123'
$machine.cpu='Example CPU'
$default=[IO.File]::ReadAllText("$root\profiles\hardware.xml")
$out=New-Item -ItemType Directory -Path "$root\bin\Offline\ProfileTests" -Force
function Read-Rules([string]$xml){
    $file=Join-Path $out.FullName 'test.xml'
    [IO.File]::WriteAllText($file,$xml)
    $profileType.GetMethod('Read').Invoke($null,@([string]$file))
}
function New-Model([string]$xml=$default){
    $config=Read-Rules $xml
    $ctor.Invoke(@($config))
}
function New-Frame {[Activator]::CreateInstance($sampleType,$true)}
function Assert-Reading($ok,[string]$msg){if(!$ok){throw $msg}}
$catalog=New-Model
$s=New-Frame
$celsius=[string][char]176+'C'
$s.Put('LHM','AMD','/amdcpu/0/temperature/0','CPU (Tctl/Tdie)','Temperature',$celsius,53.0)
$s.Put('LHM','AMD','/amdcpu/0/power/0','CPU Package','Power','W',95.0)
foreach($i in 0..63){$s.Put('LHM','AMD',"/amdcpu/0/load/$i","Thread $i",'Load','%',[double]$i)}
$s.Put('LHM','Other NCT','/lpc/nct6798d/0/fan/1','Fan 2','Fan','RPM',0)
$s.Put('LHM','Other NCT','/lpc/nct6798d/0/temperature/2','Local Sensor','Temperature',$celsius,41)
$s.Put('LHM','Other NCT','/lpc/nct6798d/0/voltage/0','VIN0','Voltage','V',0.9)
$s.Put('LHM','DIMM','/memory/dimm/7/temperature/0','DIMM','Temperature',$celsius,42)
$s.Put('LHM','DIMM','/memory/dimm/7/temperature/4','Thermal Sensor Critical Low Limit','Temperature',$celsius,12)
$s.Put('LHM','AMD GPU','/gpu-amd/0/temperature/0','GPU Core','Temperature',$celsius,59)
$s.Put('LHM','AMD GPU','/gpu-amd/0/smalldata/0','Used','SmallData','MiB',8192)
$s.Put('LHM','Intel GPU','/gpu-intel/0/load/0','3D','Load','%',21)
$s.Put('LHM','Board','/lpc/it/0/fan/9','Fan 10','Fan','RPM',0)
$s.Put('Storage','Disk 6','disk/6/temp/3','Sensor #3','Temperature',$celsius,27)
$s.Put('LHM','Other CPU','/intelcpu/1/temperature/22','Core 20','Temperature',$celsius,62)
$null=$catalog.Update($s,0)
Assert-Reading ($catalog.Items.Count -eq $s.readings.Count-1) 'Unexpected generic sensor filter'
Assert-Reading (!$catalog.HasCpuProfile -and !$catalog.HasGpuProfile -and !$catalog.HasBoardProfile) 'Unexpected native adapter'
Assert-Reading ($catalog.Get('/amdcpu/0/load/63').Current -eq 63 -and $catalog.Get('/amdcpu/0/load/63').Name -eq 'Thread 63') 'Core count truncated or mislabeled'
Assert-Reading ($catalog.Get('/gpu-amd/0/smalldata/0').Current -eq 8 -and $catalog.Get('/gpu-intel/0/load/0').Current -eq 21) 'Non-NVIDIA GPU or unit'
Assert-Reading ($catalog.Get('/lpc/nct6798d/0/fan/1').Name -eq 'Fan 2' -and $catalog.Get('/lpc/nct6798d/0/temperature/2').Name -eq 'Local Sensor') 'Board name leaked'
Assert-Reading ($catalog.Get('/lpc/it/0/fan/9').Current -eq 0 -and $catalog.Get('disk/6/temp/3').Current -eq 27 -and $catalog.Get('/memory/dimm/7/temperature/0').Current -eq 42) 'Dynamic devices'
Assert-Reading ($catalog.Primary('i7-14700kf/package').Current -eq 53 -and $catalog.Primary('gpu/0/temp').Current -eq 59) 'Wrong primary metric'
$widget=$exe.GetType('WidgetLayout').GetMethod('ForCatalog').Invoke($null,@($catalog))
Assert-Reading ($widget.Items.Count -gt 0 -and @($widget.Items | Where-Object {!$catalog.Get($_.Id)}).Count -eq 0) 'Missing widget defaults'
'PASS AMD CPU 64 load sensors, AMD / Intel GPU, DIMM 8, fan 10, zero RPM, disk 6, no NCT board assumptions'
$rule='<device board="ExampleBoard" bios="123"><channel id="/lpc/nct6798d/0/voltage/0" name="My sensor" unit="V" scale="2" offset="0.1"/><channel id="/lpc/nct6798d/0/fan/1" unit="RPM" hide="true"/></device>'
$edited=$default.Replace('</profiles>',$rule+'</profiles>')
$custom=New-Model $edited
$null=$custom.Update($s,0)
$voltage=$custom.Get('/lpc/nct6798d/0/voltage/0')
Assert-Reading ($voltage.Name -ceq 'My sensor' -and [math]::Abs($voltage.Current-1.9) -lt 1e-9 -and !$custom.Get('/lpc/nct6798d/0/fan/1')) 'Custom mapping'
$machine.bios='124'
$miss=New-Model $edited
$null=$miss.Update($s,0)
Assert-Reading ($miss.Get($voltage.Id).Current -eq 0.9 -and $miss.Get('/lpc/nct6798d/0/fan/1').Current -eq 0) 'Wrong BIOS matched'
$machine.bios='123'
$conflict=New-Model $edited.Replace('</profiles>',$rule+'</profiles>')
$null=$conflict.Update($s,0)
Assert-Reading ($conflict.Get($voltage.Id).Current -eq 0.9) 'Conflicting rules changed value'
$null=$custom.Update((New-Frame),1)
Assert-Reading ($null -eq $voltage.Current -and $voltage.Count -eq 1) 'Missing sample entered statistics'
$null=$custom.Update($s,2)
Assert-Reading ($voltage.Count -eq 2 -and $s.readings[68].value -eq 0.9) 'Repeated calibration or mutated sample'
'PASS matched calibration, hide, independent BIOS mismatch, conflicting rules, null and recovery'
$machine.board='ROG STRIX Z790-A GAMING WIFI S';$machine.bios='2107'
$t=New-Frame
$t.Put('NCT6798D PECI','Board','z790a-s/TCPU','CPU','Temperature',$celsius,35)
$t.Put('LHM cache','Board','cache/nct6798d/volt/0','ADC','Voltage','V',1.1)
$t.Put('Z790 ADC','Board','z790a-s/VCPU','Vcore','Voltage','V',99)
$t.Put('LHM','Board','/lpc/nct6798d/0/fan/0','Fan 1','Fan','RPM',870)
$t.Put('LHM','CPU','/intelcpu/0/temperature/22','Core 21','Temperature',$celsius,71)
$t.Put('NVML','GPU0','gpu/0/fan/3','Fan 4','Fan','RPM',800)
$t.Put('NVML','GPU1','gpu/1/temp','GPU Core','Temperature',$celsius,45)
$t.Put('LHM','GPU1','/gpu-nvidia/1/temperature/0','GPU Core','Temperature',$celsius,46)
$t.Put('LHM','GPU0','/gpu-nvidia/0/temperature/0','GPU Core','Temperature',$celsius,49)
$board=New-Model ($default.Replace('gain="1.11"','gain="1.25"') -replace '<fan index="0" name="[^"]+"','<fan index="0" name="Intake"')
$null=$board.Update($t,0)
Assert-Reading ($board.HasBoardProfile -and !$board.HasCpuProfile -and !$board.HasGpuProfile -and $board.Get('z790a-s/VCPU').Current -eq 1.375 -and $board.Get('/lpc/nct6798d/0/fan/0').Name -eq 'Intake') 'Independent board or ADC override'
Assert-Reading ($board.Get('gpu/0/fan/3').Current -eq 800 -and $board.Get('gpu/1/temp').Current -eq 45 -and $board.Get('/gpu-nvidia/1/temperature/0').Current -eq 46) 'Multi GPU'
Assert-Reading ($board.Get('/intelcpu/0/temperature/22').Name -eq 'Core 21' -and !$board.Primary('i7-14700kf/package')) 'Hard-coded Intel package index'
$disabled=New-Model ($default.Replace('adapter="z790a-s" enabled="true"','adapter="z790a-s" enabled="false"'))
$null=$disabled.Update($t,0)
Assert-Reading (!$disabled.HasBoardProfile -and !$disabled.Get('z790a-s/VCPU') -and $disabled.Get('/lpc/nct6798d/0/fan/0').Name -eq 'Fan 1') 'Disabled profile'
$t.Put('LHM cache','Board','cache/nct6798d/volt/0','ADC','Voltage','V',2)
$null=$board.Update($t,1)
Assert-Reading ($null -eq $board.Get('z790a-s/VCPU').Current) 'Ambiguous ADC'
'PASS custom fan and ADC, independent components, multiple NVIDIA cards, different Intel topology and disabled adapter'
# Older files have no UI section. View text and order cannot affect raw calibration.
$withViews=Read-Rules $default
$legacy=Read-Rules ([regex]::Replace($default,'(?s)<views>.*?</views>',''))
Assert-Reading ($legacy.SamplingFingerprint -eq $withViews.SamplingFingerprint -and $legacy.Fingerprint -ne $withViews.Fingerprint) 'Legacy profile compatibility'
foreach($bad in @($default.Replace('module="board"','module="cpu"'),$default.Replace('id="i7-14700kf/ia"','id="i7-14700kf/package"'),$default.Replace('gain="1.11"','gain="NaN"'),$default.Replace('input="3"','input="0"'),$default.Replace('pCores="8"','pCores="6"'),$default.Replace('index="0"','index="0" register="255"'),$default.Replace('<profiles version','<!DOCTYPE profiles><profiles version'),$edited.Replace('unit="RPM"','unit="RPM" offset="1"'))){
    $rejected=$false
    try{$null=Read-Rules $bad}catch{$rejected=$true}
    Assert-Reading $rejected 'Bad XML accepted'
}
'PASS legacy profiles, view identity, duplicate panels and rows, topology, ADC, numbers, unknown attributes, DTD and RPM offsets'
