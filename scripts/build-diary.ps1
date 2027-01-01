$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$tool = Join-Path $root 'tools\diary'
$output = Join-Path $tool 'bin'
& "$PSScriptRoot/build-updates.ps1" -Destination $output
& "$PSScriptRoot/write-version-info.ps1" -Descriptor "$tool/update.json" -Destination "$output/AppVersion.cs" -Title 'Diary'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler /nologo /target:winexe /codepage:65001 /optimize+ /r:System.Windows.Forms.dll "/win32icon:$root\assets\icons\diary.ico" "/r:$output\MiniToolbox.Updates.dll" "/out:$output\Diary.exe" "$tool\Program.cs" "$output\AppVersion.cs"
if ($LASTEXITCODE) { throw 'Diary compilation failed.' }
Copy-Item -LiteralPath "$tool/update.json", "$root/diary-demo/assets/index.html" -Destination $output -Force
