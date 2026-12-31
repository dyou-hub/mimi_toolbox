param([string]$Python = '', [switch]$Test)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$toolRoot = Join-Path $taskRoot 'tools/blackshark-cooler'
& "$PSScriptRoot/build-updates.ps1" -Destination "$toolRoot/bin"
& "$PSScriptRoot/write-version-info.ps1" -Descriptor "$toolRoot/update.json" -Destination "$toolRoot/bin/AppVersion.cs" -Title 'BlackSharkCooler'
if (!$Python) { $Python = (Get-Command python -ErrorAction Stop).Source }
$Python = (Resolve-Path -LiteralPath $Python).Path
& $Python -c 'import PySide6; print("PySide6", PySide6.__version__)'
if ($LASTEXITCODE -ne 0) { throw 'Python with PySide6 is required.' }
foreach ($name in @('TemperatureReaderV3.exe', 'LibreHardwareMonitorLib.dll')) {
    if (!(Test-Path -LiteralPath "$toolRoot/bin/sensors/$name")) { throw "Missing sensor resource: $name. See tools/blackshark-cooler/README.md" }
}
@{ python = $Python } | ConvertTo-Json | Set-Content -LiteralPath "$toolRoot/runtime.json" -Encoding UTF8
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler /noconfig /nologo /optimize+ /warn:4 /codepage:65001 /target:winexe "/r:$toolRoot/bin/MiniToolbox.Updates.dll" "/out:$toolRoot/bin/BlackSharkCooler.exe" "/win32icon:$toolRoot/src/assets/app.ico" "/win32manifest:$taskRoot/desktop/app.manifest" /r:System.dll /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll ([IO.Path]::GetFullPath("$toolRoot/Launcher.cs")) ([IO.Path]::GetFullPath("$toolRoot/bin/AppVersion.cs"))
if ($LASTEXITCODE -ne 0) { throw 'BlackShark launcher compilation failed.' }
Copy-Item -LiteralPath "$taskRoot/desktop/Mini_toolbox.exe.config" -Destination "$toolRoot/bin/BlackSharkCooler.exe.config" -Force
Copy-Item -LiteralPath "$toolRoot/update.json" -Destination "$toolRoot/bin/update.json" -Force
if ($Test) {
    & $Python -m unittest discover -s "$toolRoot/src" -p 'test_*.py'
    if ($LASTEXITCODE -ne 0) { throw 'BlackShark tests failed.' }
}
Write-Host "GUI tool: $toolRoot/bin/BlackSharkCooler.exe"
Write-Host "Optional status task: $toolRoot/mini-tool.json"
