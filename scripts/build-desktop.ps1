param([switch]$Test)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Windows .NET Framework 4.8 compiler is required.' }
$output = Join-Path $taskRoot 'dist/Mini_toolbox'
New-Item -ItemType Directory -Path $output -Force | Out-Null
& "$PSScriptRoot/build-updates.ps1" -Destination $output
& "$PSScriptRoot/write-version-info.ps1" -Descriptor "$taskRoot/desktop/update.json" -Destination "$output/AppVersion.cs" -Title 'Mini_toolbox'
function Compile([string[]]$Arguments) {
    $Arguments = @($Arguments | ForEach-Object { if ($_ -match '^[A-Za-z]:') { [IO.Path]::GetFullPath($_) } else { $_ } })
    & $compiler /noconfig /nologo /optimize+ /warn:4 /codepage:65001 /langversion:5 /r:System.dll /r:System.Core.dll @Arguments
    if ($LASTEXITCODE -ne 0) { throw 'Desktop compilation failed.' }
}
$domain = @(Get-ChildItem -LiteralPath "$taskRoot/desktop/Domain" -Filter '*.cs' | ForEach-Object FullName)
$application = @(Get-ChildItem -LiteralPath "$taskRoot/desktop/Application" -Filter '*.cs' | ForEach-Object FullName)
$infrastructure = @(Get-ChildItem -LiteralPath "$taskRoot/desktop/Infrastructure" -Filter '*.cs' | ForEach-Object FullName)
$presentation = @(Get-ChildItem -LiteralPath "$taskRoot/desktop/Presentation" -Filter '*.cs' | ForEach-Object FullName)
$presentation += [IO.Path]::GetFullPath("$output/AppVersion.cs")
Compile (@('/target:library', "/out:$output/MiniToolbox.Domain.dll") + $domain)
Compile (@('/target:library', "/out:$output/MiniToolbox.Application.dll", "/r:$output/MiniToolbox.Domain.dll") + $application)
Compile (@('/target:library', "/out:$output/MiniToolbox.Infrastructure.dll", "/r:$output/MiniToolbox.Domain.dll", "/r:$output/MiniToolbox.Application.dll") + $infrastructure)
Compile (@('/target:winexe', '/platform:anycpu', "/win32icon:$taskRoot/assets/icons/toolbox.ico", "/win32manifest:$taskRoot/desktop/app.manifest", "/out:$output/Mini_toolbox.exe", "/r:$output/MiniToolbox.Domain.dll", "/r:$output/MiniToolbox.Application.dll", "/r:$output/MiniToolbox.Infrastructure.dll", "/r:$output/MiniToolbox.Updates.dll", '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll') + $presentation + "$taskRoot/desktop/Program.cs")
Copy-Item -LiteralPath "$taskRoot/desktop/update.json" -Destination $output -Force
Copy-Item -LiteralPath "$taskRoot/desktop/Mini_toolbox.exe.config" -Destination $output -Force
New-Item -ItemType Directory -Path "$output/tools" -Force | Out-Null
Copy-Item -LiteralPath "$taskRoot/tools/README.md" -Destination "$output/tools" -Force
Copy-Item -LiteralPath "$taskRoot/docs/tool-protocol.md" -Destination "$output/Tool-Specification.md" -Force
Write-Host "Built: $output/Mini_toolbox.exe"
if ($Test) {
    Compile @('/target:exe', '/platform:anycpu', "/out:$output/Fixture.exe", "/r:$output/MiniToolbox.Infrastructure.dll", "$taskRoot/desktop/Tests/Fixture.cs")
    Compile @('/target:exe', '/platform:anycpu', "/out:$output/DesktopTests.exe", "/r:$output/MiniToolbox.Domain.dll", "/r:$output/MiniToolbox.Application.dll", "/r:$output/MiniToolbox.Infrastructure.dll", "$taskRoot/desktop/Tests/Tests.cs")
    & "$output/DesktopTests.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Desktop tests failed.' }
}
