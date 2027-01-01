# One stamp per release, shared by every build configuration and Git tag.
[CmdletBinding(DefaultParameterSetName='Read')]
param(
    [Parameter(ParameterSetName='Increment')][switch]$Next,
    [Parameter(ParameterSetName='Generate')][string]$Source
)
$ErrorActionPreference='Stop'
$versionFile=Join-Path (Split-Path -Parent $PSScriptRoot) 'VERSION'
$culture=[Globalization.CultureInfo]::InvariantCulture
$pattern='yyyyMMddHHmmss'
$prefix='v1.0.'

function Read-SensoriumStamp([string]$value) {
    if($value -cnotmatch '^v1\.0\.[0-9]{14}$'){throw 'Expected VERSION in v1.0.yyyyMMddHHmmss format.'}
    [datetime]::ParseExact($value.Substring($prefix.Length),$pattern,$culture)
}

if($Next){
    # Hold an exclusive handle while allocating a new second so two publishers
    # cannot both pick the same stamp. A normal build never changes VERSION.
    $stream=[IO.File]::Open($versionFile,'OpenOrCreate','ReadWrite','None')
    try{
        $now=[datetime]::UtcNow.AddHours(8)
        if($stream.Length){
            $reader=[IO.StreamReader]::new($stream,[Text.Encoding]::UTF8,$true,1024,$true)
            try{$last=Read-SensoriumStamp $reader.ReadToEnd().Trim()}finally{$reader.Dispose()}
            if($now -lt $last.AddSeconds(1)){$now=$last.AddSeconds(1)}
        }
        $version=$prefix+$now.ToString($pattern,$culture)
        $bytes=[Text.Encoding]::ASCII.GetBytes($version+"`n")
        $stream.Position=0
        $stream.Write($bytes,0,$bytes.Length)
        $stream.SetLength($bytes.Length)
    }finally{$stream.Dispose()}
    return $version
}

$version=[IO.File]::ReadAllText($versionFile).Trim()
$stamp=Read-SensoriumStamp $version
if(!$Source){return $version}

# Numeric Win32 file-version components are 16-bit. Encode each second
# uniquely as a half-day index and the elapsed seconds in that half-day.
$elapsed=[long]($stamp-[datetime]::new(2020,1,1)).TotalSeconds
$block=[int][math]::Floor($elapsed/43200)
if($block -lt 0 -or $block -gt 65534){throw 'VERSION is outside the supported file version range.'}
$fileVersion='1.0.'+$block+'.'+($elapsed%43200)
$code=@"
// Generated from VERSION. Do not edit.
using System.Reflection;
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("$fileVersion")]
[assembly: AssemblyInformationalVersion("$version")]
internal static class SensoriumVersion {
    public const string Tag="$version";
}
"@
$null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Source))
if(![IO.File]::Exists($Source) -or [IO.File]::ReadAllText($Source) -cne $code){
    [IO.File]::WriteAllText($Source,$code)
}
