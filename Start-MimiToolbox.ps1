param([switch]$NoBuild, [string]$DataDirectory)
. (Join-Path $PSScriptRoot 'scripts\Resolve-Dotnet.ps1')
if (-not $NoBuild) { & (Join-Path $PSScriptRoot 'build.ps1') }
$executable = Join-Path $MimiProjectRoot 'src\Host\MimiToolbox.Desktop\bin\Release\net10.0-windows\Mimi_toolbox.exe'
if (-not (Test-Path -LiteralPath $executable)) { throw '缺少桌面程序，请先运行 build.ps1。' }
$options = @{ FilePath = $executable; WorkingDirectory = $MimiProjectRoot; WindowStyle = 'Normal' }
if ($DataDirectory) {
    if ($DataDirectory.IndexOf('"') -ge 0) { throw '数据目录不能包含双引号。' }
    $absoluteDataDirectory = [System.IO.Path]::GetFullPath($DataDirectory)
    $options.ArgumentList = @('--data-dir', ('"{0}"' -f $absoluteDataDirectory))
}
Start-Process @options
