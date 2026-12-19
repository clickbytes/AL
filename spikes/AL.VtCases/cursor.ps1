param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][ValidateSet("XTerm.NET","Devolutions.Terminal.Core")][string]$Engine,
    [Parameter(Mandatory)][string]$Trial
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if ($Trial -notmatch '^[A-Za-z0-9-]+$') { throw 'Invalid trial ID' }
$temp = "$env:TEMP\AL-Cursor-$Trial-$Engine"
New-Item "$temp\diagnostic" -ItemType Directory | Out-Null
Copy-Item "$PSScriptRoot\*.cs","$PSScriptRoot\*.csproj","$PSScriptRoot\run.ps1" -Destination $temp
$source = Get-Content "$PSScriptRoot\diagnostic\Program.cs.txt" -Raw
$changed = $source.Replace('"", "\r", "\r\n"', '"\e[1;1H", "\e[2;1H", "\e[2;1H\e[1;1H"')
if ($source -ceq $changed) { throw 'Replacement failed' }
Set-Content "$temp\diagnostic\Program.cs.txt" $changed
rtk proxy pwsh -NoProfile -File "$temp\run.ps1" -Trial $Trial -Engine $Engine -Mode managed -Package $Package -Diagnostic
