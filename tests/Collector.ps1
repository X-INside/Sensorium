# Local protocol test. No elevation, task registration or hardware sampling.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$exe=[Reflection.Assembly]::LoadFrom("$root\bin\Collector\Sensorium.Collector.exe")
$wire=$exe.GetType('SensorWire',$true)
$name='Sensorium.Test.'+[guid]::NewGuid().ToString('N')
$bf=[Reflection.BindingFlags]'Instance,NonPublic'
$server=$exe.GetType('Collector').GetConstructor($bf,$null,@([string]),$null).Invoke(@($name))
$s=[Activator]::CreateInstance($exe.GetType('Sample'),$true)
$s.Put('Test','Board','fan','fan','Fan','RPM',0.0)
$s.Put('Test','Board','v','v','Voltage','V',$null)
for($i=0;$i -lt 1000;$i++){$s.Put('Test','Board',"$i",'t','Temperature','C',45.25)}
$job=[PowerShell]::Create()
try{
    $null=$job.AddScript({
        param($server,$s,$wire,$bf)
        $ErrorActionPreference='Stop'
        $t=$server.GetType()
        if(!$t.GetMethod('Connect',$bf).Invoke($server,@(5000))){throw 'Connection refused'}
        $p=$t.GetField('pipe',$bf).GetValue($server)
        $wire.GetMethod('Send').Invoke($null,@($p,$s,[DateTime]::Now,[long]120,[string[]]@('sample')))
        if(!$t.GetMethod('ReadRequest',$bf).Invoke($server,$null)){throw 'Resume refused'}
        if($t.GetMethod('ReadRequest',$bf).Invoke($server,$null)){throw 'Unknown byte accepted'}
    }).AddArgument($server).AddArgument($s).AddArgument($wire).AddArgument($bf)
    $pending=$job.BeginInvoke()
    $client=[IO.Pipes.NamedPipeClientStream]::new('.',$name,[IO.Pipes.PipeAccessRights]'ReadData, WriteData, Synchronize',
        [IO.Pipes.PipeOptions]::Asynchronous,[Security.Principal.TokenImpersonationLevel]::Identification,[IO.HandleInheritability]::None)
    try{$client.Connect(3500)}catch{
        $job.Streams.Error
        $server.GetType().GetField('pipe',$bf).GetValue($server)
        $null=$job.EndInvoke($pending)
        throw
    }
    $client.WriteByte(1)
    $a=[object[]]@($client,$null,$null,$null)
    $sample=$wire.GetMethod('Receive').Invoke($null,$a)
    $client.WriteByte(2)
    $client.WriteByte(99)
    $null=$job.EndInvoke($pending)
    if($sample.readings.Count -ne 1002 -or $null -eq $sample.readings[0].value -or $sample.readings[0].value -ne 0 -or
       $null -ne $sample.readings[1].value -or $sample.readings[1001].value -ne 45.25 -or $a[2] -ne 120 -or $a[3][0] -ne 'sample'){throw 'Unexpected wire format'}
    'PASS isolated collector pipe, 1002 readings, zero, missing value, metadata, resume and invalid request'
}finally{
    if($client){$client.Dispose()}
    $server.Dispose()
    $job.Dispose()
}
