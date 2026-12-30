$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$applicationPath = Join-Path $taskRoot 'dist/Mini_toolbox/Mini_toolbox.exe'
if (!(Test-Path -LiteralPath $applicationPath)) { & "$PSScriptRoot/build-desktop.ps1" }
Start-Process -FilePath $applicationPath -WorkingDirectory (Split-Path -Parent $applicationPath)
