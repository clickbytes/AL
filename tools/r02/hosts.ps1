[CmdletBinding()]
param([switch]$Json, [int]$HostProcessId, [switch]$Browser)

$ErrorActionPreference = 'Stop'
if ($Browser) {
    if (-not $Json) { throw 'Browser inventory requires JSON.' }
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    $artifacts = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\artifacts'))
}
function Get-SessionImageDigest([string] $FileName) {
    # Windows PowerShell defaults to managed SHA256. Use Windows CNG for the large AOT images.
    $hasher = if ($PSVersionTable.PSEdition -eq 'Desktop') {
        [Security.Cryptography.SHA256Cng]::new()
    } else { [Security.Cryptography.SHA256]::Create() }
    $stream = $null
    try {
        $stream = [IO.File]::OpenRead($FileName)
        return [BitConverter]::ToString($hasher.ComputeHash($stream)).Replace('-', '').ToLowerInvariant()
    } finally { if ($stream) { $stream.Dispose() }; $hasher.Dispose() }
}

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$sid = $identity.User.Value
$sessionId = (Get-Process -Id $PID).SessionId
function Test-DefaultSessionOwner([string] $Folder) {
    $hasher = [Security.Cryptography.SHA256]::Create()
    $mutex = $null
    try {
        $path = $Folder.TrimEnd('\') + '\'
        $hash = $hasher.ComputeHash([Text.Encoding]::UTF8.GetBytes($path.ToUpperInvariant()))
        $root = [BitConverter]::ToString($hash).Replace('-', '').Substring(0, 24)
        $name = "AL-R02-$sid-$sessionId-$root-$([Guid]::Empty.ToString('N'))"
        return [Threading.Mutex]::TryOpenExisting($name, [ref]$mutex)
    } catch { return $false }
    finally { if ($mutex) { $mutex.Dispose() }; $hasher.Dispose() }
}

$shellsByParent = @{}
foreach ($child in (Get-CimInstance Win32_Process -Filter "Name='cmd.exe' OR Name='powershell.exe' OR Name='pwsh.exe'" -Property ProcessId,ParentProcessId,SessionId)) {
    if ([int]$child.SessionId -ne $sessionId) { continue }
    $parentId = [int]$child.ParentProcessId
    if (-not $shellsByParent.ContainsKey($parentId)) { $shellsByParent[$parentId] = @() }
    $shellsByParent[$parentId] += [int]$child.ProcessId
}
$hosts = @()
$hostProcesses = @(Get-CimInstance Win32_Process -Filter "Name='AL.SessionHost.exe'" -Property ProcessId,ParentProcessId,ExecutablePath,SessionId,Name)
foreach ($p in $hostProcesses) {
    if ([int]$p.SessionId -ne $sessionId) { continue }
    if ($HostProcessId -and [int]$p.ProcessId -ne $HostProcessId) { continue }
    $path = $p.ExecutablePath
    if (-not $path) { continue }
    $dir = [IO.Path]::GetDirectoryName($path)
    if ($Browser -and (Split-Path -Parent (Split-Path -Parent $dir)) -ne $artifacts) { continue }
    if ($Browser -and -not (Test-DefaultSessionOwner $dir)) { continue }
    try { $owner = Invoke-CimMethod -InputObject $p -MethodName GetOwnerSid -ErrorAction Stop } catch { continue }
    if ($owner.Sid -ne $sid) { continue }
    $shells = @()
    if ($shellsByParent.ContainsKey([int]$p.ProcessId)) {
        $shells = @($shellsByParent[[int]$p.ProcessId] | Sort-Object)
    }
    $kind = switch ([IO.Path]::GetFileName($dir).ToLowerInvariant()) {
        'app' { 'app'; break }
        'lab' { 'lab'; break }
        default { if (Test-Path -LiteralPath (Join-Path $dir 'session.runtime') -PathType Leaf) { 'runtime' } else { 'other' } }
    }
    $defaultOwner = $kind -in @('app', 'runtime') -and (Test-DefaultSessionOwner $dir)
    if (-not $defaultOwner -and ($Browser -or -not $Json)) { continue }
    # A PID may be reused while the user is looking at the host list.
    try {
        $running = Get-Process -Id $p.ProcessId -ErrorAction Stop
        if ($running.Path -ne $path) { continue }
        $startedUtc = $running.StartTime.ToUniversalTime().Ticks
    } catch { continue }
    $hostVerified = $false
    try {
        $hostHash = Get-SessionImageDigest $path
        $hostVerified = (Get-Content -LiteralPath (Join-Path $dir 'session.images')) -contains "$hostHash AL.SessionHost.exe"
    } catch { }
    $desktop = Join-Path $dir 'AL.Desktop.exe'
    $desktopPath = $null
    if ($kind -eq 'runtime') {
        $pins = @{}
        $clientsFile = Join-Path $dir 'session.clients'
        if (Test-Path -LiteralPath $clientsFile -PathType Leaf) {
            foreach ($line in Get-Content -LiteralPath $clientsFile) {
                if ($line -match '^([0-9a-f]{64}) AL\.Desktop\.([0-9a-f]{64})\.exe$' -and $Matches[1] -eq $Matches[2]) { $pins[$Matches[2]] = $true }
            }
        }
        $versioned = @(Get-ChildItem -LiteralPath $dir -Filter 'AL.Desktop.*.exe' -File | Where-Object { $_.Name -match '^AL\.Desktop\.([0-9a-f]{64})\.exe$' -and $pins.ContainsKey($Matches[1]) } | Sort-Object LastWriteTime -Descending)
        foreach ($candidate in $versioned) {
            $hash = Get-SessionImageDigest $candidate.FullName
            if ($candidate.BaseName -match '^AL\.Desktop\.([0-9a-f]{64})$' -and $hash -eq $Matches[1] -and $pins.ContainsKey($hash)) { $desktopPath = $candidate.FullName; break }
        }
    } elseif (Test-Path -LiteralPath $desktop -PathType Leaf) {
        $imagesFile = Join-Path $dir 'session.images'
        if (Test-Path -LiteralPath $imagesFile -PathType Leaf) {
            $hash = Get-SessionImageDigest $desktop
            if ((Get-Content -LiteralPath $imagesFile) -contains "$hash AL.Desktop.exe") { $desktopPath = $desktop }
        }
    }
    $hosts += [pscustomobject]@{
        HostPid = [int]$p.ProcessId
        HostStartUtcTicks = $startedUtc
        HostVerified = $hostVerified
        DefaultOwner = $defaultOwner
        AppDirectory = $dir
        Kind = $kind
        ShellChildCount = $shells.Count
        ShellPids = $shells
        DesktopPath = $desktopPath
    }
}
$hosts = @($hosts | Sort-Object HostPid)
if ($Json) { ConvertTo-Json -InputObject $hosts -Depth 4; exit 0 }
if ($hosts.Count -eq 0) { Write-Output 'No AL session hosts found for the current user and Windows session.'; exit 0 }
foreach ($hostInfo in $hosts) { Write-Output ("Host {0} ({1}) | directory: {2} | shells: {3} [{4}] | desktop: {5}" -f $hostInfo.HostPid, $hostInfo.Kind, $hostInfo.AppDirectory, $hostInfo.ShellChildCount, ($hostInfo.ShellPids -join ', '), $hostInfo.DesktopPath) }
