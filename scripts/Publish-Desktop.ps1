param([string]$OutputDirectory)
. (Join-Path $PSScriptRoot 'Resolve-Dotnet.ps1')
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $MimiProjectRoot 'artifacts\desktop\win-x64' }
Push-Location $MimiProjectRoot
try {
    & $MimiDotnet publish 'src\Host\MimiToolbox.Desktop\MimiToolbox.Desktop.csproj' --configuration Release --runtime win-x64 --self-contained true --output $OutputDirectory --nologo --disable-build-servers -m:1 /p:UseSharedCompilation=false /p:PublishSingleFile=false
    if ($LASTEXITCODE -ne 0) { throw "发布失败：$LASTEXITCODE" }
    Write-Host "可直接运行：$OutputDirectory\Mimi_toolbox.exe"
} finally { Pop-Location }
