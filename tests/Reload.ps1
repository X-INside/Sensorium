# STA, offline archive, private mutex/pipe, no live sampling or application switch.
$senderScope=if($args -contains '-Sender'){$args[-1]}else{$null}
$previewFlag=if($args -contains '-Preview'){'-Preview'}else{''}
. "$PSScriptRoot\Offline.ps1" @args
function New-TestDashboard { [Activator]::CreateInstance($type,$true) }
function Get-TestField($instance,[string]$field){$type.GetField($field,$bf).GetValue($instance)}
function Invoke-TestRestore($target,[byte[]]$bytes){
    $params=[object[]]::new(1);$params[0]=$bytes
    $type.GetMethod('RestoreHistory',$bf).Invoke($target,$params)
}
function Test-HistoryEqual($left,$right){
    $from=Get-TestField $left 'catalog'
    $to=Get-TestField $right 'catalog'
    if($from.Items.Count -ne $to.Items.Count){throw 'Channel count changed'}
    foreach($m in $from.Items){
        $v=$to.Get($m.Id)
        if(!$v){throw "Missing $($m.Id)"}
        foreach($prop in @('Count','Average','Low','High','Current','Unit','Source','Origin','Name','Kind')){
            if($m.$prop -cne $v.$prop){throw "Mismatch $($m.Id) $prop $($m.$prop) $($v.$prop)"}
        }
        $a=$m.Timeline.ToArray()
        $b=$v.Timeline.ToArray()
        if($a.Length -ne $b.Length){throw "Lost curve $($m.Id)"}
        for($i=0;$i -lt $a.Length;$i++){
            if(!$a[$i].Equals($b[$i])){throw "Curve mismatch $($m.Id) $i"}
        }
    }
    if((Get-TestField $left 'last') -ne (Get-TestField $right 'last') -or
       (Get-TestField $left 'frames') -ne (Get-TestField $right 'frames')){throw 'Frame metadata changed'}
}
function Test-PipeRestore($target,[byte[]]$bytes,[bool]$legacy=$false,[bool]$allowLegacy=$false){
    $scope='Offline.'+[guid]::NewGuid().ToString('N')
    $sessionType=$exe.GetType('Dashboard+DesktopSession',$true)
    $session=$sessionType.GetConstructor($bf,$null,@([string]),$null).Invoke(@($scope))
    $sessionType.GetField('allowLegacy',$bf).SetValue($session,$allowLegacy)
    $worker=[PowerShell]::Create()
    $ready=[Threading.ManualResetEvent]::new($false)
    try{
        $null=$worker.AddScript({
            param($scope,$ready,$transport,$packet,$legacy)
            $ErrorActionPreference='Stop'
            $prefix="Local\Sensorium.$scope."
            $mutex=[Threading.Mutex]::OpenExisting($prefix+'Instance')
            $signal=[Threading.EventWaitHandle]::OpenExisting($prefix+'Reload')
            try{
                if(!$mutex.WaitOne(1000)){throw 'Cannot obtain test mutex'}
                $null=$ready.Set()
                if(!$signal.WaitOne(6000)){throw 'No reload signal'}
                if(!$legacy){
                    $name="Sensorium.Reload.$scope."+([Diagnostics.Process]::GetCurrentProcess().SessionId)
                    $transport.GetMethod('Send').Invoke($null,@($name,$packet))
                }
            }finally{
                $mutex.ReleaseMutex()
                $mutex.Dispose()
                $signal.Dispose()
            }
        }).AddArgument($scope).AddArgument($ready).AddArgument($exe.GetType('ReloadPipe')).AddArgument($bytes).AddArgument($legacy)
        $pending=$worker.BeginInvoke()
        if(!$ready.WaitOne(2500)){throw 'Old UI did not start'}
        try{
            $accepted=$sessionType.GetMethod('TakeOver',$bf).Invoke($session,@($target))
            if($accepted -ne (!$legacy -or $allowLegacy)){throw 'Unexpected result for history handover'}
        }catch{
            $_.Exception.GetBaseException().ToString()
            throw
        }
        $null=$worker.EndInvoke($pending)
    }finally{
        $session.Dispose()
        $worker.Dispose()
        $ready.Dispose()
    }
}
$first=New-TestDashboard
$srcCatalog=Get-TestField $first 'catalog'
$srcEngine=Get-TestField $first 'engine'
$clock=Get-TestField $first 'active'
$clock.Reset()
$srcEngine.Interval=2000
$srcEngine.Paused=$true
$fan=$sample.readings | Where-Object id -eq '/lpc/nct6798d/0/fan/1' | Select-Object -First 1
if(!$fan){throw 'Missing test fan'}
for($i=0;$i -lt 90;$i++){
    $fan.value=if($i -eq 0){9000.0}elseif($i -eq 1){0.0}elseif($i -eq 75 -or $i -eq 89){$null}else{[double](1000+$i)}
    $null=$srcCatalog.Update($sample,[double]($i*2))
}
$type.GetField('frames',$bf).SetValue($first,90)
$type.GetField('last',$bf).SetValue($first,$stamp)
$type.GetField('elapsedBeforeReload',$bf).SetValue($first,178.0)
$save=$type.GetMethod('SaveHistory',$bf)
$bytes=$save.Invoke($first,$null)
$sessionType=$exe.GetType('Dashboard+DesktopSession',$true)
$ctor=$sessionType.GetConstructor($bf,$null,@([string]),$null)
if($senderScope){
    if($senderScope -notmatch '^Offline\.[a-f0-9]{32}$'){throw 'Unexpected test scope'}
    $owner=$ctor.Invoke(@($senderScope))
    try{
        if(!$sessionType.GetMethod('Lock',$bf).Invoke($owner,@(0))){throw 'Test session occupied'}
        $ready=[Threading.EventWaitHandle]::OpenExisting("Local\Sensorium.$senderScope.Ready")
        $null=$ready.Set()
        if(!$sessionType.GetField('reload',$bf).GetValue($owner).WaitOne(8000)){throw 'Missing handover signal'}
        $address=$sessionType.GetField('address',$bf).GetValue($owner)
        $exe.GetType('ReloadPipe').GetMethod('Send').Invoke($null,@($address,$bytes))
    }finally{$owner.Dispose()}
    exit 0
}
$next=New-TestDashboard
$scope='Offline.'+[guid]::NewGuid().ToString('N')
$nextSession=$ctor.Invoke(@($scope))
$ready=[Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::ManualReset,"Local\Sensorium.$scope.Ready")
try{
    $arguments='-NoProfile -STA -ExecutionPolicy Bypass -File "{0}" {1} -Sender {2}' -f $PSCommandPath,$previewFlag,$scope
    $sender=Start-Process -FilePath "$PSHOME\powershell.exe" -WindowStyle Hidden -ArgumentList $arguments -PassThru
    if(!$ready.WaitOne(18000)){throw 'Test sender failed to initialize'}
    if(!$sessionType.GetMethod('TakeOver',$bf).Invoke($nextSession,@($next))){throw 'Second process could not take over'}
    if(!$sender.WaitForExit(5000) -or $sender.ExitCode -ne 0){throw 'Source process did not acknowledge cleanly'}
}finally{$nextSession.Dispose();$ready.Dispose()}
Test-HistoryEqual $first $next
$summary=Get-TestField $next 'reloadSummary'
if($summary -notmatch 'Verified 170 sensors, 90 frames, 5270 chart points'){throw "Unexpected handover summary: $summary"}
$newEngine=Get-TestField $next 'engine'
$newCat=Get-TestField $next 'catalog'
$m=$newCat.Get($fan.id)
if(!$newEngine.Paused -or (Get-TestField $next 'active').IsRunning -or $newEngine.Interval -ne 2000 -or
    $m.Low -ne 0 -or $m.High -ne 9000 -or $m.Count -ne 88 -or $m.Timeline.Count -ne 31 -or $null -ne $m.Current){
    throw 'Missing values, old extrema, interval or paused clock lost'
}
"PASS cross-process handoff, $($srcCatalog.Items.Count) channels, 90 frames, exact points, counts, extrema and averages, null, 0 RPM and paused clock"
$type.GetMethod('TogglePause',$bf).Invoke($next,$null)
$mean=$m.Average
$fan.value=1100.0
$type.GetField('elapsedBeforeReload',$bf).SetValue($next,180.0)
$type.GetMethod('Receive',$bf).Invoke($next,@($sample,$stamp.AddSeconds(2),[long]22,[string[]]@()))
if($m.Count -ne 89 -or $m.Average -ne ($mean+(1100-$mean)/89) -or $m.Timeline.Peek().Item1 -lt 120 -or
    $m.Timeline.ToArray()[-1].Item1 -lt 180){throw 'Post-handoff clock, mean, or count failed'}
