param([switch]$Test)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
function SourcePath([string]$path) { return [IO.Path]::GetFullPath($path) }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$output = Join-Path $taskRoot 'tools/disk-monitor/bin'
New-Item -ItemType Directory -Path $output -Force | Out-Null
& "$PSScriptRoot/build-updates.ps1" -Destination $output
& "$PSScriptRoot/write-version-info.ps1" -Descriptor "$taskRoot/tools/disk-monitor/update.json" -Destination "$output/AppVersion.cs" -Title 'DiskMonitor'
& $compiler /noconfig /nologo /optimize+ /warn:4 /codepage:65001 /langversion:5 /target:winexe "/win32icon:$taskRoot/assets/icons/disk-monitor.ico" "/r:$output/MiniToolbox.Updates.dll" "/out:$output/DiskMonitor.exe" "/win32manifest:$taskRoot/desktop/app.manifest" /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll (SourcePath "$taskRoot/tools/disk-monitor/SourceHints.cs") (SourcePath "$taskRoot/tools/disk-monitor/MonitorService.cs") (SourcePath "$taskRoot/tools/disk-monitor/Program.cs") (SourcePath "$taskRoot/desktop/Presentation/Theme.cs") (SourcePath "$output/AppVersion.cs")
if ($LASTEXITCODE -ne 0) { throw 'Disk monitor compilation failed.' }
Copy-Item -LiteralPath "$taskRoot/desktop/Mini_toolbox.exe.config" -Destination "$output/DiskMonitor.exe.config" -Force
Copy-Item -LiteralPath "$taskRoot/tools/disk-monitor/update.json" -Destination $output -Force
Write-Host "Built: $output/DiskMonitor.exe"
if ($Test) {
    & $compiler /noconfig /nologo /codepage:65001 /langversion:5 /target:exe "/out:$output/DiskMonitorTests.exe" /r:System.dll /r:System.Core.dll (SourcePath "$taskRoot/tools/disk-monitor/SourceHints.cs") (SourcePath "$taskRoot/tools/disk-monitor/MonitorService.cs") (SourcePath "$taskRoot/tools/disk-monitor/Tests.cs")
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & "$output/DiskMonitorTests.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Disk monitor tests failed.' }
}
