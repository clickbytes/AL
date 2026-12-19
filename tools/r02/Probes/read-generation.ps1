[CmdletBinding()]
param([Parameter(Mandatory)][int]$HostProcessId)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
if ($HostProcessId -le 0 -or $env:AL_SESSION_INSTANCE) { throw 'Expected a live default instance.' }
$tools = Split-Path -Parent $PSScriptRoot
$inventory = Join-Path $tools 'hosts.ps1'
$entries = (& $inventory -Json -HostProcessId $HostProcessId) | ConvertFrom-Json
$owners = @($entries | Where-Object { $_.HostPid -eq $HostProcessId -and $_.HostVerified -and $_.DefaultOwner })
if ($owners.Count -ne 1 -or $owners[0].ShellChildCount -eq 0) { throw 'Expected one verified owner with a shell.' }
$owner = $owners[0]
$births = @{}
foreach ($shell in $owner.ShellPids) {
    $child = Get-Process -Id $shell -ErrorAction Stop
    $births[[string]$shell] = $child.StartTime.ToUniversalTime().Ticks
}
# The reconnect branch of -BuildOnly resolves a verified client without starting it.
$launcher = Join-Path $tools '..\..\run.ps1'
$client = & $launcher -BuildOnly -ReconnectHost $HostProcessId -ExpectedHostStartUtcTicks $owner.HostStartUtcTicks
if ($client -ne $owner.DesktopPath) { throw 'The verified desktop changed during lookup.' }
$folder = [IO.Path]::GetFullPath($owner.AppDirectory).TrimEnd('\')
$root = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'AL\Workspaces'
$legacy = Join-Path $root 'legacy-runtime'
$sha = [Security.Cryptography.SHA256]::Create()
try {
    $bytes = [Text.Encoding]::UTF8.GetBytes($folder.ToUpperInvariant())
    $key = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '').Substring(0, 24).ToLowerInvariant()
} finally { $sha.Dispose() }
$catalog = Join-Path (Join-Path $root 'Hosts') $key
if ((Test-Path -LiteralPath $legacy -PathType Leaf) -and [IO.File]::ReadAllText($legacy).Trim() -eq $folder) {
    $catalog = $root
}
[ordered]@{
    pid = $HostProcessId
    started = $owner.HostStartUtcTicks
    installation = $key
    host = (Get-FileHash -LiteralPath (Join-Path $folder 'AL.SessionHost.exe') -Algorithm SHA256).Hash
    desktop = (Get-FileHash -LiteralPath $client -Algorithm SHA256).Hash
    shells = $births
    database = Join-Path $catalog 'workspaces.db'
} | ConvertTo-Json -Compress -Depth 4