$running=New-TestDashboard
Test-PipeRestore $running ($save.Invoke($next,$null))
Test-HistoryEqual $next $running
if(!(Get-TestField $running 'active').IsRunning){throw 'Running session incorrectly paused'}
$type.GetMethod('ResetStats',$bf).Invoke($running,$null)
$reset=New-TestDashboard
Invoke-TestRestore $reset ($save.Invoke($running,$null))
Test-HistoryEqual $running $reset
if((Get-TestField $reset 'catalog').Get($fan.id).Count -ne 1){throw 'Reset undone'}
$clean=New-TestDashboard
Test-PipeRestore $clean $bytes $true
Test-PipeRestore $clean $bytes $true $true
'PASS ordinary reload rejects an empty handover, legacy 2.0 requires explicit opt-in'
if((Get-TestField $clean 'catalog').Items.Count -ne 0){throw 'Legacy session resurrected old data'}
foreach($bad in @([byte[]]@(1,0),[byte[]]@(9,0,0,0),[byte[]]$bytes[0..($bytes.Length-2)])){
    $rejected=$false
    try{Invoke-TestRestore $clean $bad}catch{$rejected=$true}
    if(!$rejected -or (Get-TestField $clean 'catalog').Items.Count -ne 0){throw 'Invalid snapshot applied'}
}
'PASS resumed mean, sliding 60 seconds, running reload, reset, legacy update, truncated and incompatible data'
$sourceMap=$type.GetMethod('VerifyHistory',$bf).GetParameters()[0].ParameterType
$original=[Activator]::CreateInstance($sourceMap)
foreach($metric in $srcCatalog.Items){$original.Add($metric.Id,$metric)}
$changed=New-TestDashboard
Invoke-TestRestore $changed $bytes
$copy=(Get-TestField $changed 'catalog').Get($fan.id)
foreach($field in @('Count','Low','High','Average','Timeline')){
    if($field -eq 'Timeline'){$null=$copy.Timeline.Dequeue()}else{$copy.$field=$copy.$field+1}
    $rejected=$false
    try{$type.GetMethod('VerifyHistory',$bf).Invoke($changed,@($original))}catch{
        if($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]){throw}
        $rejected=$true
    }
    if(!$rejected){throw "Handover accepted changed $field"}
    if($field -ne 'Timeline'){$copy.$field=$srcCatalog.Get($fan.id).$field}
}
'PASS rejects altered sample count, extrema, mean and missing curve points before acknowledgement'
