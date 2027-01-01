$ErrorActionPreference = 'Stop'
$env:PSModulePath = "$PSHOME\Modules;" + $env:PSModulePath
$root = Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression.FileSystem
$vendor = [IO.Directory]::CreateDirectory((Join-Path $root 'vendor')).FullName

function Assert-SensoriumHash([string]$Path, [string]$Hash) {
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Hash) {
        throw "SHA-256 mismatch: $Path. Check the local file before retrying."
    }
}
function Get-SensoriumArchive([string]$Name, [string]$Url, [string]$Hash) {
    $path = Join-Path $vendor $Name
    if (![IO.File]::Exists($path)) {
        $temp = $path + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
        try {
            Write-Host "Downloading $Url"
            $ProgressPreference = 'SilentlyContinue'
            Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $temp -TimeoutSec 120
            Assert-SensoriumHash $temp $Hash
            [IO.File]::Move($temp, $path)
        } finally {
            if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
        }
    }
    Assert-SensoriumHash $path $Hash
    return $path
}

$zip = Get-SensoriumArchive 'LibreHardwareMonitor-0.9.6.zip' 'https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip' '086d9f1b5a99e643edc2cfaaac16051685b551e4c5ac0b32a57c58c0e529c001'
$module = Join-Path $vendor 'IntelMCHBAR.bin'
if (![IO.File]::Exists($module)) {
    $package = Get-SensoriumArchive 'release_0_2_12.zip' 'https://github.com/namazso/PawnIO.Modules/releases/download/0.2.12/release_0_2_12.zip' '09698897ce19b92f1043a2e322cfcf0b1fe823e0b576971b178a65244fb0af9d'
    $modules = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        [IO.Compression.ZipFileExtensions]::ExtractToFile($modules.GetEntry('IntelMCHBAR.bin'), $module, $false)
    } finally { $modules.Dispose() }
}
Assert-SensoriumHash $module '3F82B832D99B4AAC37D2A20FDB7C9BAA2A3BC0488612C9019C9484EB0E8A6EAE'
$lib = (New-Item -ItemType Directory -Path (Join-Path $root 'obj\lib') -Force).FullName
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    foreach ($entry in $archive.Entries) {
        if ($entry.FullName -match '^(BlackSharp.Core|DiskInfoToolkit|HidSharp|LibreHardwareMonitorLib|RAMSPDToolkit-NDD|Microsoft\.Bcl\.[\w.]+|System\.[\w.]+)\.dll$') {
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $lib $entry.Name), $true)
        }
    }
} finally { $archive.Dispose() }
