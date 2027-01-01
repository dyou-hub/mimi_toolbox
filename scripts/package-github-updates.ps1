param([string]$Tag = 'v0.2.0', [switch]$SkipBuild, [ValidateSet('all','mini-toolbox','neardesk','disk-monitor','blackshark-cooler','diary')][string]$AppId = 'all')
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
if ($AppId -eq 'diary') {
    if ($Tag -notmatch '^diary-v[0-9]+\.[0-9]+\.[0-9]+$') { throw 'Use diary-vMAJOR.MINOR.PATCH.' }
} elseif ($Tag -notmatch '^v[0-9]+\.[0-9]+\.[0-9]+$') { throw 'Use a stable vMAJOR.MINOR.PATCH release tag.' }
if (!$SkipBuild) {
    if ($AppId -eq 'diary') { & "$PSScriptRoot/build-diary.ps1" }
    if ($AppId -in 'all','mini-toolbox') { & "$PSScriptRoot/build-desktop.ps1" }
    if ($AppId -in 'all','disk-monitor') { & "$PSScriptRoot/build-disk-monitor.ps1" }
    if ($AppId -in 'all','neardesk') { & "$PSScriptRoot/build-lan-desk.ps1" }
    if ($AppId -in 'all','blackshark-cooler') { & "$PSScriptRoot/build-blackshark-cooler.ps1" }
}
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$stageRoot = Join-Path $taskRoot ('dist/github-packages/' + [Guid]::NewGuid().ToString('N'))
$releaseRoot = Join-Path $taskRoot 'release'
$feedRoot = Join-Path $taskRoot 'updates'
New-Item -ItemType Directory -Path $stageRoot,$releaseRoot,$feedRoot -Force | Out-Null
$utf8 = New-Object Text.UTF8Encoding($false)
$updaterFiles = @('MiniToolbox.Updates.dll','MiniToolbox.UpdateHost.exe','update.json')
$applications = @(
    @{ Id='mini-toolbox'; Version='0.2.0'; Source="$taskRoot/dist/Mini_toolbox"; Executable='Mini_toolbox.exe'; Asset='Mini_toolbox-Windows.zip'; Files=@('Mini_toolbox.exe','Mini_toolbox.exe.config','MiniToolbox.Domain.dll','MiniToolbox.Application.dll','MiniToolbox.Infrastructure.dll')+$updaterFiles; Notes='Native toolbox: GitHub version checks, optional automatic updates, new icons.' },
    @{ Id='neardesk'; Version='1.2.0'; Source="$taskRoot/tools/lan-desk/bin"; Executable='NearDesk.exe'; Asset='NearDesk-Windows-x64.zip'; Files=@('NearDesk.exe','NearDesk.exe.config','app.ico')+$updaterFiles; Notes='NearDesk: independent GitHub updates and a new desktop icon. Existing device data is preserved.' },
    @{ Id='disk-monitor'; Version='0.2.0'; Source="$taskRoot/tools/disk-monitor/bin"; Executable='DiskMonitor.exe'; Asset='DiskMonitor-Windows.zip'; Files=@('DiskMonitor.exe','DiskMonitor.exe.config')+$updaterFiles; Notes='Disk monitor: independent GitHub updates and a new monitor icon.' },
    @{ Id='blackshark-cooler'; Version='1.1.0'; Source="$taskRoot/tools/blackshark-cooler"; Executable='bin/BlackSharkCooler.exe'; Asset='BlackSharkCooler-Update.zip'; Files=@('bin/BlackSharkCooler.exe','bin/BlackSharkCooler.exe.config','bin/MiniToolbox.Updates.dll','bin/MiniToolbox.UpdateHost.exe','bin/update.json','mini-tool.json','requirements.txt'); Notes='Cooler update only: requires the existing Python/PySide6 and sensor environment. Personal settings and sensor binaries are preserved.' }
)
$assets = @()
if ($AppId -eq 'diary') {
    $applications = @(@{ Id='diary'; Source="$taskRoot/tools/diary/bin"; Executable='Diary.exe'; Asset='Diary-Windows.zip'; Files=@('Diary.exe','index.html')+$updaterFiles; Notes='Diary: calendar, date-based PNG export and independent updates.' })
} elseif ($AppId -ne 'all') { $applications = @($applications | Where-Object { $_.Id -eq $AppId }) }
foreach ($app in $applications) {
    $descriptorPath = if ($app.Id -eq 'blackshark-cooler') { Join-Path $app.Source 'bin/update.json' } else { Join-Path $app.Source 'update.json' }
    $descriptor = [IO.File]::ReadAllText($descriptorPath) | ConvertFrom-Json
    if ($descriptor.appId -ne $app.Id -or $descriptor.executable -ne $app.Executable) { throw 'Application descriptor does not match package identity.' }
    $app.Version = $descriptor.version
    if ($app.Id -eq 'neardesk' -and ([version]$app.Version) -ge ([version]'1.3.0')) { $app.Notes = 'NearDesk: encrypted per-device remembered passwords, one-click reconnection, latest-frame streaming, frame acknowledgements and lower capture overhead. Existing data is preserved.' }
    $fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $app.Source $app.Executable)).FileVersion
    if ($fileVersion -ne ($app.Version + '.0')) { throw "EXE version differs from update descriptor: $($app.Id)" }
    $stage = Join-Path $stageRoot $app.Id
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    foreach ($relative in $app.Files) {
        $destination = Join-Path $stage $relative
        New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $app.Source $relative) -Destination $destination
    }
    if ($app.Id -eq 'mini-toolbox') {
        New-Item -ItemType Directory -Path "$stage/docs" -Force | Out-Null
        Copy-Item -LiteralPath "$taskRoot/docs/desktop-user-guide.md" -Destination "$stage/README.md"
        foreach ($doc in @('tool-protocol.md','update-protocol.md','desktop-architecture.md','desktop-user-guide.md','performance.md','mini-tool.schema.json','update-release.schema.json')) { Copy-Item -LiteralPath "$taskRoot/docs/$doc" -Destination "$stage/docs" }
        New-Item -ItemType Directory -Path "$stage/docs/examples" -Force | Out-Null
        Copy-Item -LiteralPath "$taskRoot/docs/examples/mini-tool.json" -Destination "$stage/docs/examples"
    } elseif ($app.Id -eq 'blackshark-cooler') {
        foreach ($file in Get-ChildItem -LiteralPath "$($app.Source)/src" -Recurse -File | Where-Object { $_.Extension -in '.py','.ico','.png','.ps1' -and $_.Name -notlike 'test_*' -and $_.FullName -notmatch '[\\/]__pycache__[\\/]' }) {
            $relative = $file.FullName.Substring($app.Source.Length).TrimStart('\','/')
            $destination = Join-Path $stage $relative
            New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
            Copy-Item -LiteralPath $file.FullName -Destination $destination
        }
        Copy-Item -LiteralPath "$($app.Source)/README.md" -Destination "$stage/README.md"
    } else {
        $toolDirectory = if ($app.Id -eq 'neardesk') { 'lan-desk' } elseif ($app.Id -eq 'diary') { 'diary' } else { 'disk-monitor' }
        Copy-Item -LiteralPath "$taskRoot/tools/$toolDirectory/README.md" -Destination "$stage/README.md"
    }
    $hashes = [ordered]@{}
    foreach ($file in Get-ChildItem -LiteralPath $stage -Recurse -File | Sort-Object FullName) {
        $relative = $file.FullName.Substring($stage.Length+1).Replace('\','/')
        $hashes[$relative] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    $package = [ordered]@{ schemaVersion=1; appId=$app.Id; version=$app.Version; executable=$app.Executable; files=$hashes }
    [IO.File]::WriteAllText("$stage/update-package.json",($package | ConvertTo-Json -Depth 6),$utf8)
    $archive = Join-Path $releaseRoot $app.Asset
    $stream = [IO.File]::Open($archive,[IO.FileMode]::Create,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
    $zip = New-Object IO.Compression.ZipArchive($stream,[IO.Compression.ZipArchiveMode]::Create,$false)
    try {
        foreach ($file in Get-ChildItem -LiteralPath $stage -Recurse -File | Sort-Object FullName) {
            $relative = $file.FullName.Substring($stage.Length+1).Replace('\','/')
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file.FullName,$relative,[IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    } finally { $zip.Dispose(); $stream.Dispose() }
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    $size = (Get-Item -LiteralPath $archive).Length
    $feed = [ordered]@{ schemaVersion=1; appId=$app.Id; version=$app.Version; downloadUrl="https://github.com/dyou-hub/mimi_toolbox/releases/download/$Tag/$($app.Asset)"; releaseUrl="https://github.com/dyou-hub/mimi_toolbox/releases/tag/$Tag"; sha256=$hash; sizeBytes=$size; notes=$app.Notes }
    [IO.File]::WriteAllText("$feedRoot/$($app.Id).json",($feed | ConvertTo-Json -Depth 5),$utf8)
    $assets += @{ appId=$app.Id; file=$archive; name=$app.Asset; sizeBytes=$size; sha256=$hash; version=$app.Version }
    Write-Host "$($app.Id) $($app.Version): $size bytes"
}
[IO.File]::WriteAllText("$releaseRoot/github-assets.json",(@{tag=$Tag;assets=$assets} | ConvertTo-Json -Depth 6),$utf8)
Write-Host "Ready: release/github-assets.json and the selected application feeds ($AppId)"
