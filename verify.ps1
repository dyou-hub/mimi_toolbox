param([ValidateSet('Debug','Release')][string]$Configuration = 'Release')
. (Join-Path $PSScriptRoot 'scripts\Resolve-Dotnet.ps1')
& (Join-Path $PSScriptRoot 'build.ps1') -Configuration $Configuration
Push-Location $MimiProjectRoot
try {
    & $MimiDotnet run --project 'tests\MimiToolbox.Tests\MimiToolbox.Tests.csproj' --configuration $Configuration --no-build -- $MimiProjectRoot
    if ($LASTEXITCODE -ne 0) { throw "验证失败：$LASTEXITCODE" }
} finally { Pop-Location }
