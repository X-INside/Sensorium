param([string]$Path,[switch]$Preview)
# Read only. No UI, collector launch, installation, or hardware access.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$build=if($Preview){'Preview'}else{'Release'}
$base=Join-Path $root "bin\$build"
if(!$Path){$Path=Join-Path $base 'profiles\hardware.xml'}
$pathName=(Resolve-Path -LiteralPath $Path).ProviderPath
$assembly=[Reflection.Assembly]::LoadFrom((Join-Path $base 'Sensorium.exe'))
$reader=$assembly.GetType('HardwareProfiles',$true).GetMethod('Read')
try{$profile=$reader.Invoke($null,@([string]$pathName))}
catch{throw $_.Exception.GetBaseException().Message}
"OK $pathName"
"Enabled: CPU=$($profile.Cpu), board=$($profile.Board), GPU=$($profile.Gpu)"
"Mappings: $($profile.Rails.Count) voltages, $($profile.Fans.Count) fans, $($profile.Inputs.Count) GPU inputs, $($profile.Rules.Count) custom channels"
'Configuration syntax only. Verify hardware matches and physical channel assignments separately.'
