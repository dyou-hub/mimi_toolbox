$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
& "$PSScriptRoot/build-desktop.ps1"
$source = Join-Path $taskRoot 'dist/Mini_toolbox'
$bundle = Join-Path $taskRoot 'release/Mini_toolbox'
New-Item -ItemType Directory -Path $bundle -Force | Out-Null
foreach ($file in @('Mini_toolbox.exe', 'Mini_toolbox.exe.config', 'MiniToolbox.Domain.dll', 'MiniToolbox.Application.dll', 'MiniToolbox.Infrastructure.dll', 'MiniToolbox.Updates.dll', 'MiniToolbox.UpdateHost.exe', 'update.json')) {
    Copy-Item -LiteralPath (Join-Path $source $file) -Destination $bundle -Force
}
New-Item -ItemType Directory -Path "$bundle/tools", "$bundle/docs", "$bundle/docs/examples" -Force | Out-Null
Copy-Item -LiteralPath "$taskRoot/tools/README.md" -Destination "$bundle/tools" -Force
foreach ($file in @('tool-protocol.md', 'mini-tool.schema.json', 'desktop-architecture.md', 'desktop-user-guide.md', 'performance.md')) {
    Copy-Item -LiteralPath "$taskRoot/docs/$file" -Destination "$bundle/docs" -Force
}
Copy-Item -LiteralPath "$taskRoot/docs/examples/mini-tool.json" -Destination "$bundle/docs/examples" -Force
Copy-Item -LiteralPath "$taskRoot/docs/desktop-user-guide.md" -Destination "$bundle/README.md" -Force
$archive = Join-Path $taskRoot 'release/Mini_toolbox-Windows.zip'
Compress-Archive -LiteralPath $bundle -DestinationPath $archive -Force
$binaryBytes = (Get-ChildItem -LiteralPath $bundle -File | Where-Object Extension -in '.exe','.dll','.config' | Measure-Object Length -Sum).Sum
Write-Host "Release: $archive"
Write-Host "Application binaries: $binaryBytes bytes"
Write-Host "ZIP: $((Get-Item -LiteralPath $archive).Length) bytes"
