param([string]$Version = '10.0.405')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$toolsDirectory = Join-Path $projectRoot '.tools'
New-Item -ItemType Directory -Path $toolsDirectory -Force | Out-Null
$installer = Join-Path $toolsDirectory 'dotnet-install.ps1'
Invoke-WebRequest -Uri 'https://dot.net/v1/dotnet-install.ps1' -OutFile $installer
& $installer -Version $Version -Architecture x64 -InstallDir (Join-Path $toolsDirectory 'dotnet') -NoPath
if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw "SDK 安装失败：$LASTEXITCODE" }
Write-Host '项目本地 SDK 已准备好；未修改系统 PATH。'
