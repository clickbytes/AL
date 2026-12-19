param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][ValidateSet("XTerm.NET","Devolutions.Terminal.Core")][string]$Engine,
    [Parameter(Mandatory)][ValidateSet("managed","aot")][string]$Mode,
    [Parameter(Mandatory)][string]$Trial,
    [switch]$Diagnostic
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if ($Trial -notmatch '^[A-Za-z0-9-]+$') { throw 'Invalid trial ID' }
$expected = if ($Engine -eq 'XTerm.NET') {
    '4C72183EC5B428DA4B523483F1A2FE001EE8ED7A71118B5E3780A2DE26D03CE1'
} else {
    '5F1AE5767013C4681A79D87225B04CF1C01FFF8F2DE47D3977E19A302B219DE4'
}
if ((Get-FileHash -LiteralPath $Package).Hash -ne $expected) { throw 'Package hash mismatch' }
$work = "$env:TEMP\AL-VtCases-$Trial\$Engine\$Mode"
New-Item $work -ItemType Directory | Out-Null
Expand-Archive -LiteralPath $Package -DestinationPath "$work\package"
New-Item "$work\lib","$work\local" -ItemType Directory | Out-Null
Copy-Item -LiteralPath "$work\package\lib\net10.0\$Engine.dll" -Destination "$work\lib"
Copy-Item "$PSScriptRoot\*.cs","$PSScriptRoot\*.csproj" -Destination $work
if ($Diagnostic) {
    Copy-Item "$PSScriptRoot\diagnostic\Program.cs.txt" -Destination "$work\Program.cs"
}
$native = ($Mode -eq 'aot').ToString().ToLowerInvariant()
$options = @("$work\AL.VtCases.csproj", "-p:Engine=$Engine", "-p:PublishAot=$native",
    "-p:SelfContained=$native", "-p:Configuration=Release", "-r", "win-x64",
    "--artifacts-path", "$work\artifacts")
rtk proxy dotnet restore @options --source "$work\local"
rtk proxy dotnet publish @options --no-restore
$exe = "$work\artifacts\publish\AL.VtCases\release_win-x64\AL.VtCases.exe"
Write-Output "exe_sha256=$((Get-FileHash -LiteralPath $exe).Hash)"
rtk proxy $exe
