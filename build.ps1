param([switch]$Check,[switch]$Collector,[switch]$NewVersion)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    if ($NewVersion) { Write-Host "New release: $(& .\tools\Version.ps1 -Next)" }
    $config = if ($Collector) { 'Collector' } elseif ($Check) { 'Check' } else { 'Release' }
    $framework = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
    & "$framework\MSBuild.exe" .\Sensorium.csproj /nologo /verbosity:minimal "/p:Configuration=$config" "/p:FrameworkPathOverride=$framework" "/p:TargetFrameworkDirectory=$framework" /p:Platform=x64
    if ($LASTEXITCODE -ne 0) { throw 'Sensorium build failed' }
    $out = Join-Path $PSScriptRoot "bin\$config"
    $exe = Join-Path $out $(if ($Collector) { 'Sensorium.Collector.exe' } else { 'Sensorium.exe' })
    $tag = & .\tools\Version.ps1
    if ((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -cne $tag) { throw "Expected $tag in $exe" }
    $files = @($exe,"$exe.config") + @(Get-ChildItem -LiteralPath "$out\lib" -Filter *.dll | Select-Object -ExpandProperty FullName)
    foreach ($file in $files) {
        $bytes = [IO.File]::ReadAllBytes($file)
        $ascii = [Text.Encoding]::ASCII.GetString($bytes)
        $scan = $ascii + [Text.Encoding]::Unicode.GetString($bytes) + [Text.Encoding]::Unicode.GetString($bytes,1,$bytes.Length-1)
        if ($scan -match 'AIDA64|ReadAida|SensorProbe\.exe' -or ($file -like '*.exe' -and $ascii -match 'MemoryMappedFile')) { throw "Unexpected reference in $file" }
    }
    Write-Output $exe
} finally { Pop-Location }
