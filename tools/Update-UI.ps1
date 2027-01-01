# Publish a compatible UI build locally, without running any elevated code.
param([switch]$NextLaunch,[switch]$NewVersion)
$ErrorActionPreference='Stop'
if(([Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){
    throw 'Run the UI update from a non-elevated PowerShell.'
}
$root=Split-Path -Parent $PSScriptRoot
$dir=Join-Path $root 'bin\Release'
$exe=Join-Path $dir 'Sensorium.exe'
$stage=Join-Path $root 'bin\Preview'
$old=Get-Item -LiteralPath $exe
$legacy=$old.VersionInfo.FileMajorPart -eq 2 -and $old.VersionInfo.FileMinorPart -eq 0
$stamped=$old.VersionInfo.FileMajorPart -eq 1 -and $old.VersionInfo.FileMinorPart -eq 0 -and $old.VersionInfo.ProductVersion -cmatch '^v1\.0\.[0-9]{14}$'
if(!$stamped -and $old.VersionInfo.FileMajorPart -lt 2){throw 'Upgrade the old elevated app to 2.0 first.'}
$tag=& "$PSScriptRoot\Version.ps1" -Next:$NewVersion
$framework="$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
& "$framework\MSBuild.exe" "$root\Sensorium.csproj" /nologo /verbosity:minimal /p:Configuration=Preview "/p:FrameworkPathOverride=$framework" "/p:TargetFrameworkDirectory=$framework" /p:Platform=x64
if($LASTEXITCODE -ne 0){throw 'Build failed'}
$package=Join-Path $stage 'Sensorium.exe'
if((Get-Item -LiteralPath $package).VersionInfo.ProductVersion -cne $tag){throw "Expected $tag in UI build"}
$hash=(Get-FileHash -LiteralPath $package).Hash
# Only seed the data file once. User edits are never overwritten by a UI update.
$profiles=Join-Path $dir 'profiles'
$rules=Join-Path $profiles 'hardware.xml'
if(!(Test-Path -LiteralPath $rules)){
    $null=[IO.Directory]::CreateDirectory($profiles)
    [IO.File]::Copy((Join-Path $root 'profiles\hardware.xml'),$rules,$false)
}
foreach($file in @('Sensorium.exe.config')+@(Get-ChildItem -LiteralPath "$stage\lib" -File -Filter *.dll | ForEach-Object {'lib\'+$_.Name})){
    if((Get-FileHash -LiteralPath (Join-Path $stage $file)).Hash -ne (Get-FileHash -LiteralPath (Join-Path $dir $file)).Hash){
        throw "Dependencies changed, full deployment needed: $file"
    }
}
$active=@(Get-Process -Name Sensorium -ErrorAction SilentlyContinue | Where-Object Path -eq $exe)
if($active.Count -gt 1){throw 'More than one UI running'}
$previousVersion=if($stamped){$old.VersionInfo.ProductVersion}else{$old.VersionInfo.FileVersion}
$backup='Sensorium-'+$previousVersion+'-'+(Get-Date -Format yyyyMMddHHmmssfff)+'.exe.bak'
$previous=Join-Path $dir $backup
Rename-Item -LiteralPath $exe -NewName $backup
try{
    [IO.File]::Copy($package,$exe,$false)
    if((Get-FileHash -LiteralPath $exe).Hash -ne $hash){throw 'UI build changed during deployment'}
    if($NextLaunch){
        'Installed for next launch. Current session left running.'
    }elseif($active.Count -eq 1){
        # Capture the handover summary in memory. No readings or curves are logged.
        $arguments=if($legacy){'--reload --legacy-2.0'}else{'--reload'}
        $start=[Diagnostics.ProcessStartInfo]::new($exe,$arguments)
        $start.WorkingDirectory=$dir
        $start.UseShellExecute=$false
        $start.RedirectStandardOutput=$true
        $ui=[Diagnostics.Process]::Start($start)
        $summary=$ui.StandardOutput.ReadLineAsync()
        for($i=0;$i -lt 55 -and !$ui.HasExited -and !$active[0].HasExited;$i++){Start-Sleep -Milliseconds 250}
        if($ui.HasExited -and $ui.ExitCode -eq 5){throw 'History transfer failed. No fresh session started.'}
        if($ui.HasExited -or !$active[0].HasExited){throw 'Update deferred. Check for unsaved edits in Sensorium.'}
        Start-Sleep -Milliseconds 1200
        if($ui.HasExited -or !$ui.Responding){throw 'New UI failed to start'}
        "UI $($active[0].Id) -> $($ui.Id)"
        if($summary.Wait(4000) -and $summary.Result -like 'Verified *'){$summary.Result}
        elseif(!$legacy){
            # The process has already taken ownership. Do not roll the executable
            # back under a running UI just because its stdout became unavailable.
            Write-Warning 'The UI is running but the history summary was not received. Check the session.'
            return
        }
    }
    "Sensorium $tag ready. Backup $backup"
}catch{
    if(Test-Path -LiteralPath $exe){Rename-Item -LiteralPath $exe -NewName ($backup+'.pending')}
    Rename-Item -LiteralPath $previous -NewName 'Sensorium.exe'
    throw
}
