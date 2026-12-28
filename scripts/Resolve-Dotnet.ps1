$ErrorActionPreference = 'Stop'
$script:MimiProjectRoot = Split-Path -Parent $PSScriptRoot
$localDotnet = Join-Path $script:MimiProjectRoot '.tools\dotnet\dotnet.exe'
if (Test-Path -LiteralPath $localDotnet) {
    $script:MimiDotnet = $localDotnet
    $env:DOTNET_ROOT = Split-Path -Parent $localDotnet
} else {
    $command = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $command) { throw '需要 .NET 10 SDK。请先运行 scripts\Install-Sdk.ps1。' }
    $script:MimiDotnet = $command.Source
}
$env:DOTNET_CLI_HOME = Join-Path $script:MimiProjectRoot '.tools\cli-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:NUGET_PACKAGES = Join-Path $script:MimiProjectRoot '.tools\nuget-packages'
