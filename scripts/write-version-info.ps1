param([Parameter(Mandatory=$true)][string]$Descriptor, [Parameter(Mandatory=$true)][string]$Destination, [string]$Title='Mini_toolbox')
$ErrorActionPreference = 'Stop'
$profile = [IO.File]::ReadAllText($Descriptor) | ConvertFrom-Json
if ($profile.version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid application version.' }
$version = $profile.version + '.0'
$titleLiteral = $Title.Replace('\','\\').Replace('"','\"')
$source = "using System.Reflection;`n[assembly: AssemblyVersion(`"$version`")]`n[assembly: AssemblyFileVersion(`"$version`")]`n[assembly: AssemblyTitle(`"$titleLiteral`")]`n"
[IO.File]::WriteAllText($Destination,$source,(New-Object Text.UTF8Encoding($false)))
