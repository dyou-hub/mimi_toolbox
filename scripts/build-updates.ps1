param([string]$Destination = '', [switch]$Test)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$output = Join-Path $taskRoot 'dist/updates'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$sources = @(Get-ChildItem -LiteralPath "$taskRoot/shared/Updates" -Filter '*.cs' -Recurse | Where-Object { $_.Name -ne 'UpdateHost.cs' -and $_.FullName -notmatch '[\\/]Tests[\\/]' } | ForEach-Object FullName)
$sources += [IO.Path]::GetFullPath("$taskRoot/desktop/Infrastructure/BoundedJson.cs")
$common = @('/noconfig','/nologo','/optimize+','/warn:4','/codepage:65001','/langversion:5','/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll')
& $compiler @common /define:UPDATES_JSON /target:library "/out:$output/MiniToolbox.Updates.dll" @sources
if ($LASTEXITCODE -ne 0) { throw 'Updates library compilation failed.' }
& $compiler @common /target:winexe "/out:$output/MiniToolbox.UpdateHost.exe" "/r:$output/MiniToolbox.Updates.dll" ([IO.Path]::GetFullPath("$taskRoot/shared/Updates/UpdateHost.cs"))
if ($LASTEXITCODE -ne 0) { throw 'Update host compilation failed.' }
if ($Destination) {
    New-Item -ItemType Directory -Path $Destination -Force | Out-Null
    Copy-Item -LiteralPath "$output/MiniToolbox.Updates.dll", "$output/MiniToolbox.UpdateHost.exe" -Destination $Destination -Force
}
if ($Test) {
    & $compiler @common /target:exe "/out:$output/Updates.Tests.exe" "/r:$output/MiniToolbox.Updates.dll" ([IO.Path]::GetFullPath("$taskRoot/shared/Updates/Tests/Tests.cs"))
    if ($LASTEXITCODE -ne 0) { throw 'Update tests compilation failed.' }
    & "$output/Updates.Tests.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Update tests failed.' }
}
Write-Host "Updates library: $output"
