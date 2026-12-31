param([switch]$Test, [switch]$Preview, [switch]$Package, [switch]$InteractiveTest)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/WPF'
$output = Join-Path $taskRoot 'tools/lan-desk/bin'
New-Item -ItemType Directory -Path $output -Force | Out-Null
& "$PSScriptRoot/build-updates.ps1" -Destination $output
& "$PSScriptRoot/write-version-info.ps1" -Descriptor "$taskRoot/tools/lan-desk/update.json" -Destination "$output/AppVersion.cs" -Title 'NearDesk'
$common = @('/noconfig', '/nologo', '/optimize+', '/warn:4', '/codepage:65001', '/langversion:5', '/target:winexe', '/platform:x64', "/win32manifest:$taskRoot/tools/lan-desk/app.manifest", '/r:System.dll', '/r:System.Core.dll', '/r:System.Xaml.dll', '/r:System.Xml.dll', '/r:System.Security.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', "/r:$framework/WindowsBase.dll", "/r:$framework/PresentationCore.dll", "/r:$framework/PresentationFramework.dll", "/resource:$taskRoot/tools/lan-desk/MainWindow.xaml,MainWindow.xaml")
$sources = @('Program.cs', 'Transport.cs', 'NativeDesktop.cs', 'SessionWindow.cs', 'Discovery.cs', 'FramePipeline.cs') | ForEach-Object { [IO.Path]::GetFullPath("$taskRoot/tools/lan-desk/$_") }
$sources += [IO.Path]::GetFullPath("$output/AppVersion.cs")
$common += @("/r:$output/MiniToolbox.Updates.dll", "/win32icon:$taskRoot/assets/icons/neardesk.ico")
& $compiler @common "/out:$output/NearDesk.exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'NearDesk compilation failed.' }
Copy-Item -LiteralPath "$taskRoot/desktop/Mini_toolbox.exe.config" -Destination "$output/NearDesk.exe.config" -Force
Copy-Item -LiteralPath "$taskRoot/tools/lan-desk/update.json" -Destination $output -Force
Copy-Item -LiteralPath "$taskRoot/assets/icons/neardesk.ico" -Destination "$output/app.ico" -Force
if ($Test -or $InteractiveTest) {
    & $compiler @common /define:TEST_BUILD "/out:$output/NearDesk.Tests.exe" @sources ([IO.Path]::GetFullPath("$taskRoot/tools/lan-desk/IntegrationTests.cs")) ([IO.Path]::GetFullPath("$taskRoot/tools/lan-desk/NativeTests.cs")) ([IO.Path]::GetFullPath("$taskRoot/tools/lan-desk/PerformanceChecks.cs"))
    if ($LASTEXITCODE -ne 0) { throw 'NearDesk test compilation failed.' }
    Copy-Item -LiteralPath "$taskRoot/desktop/Mini_toolbox.exe.config" -Destination "$output/NearDesk.Tests.exe.config" -Force
    $testModes = @('--test', '--smoke')
    if ($InteractiveTest) { $testModes += '--native-test' }
    foreach ($mode in $testModes) {
        $testWindowStyle = if ($mode -eq '--native-test') { 'Normal' } else { 'Hidden' }
        $process = Start-Process -FilePath "$output/NearDesk.Tests.exe" -ArgumentList $mode -PassThru -WindowStyle $testWindowStyle
        if (-not $process.WaitForExit(60000)) { Stop-Process -Id $process.Id; throw "NearDesk $mode timed out." }
        if ($process.ExitCode -ne 0) {
            if (Test-Path "$output/error.log") { Get-Content "$output/error.log" }
            if (Test-Path "$output/test-results.txt") { Get-Content "$output/test-results.txt" }
            if (Test-Path "$output/native-results.txt") { Get-Content "$output/native-results.txt" }
            throw "NearDesk $mode failed."
        }
    }
    Get-Content "$output/test-results.txt"
    if (Test-Path "$output/performance-results.txt") { Get-Content "$output/performance-results.txt" }
    if ($InteractiveTest) { Get-Content "$output/native-results.txt" }
    Write-Host 'PASS: WPF rendering, authorization, custom password persistence, and invalid password handling.'
}
if ($Preview) {
    $process = Start-Process -FilePath "$output/NearDesk.exe" -ArgumentList @('--preview', ('"' + "$output/preview.png" + '"')) -PassThru -WindowStyle Hidden
    if (-not $process.WaitForExit(15000)) { Stop-Process -Id $process.Id; throw 'Preview timed out.' }
    if ($process.ExitCode -ne 0) { throw 'Preview failed; see bin/error.log.' }
}
if ($Package) {
    $release = Join-Path $taskRoot 'release/NearDesk'
    New-Item -ItemType Directory -Path $release -Force | Out-Null
    Copy-Item -LiteralPath "$output/NearDesk.exe", "$output/NearDesk.exe.config", "$output/MiniToolbox.Updates.dll", "$output/MiniToolbox.UpdateHost.exe", "$output/update.json", "$output/app.ico", "$taskRoot/tools/lan-desk/README.md" -Destination $release -Force
    Compress-Archive -LiteralPath "$release/NearDesk.exe", "$release/NearDesk.exe.config", "$release/MiniToolbox.Updates.dll", "$release/MiniToolbox.UpdateHost.exe", "$release/update.json", "$release/app.ico", "$release/README.md" -DestinationPath "$taskRoot/release/NearDesk-Windows-x64.zip" -Force
    Write-Host "Packaged: $taskRoot/release/NearDesk-Windows-x64.zip"
}
Write-Host "Built: $output/NearDesk.exe"
