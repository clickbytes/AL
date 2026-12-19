param([Parameter(Mandatory)][string]$Package, [Parameter(Mandatory)][string]$Trial)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if ($Trial -notmatch '^[A-Za-z0-9-]+$') { throw 'Invalid trial ID' }
$hash = (Get-FileHash -LiteralPath $Package).Hash
if ($hash -ne '5F1AE5767013C4681A79D87225B04CF1C01FFF8F2DE47D3977E19A302B219DE4') {
    throw 'Package hash mismatch'
}
$work = "$env:TEMP\AL-VtPadding-$Trial"
New-Item $work -ItemType Directory | Out-Null
Expand-Archive -LiteralPath $Package -DestinationPath "$work\package"
Copy-Item -LiteralPath "$work\package\lib\net10.0\Devolutions.Terminal.Core.dll" -Destination $work
Copy-Item "$PSScriptRoot\*.cs","$PSScriptRoot\*.csproj" -Destination $work
Write-Output "package_sha256=$hash"
Write-Output "core_sha256=$((Get-FileHash "$work\Devolutions.Terminal.Core.dll").Hash)"
rtk proxy dotnet publish "$work\AL.VtPadding.csproj" -c Release -r win-x64 --self-contained false --source "$work\package" --artifacts-path "$work\artifacts"
$exe = "$work\artifacts\publish\AL.VtPadding\release_win-x64\AL.VtPadding.exe"
Write-Output "exe_sha256=$((Get-FileHash -LiteralPath $exe).Hash)"
rtk proxy $exe
