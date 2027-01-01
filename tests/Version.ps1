# Check release numbering without updating the working tree or starting Sensorium.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$test=Join-Path $root ('bin\Offline\Version-'+[guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory((Join-Path $test 'tools'))
$script=Join-Path $test 'tools\Version.ps1'
Copy-Item -LiteralPath (Join-Path $root 'tools\Version.ps1') -Destination $script
$file=Join-Path $test 'VERSION'
$source=Join-Path $test 'obj\Version.g.cs'
$a=& $script -Next
$b=& $script -Next
if($a -cnotmatch '^v1\.0\.[0-9]{14}$' -or $b -cle $a -or (& $script) -cne $b){throw 'Duplicate or unstable version'}
& $script -Source $source
$hash=(Get-FileHash -LiteralPath $source).Hash
& $script -Source $source
if((Get-FileHash -LiteralPath $source).Hash -ne $hash -or (& $script) -cne $b){throw 'Rebuilding changed the release'}
$previous=$null
foreach($stamp in '20271231115959','20271231120000','20271231235959','20280101000000'){
    [IO.File]::WriteAllText($file,'v1.0.'+$stamp)
    & $script -Source $source
    $text=[IO.File]::ReadAllText($source)
    if(!$text.Contains('AssemblyInformationalVersion("v1.0.'+$stamp+'")') -or $text -notmatch 'AssemblyFileVersion\("([0-9.]+)"\)'){throw 'Missing public or numeric version'}
    $numeric=[version]$Matches[1]
    if($previous -and $numeric -le $previous){throw 'Non-increasing Windows file version'}
    $previous=$numeric
}
foreach($invalid in 'v2.4.2','v1.0.20270229123456','v1.0.202705020300','v1.0.20270502240000'){
    [IO.File]::WriteAllText($file,$invalid)
    $rejected=$false
    try{& $script -Source $source}catch{$rejected=$true}
    if(!$rejected){throw "Invalid release accepted: $invalid"}
}
'PASS consecutive stamps, repeat builds, noon and year rollover, invalid dates and formats'
