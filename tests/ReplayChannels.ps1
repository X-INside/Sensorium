param([string]$Capture,[switch]$Preview)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(!$Capture) {
    $Capture=Get-ChildItem -LiteralPath "$root\bin\Check" -Directory -Filter 'Channels-*' |
        Sort-Object Name -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if(!$Capture){throw 'Run the Check build with --channels first.'}
$env:PSModulePath="$PSHOME\Modules;"+$env:PSModulePath
$build=if($Preview){'Preview'}else{'Release'}
$null=[Reflection.Assembly]::LoadFrom("$root\bin\$build\lib\LibreHardwareMonitorLib.dll")
$exe=[Reflection.Assembly]::LoadFrom("$root\bin\$build\Sensorium.exe")
$key=$exe.GetType('Probe').GetMethod('LhmKey',[Reflection.BindingFlags]'NonPublic,Static')
$sampleType=$exe.GetType('Sample')
$catalogType=$exe.GetType('Catalog')
$gpu='/gpu-nvidia/0/'
$vram=$gpu+'load/3/GPU Memory'
function Get-NvidiaKey([string]$suffix,[string]$type,[string]$name){
    $key.Invoke($null,@(($gpu+$suffix),$type,$name))
}

# The driver may enumerate more thermal targets, or return no ordinary target.
foreach($count in @(0,1,2,4)){
    $model=[Activator]::CreateInstance($catalogType,$true)
    $s=[Activator]::CreateInstance($sampleType,$true)
    foreach($i in @(2,3)){
        $id=Get-NvidiaKey "temperature/$i" Temperature 'GPU Board'
        $s.Put('LHM','GPU',$id,'GPU Board','Temperature','C',91.0)
    }
    $hot=Get-NvidiaKey ('temperature/'+($count+1)) Temperature 'GPU Hot Spot'
    $mem=Get-NvidiaKey ('temperature/'+($count+2)) Temperature 'GPU Memory Junction'
    $s.Put('LHM','GPU',$hot,'GPU Hot Spot','Temperature','C',63.0)
    $s.Put('LHM','GPU',$mem,'GPU Memory Junction','Temperature','C',54.0)
    $null=$model.Update($s,0)
    if($model.Get($gpu+'temperature/2').Current -ne 63 -or $model.Get($gpu+'temperature/3').Current -ne 54){throw 'GPU thermal routing'}
    $s.Put('LHM','GPU',$hot,'GPU Hot Spot','Temperature','C',99.0)
    $null=$model.Update($s,1)
    if($null -ne $model.Get($hot).Current -or $model.Get($hot).Count -ne 1){throw 'Ambiguous reading entered statistics'}
    $s.readings.RemoveAt($s.readings.Count-1)
    $null=$model.Update($s,2)
    if($model.Get($hot).Current -ne 63 -or $model.Get($hot).Count -ne 2){throw 'Unique reading did not recover'}
}
if((Get-NvidiaKey 'load/3' Load 'GPU Bus') -eq (Get-NvidiaKey 'load/3' Load 'GPU Memory')){throw 'GPU bus and memory collided'}
if((Get-NvidiaKey 'load/7' Load 'GPU Board Power') -ne ($gpu+'load/5/GPU Board Power')){throw 'Board power index moved'}
'PASS dynamic GPU targets, ambiguous samples and recovery'

$model=[Activator]::CreateInstance($catalogType,$true)
$frames=Import-Csv -LiteralPath (Join-Path $Capture 'channels.csv') -Encoding UTF8 | Group-Object frame
$routes=@{}
foreach($row in (Import-Csv -LiteralPath (Join-Path $Capture 'routes.csv') -Encoding UTF8)){
    $routes[$row.frame+'/'+$row.register]=[int]$row.rawByte
}
$checked=0
$peak=0.0
$boardMatches=0
$pchMatches=0
foreach($frame in $frames){
    $s=[Activator]::CreateInstance($sampleType,$true)
    foreach($r in $frame.Group){
        $v=if($r.value -ne ''){[double]$r.value}else{$null}
        $s.Put($r.source,'local',$r.id,$r.label,'',$r.unit,$v)
    }
    $null=$model.Update($s,[double]$frame.Name)
    if($model.Get('z790a-s/TCPU').Current -ne $routes[$frame.Name+'/4F4']){throw 'CPU board temperature routing'}
    if($model.Get('/lpc/nct6798d/0/temperature/2').Current -eq $routes[$frame.Name+'/490']){$boardMatches++}
    if($model.Get('cache/nct6798d/temp/13').Current -eq $routes[$frame.Name+'/401']){$pchMatches++}
    $loads=2..29 | ForEach-Object { $model.Get('/intelcpu/0/load/'+$_).Current }
    if(($loads | Measure-Object -Maximum).Maximum -ne $model.Get('/intelcpu/0/load/1').Current){throw 'Maximum thread load'}
    foreach($r in $frame.Group){
        if(!$r.displayName){continue}
        $m=$model.Get($r.id)
        if(!$m -or $m.Unit -cne $r.displayUnit){throw "Missing channel or unit change: $($r.id)"}
        if($r.id -eq $vram){
            $expected=100.0*$model.Get('gpu/0/used').Current/$model.Get('gpu/0/total').Current
            $peak=[math]::Max($peak,[math]::Abs($expected-[double]$r.value))
            if($m.Source -ne 'NVML' -or $null -eq $m.Current -or [math]::Abs($expected-$m.Current) -gt 1e-8){throw 'VRAM sample mismatch'}
        } elseif(($null -eq $m.Current) -ne ($r.displayValue -eq '') -or [math]::Abs([double]$r.displayValue-[double]$m.Current) -gt 1e-8){
            throw "Unexpected change to $($r.id) in frame $($frame.Name)"
        }
        $checked++
    }
}
if($frames.Count -ne 18 -or $model.Items.Count -ne 170 -or $checked -ne 3060){throw 'Incomplete local audit capture'}
"PASS $checked readings, $($frames.Count) frames, $($model.Items.Count) channels. Peak VRAM correction $([math]::Round($peak,4)) pp."
"Same-frame register matches: board $boardMatches/18, PCH $pchMatches/18."
$out=New-Item -ItemType Directory -Path "$root\bin\Offline" -Force
$model.Items | Select-Object Device,Kind,Name,Source,Id,Unit,Count,Low,High,Average,Note |
    Export-Csv -LiteralPath (Join-Path $out.FullName 'channels.csv') -Encoding UTF8 -NoTypeInformation
$s=[Activator]::CreateInstance($sampleType,$true)
$s.Put('LHM','local',$vram,'GPU Memory','Load','%',99.0)
$null=$model.Update($s,19)
if($null -ne $model.Get($vram).Current){throw 'NVML gap contaminated by another memory source'}
$s.Put('NVML','local','gpu/0/total','Total','SmallData','MiB',0.0)
$s.Put('NVML','local','gpu/0/used','Used','SmallData','MiB',0.0)
$null=$model.Update($s,20)
if($null -ne $model.Get($vram).Current){throw 'Invalid capacity produced a percentage'}
'PASS no substitution on missing or invalid NVML samples'
