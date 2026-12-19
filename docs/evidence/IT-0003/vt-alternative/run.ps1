param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][ValidateSet("XTerm.NET","Devolutions.Terminal.Core")][string]$Engine,
    [Parameter(Mandatory)][ValidateSet("managed","aot")][string]$Mode,
    [Parameter(Mandatory)][string]$Trial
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
$work = "$env:TEMP\AL-VTAlt-$Trial\$Engine\$Mode"
New-Item $work -ItemType Directory | Out-Null
Expand-Archive -LiteralPath $Package -DestinationPath "$work\package"
New-Item "$work\lib","$work\local" -ItemType Directory | Out-Null
Copy-Item -LiteralPath "$work\package\lib\net10.0\$Engine.dll" -Destination "$work\lib"
Copy-Item "$PSScriptRoot\src\*" -Destination $work
$native = ($Mode -eq 'aot').ToString().ToLowerInvariant()
$options = @("$work\Compare.csproj", "-p:Engine=$Engine", "-p:PublishAot=$native",
    "-p:SelfContained=$native", "-p:Configuration=Release", "-r", "win-x64",
    "--artifacts-path", "$work\artifacts")
Write-Output "Engine=$Engine Mode=$Mode"
rtk proxy dotnet restore @options --source "$work\local"
$timer = [Diagnostics.Stopwatch]::StartNew()
rtk proxy dotnet publish @options --no-restore
$timer.Stop()
$published = "$work\artifacts\publish\Compare\release_win-x64"
$size = (Get-ChildItem $published -File -Recurse | Where-Object Extension -ne '.pdb' | Measure-Object Length -Sum).Sum
Write-Output "publish_ms=$($timer.ElapsedMilliseconds) bytes_without_pdb=$size"
Write-Output "exe_sha256=$((Get-FileHash -LiteralPath "$published\Compare.exe").Hash)"
rtk proxy "$published\Compare.exe" "$PSScriptRoot\..\al\pty-01.json" "$PSScriptRoot\..\al\pty-02.json"
