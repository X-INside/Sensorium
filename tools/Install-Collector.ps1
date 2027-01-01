# Run in Windows PowerShell x64. With no arguments this only fingerprints the local build.
param([string]$PackageHash,[string]$UserSid)
$ErrorActionPreference='Stop'
$source=Join-Path (Split-Path -Parent $PSScriptRoot) 'bin\Collector'
$files=@('Sensorium.Collector.exe','Sensorium.Collector.exe.config')+@(
    Get-ChildItem -LiteralPath "$source\lib" -File -Filter *.dll | Sort-Object Name | ForEach-Object {
        if($_.Name -notmatch '^[a-zA-Z0-9_.-]+\.dll$'){throw 'Unexpected library name'}
        'lib\'+$_.Name
    }
)
function Get-CollectorFingerprint([string]$base){
    $lines=foreach($relative in $files){
        $file=Join-Path $base $relative
        $relative+' '+(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
    }
    $sha=[Security.Cryptography.SHA256]::Create()
    try{[BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($lines -join "|")))).Replace('-','')}
    finally{$sha.Dispose()}
}
if(!$PackageHash){Get-CollectorFingerprint $source;return}
$stage=10
try{
    $id=[Security.Principal.WindowsIdentity]::GetCurrent()
    if(![Environment]::Is64BitProcess -or $id.User.Value -ne $UserSid -or
       !([Security.Principal.WindowsPrincipal]::new($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Requires the same administrative user'}
    if($PackageHash -ne (Get-CollectorFingerprint $source)){throw 'Unexpected collector build'}
    $target=Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'Sensorium'
    $taskName='Sensorium Collector '+$UserSid
    $service=New-Object -ComObject Schedule.Service
    $service.Connect()
    $folder=$service.GetFolder('\')
    $stage=11
    if((Test-Path -LiteralPath $target) -or ($folder.GetTasks(1) | Where-Object Name -eq $taskName)){throw 'Existing installation, not overwriting'}
    $stage=12
    # Protected directory and fixed action. The daily UI is not a task action.
    $acl=[Security.AccessControl.DirectorySecurity]::new()
    $acl.SetSecurityDescriptorSddlForm("O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FRFX;;;$UserSid)")
    $null=[IO.Directory]::CreateDirectory($target,$acl)
    $null=[IO.Directory]::CreateDirectory("$target\lib")
    foreach($relative in $files){
        [IO.File]::Copy((Join-Path $source $relative),(Join-Path $target $relative),$false)
    }
    $owner=[Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
    foreach($item in Get-ChildItem -LiteralPath $target -Recurse){
        $security=$item.GetAccessControl()
        $security.SetOwner($owner)
        $item.SetAccessControl($security)
    }
    if($PackageHash -ne (Get-CollectorFingerprint $target)){throw 'Installed files differ from approved build'}
    $stage=13
    $definition=$service.NewTask(0)
    $definition.RegistrationInfo.Description='Sensorium hardware readings for the signed-in user. On demand only.'
    $definition.Principal.UserId=$UserSid
    $definition.Principal.LogonType=3
    $definition.Principal.RunLevel=1
    $definition.Settings.AllowDemandStart=$true
    $definition.Settings.MultipleInstances=2
    $definition.Settings.DisallowStartIfOnBatteries=$false
    $definition.Settings.StopIfGoingOnBatteries=$false
    $definition.Settings.ExecutionTimeLimit='PT0S'
    $action=$definition.Actions.Create(0)
    $action.Path=Join-Path $target 'Sensorium.Collector.exe'
    $action.WorkingDirectory=$target
    $stage=14
    # TASK_CREATE | TASK_DONT_ADD_PRINCIPAL_ACE. User can read/run, not change the action.
    $dacl="O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FRFX;;;$UserSid)"
    $task=$folder.RegisterTaskDefinition($taskName,$definition,18,$UserSid,$null,3,$dacl)
    $stage=15
    if($task.Definition.Actions.Count -ne 1 -or $task.Definition.Actions.Item(1).Path -ne $action.Path -or
       $task.Definition.Triggers.Count -ne 0 -or $task.Definition.Principal.RunLevel -ne 1){throw 'Unexpected registered task'}
    'Collector installed.'
}catch{
    [Console]::Error.WriteLine($_.Exception.Message)
    exit $stage
}
