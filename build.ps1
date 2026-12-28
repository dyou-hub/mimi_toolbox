param([ValidateSet('Debug','Release')][string]$Configuration = 'Release')
. (Join-Path $PSScriptRoot 'scripts\Resolve-Dotnet.ps1')
Push-Location $MimiProjectRoot
try {
    & $MimiDotnet build 'MimiToolbox.sln' --configuration $Configuration --nologo --disable-build-servers -m:1 /p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw "构建失败：$LASTEXITCODE" }
} finally { Pop-Location }
