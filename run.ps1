[CmdletBinding()]
param(
    [string] $Core,
    [switch] $BuildOnly,
    [switch] $AuditInputs,
    [switch] $KeepBuildFiles,
    [switch] $Parallel,
    [switch] $DebugBuild,
    [switch] $ListHosts,
    [switch] $Detach,
    [int] $ReconnectHost,
    [long] $ExpectedHostStartUtcTicks
)

$ErrorActionPreference = 'Stop'
if ($Parallel -and $DebugBuild) { throw '-Parallel requires Release.' }
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT -or
    [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
    throw 'AL Desktop requires Windows x64.'
}

$artifacts = Join-Path $PSScriptRoot 'artifacts'
$inventory = Join-Path $PSScriptRoot 'tools/r02/hosts.ps1'
if ($PSBoundParameters.ContainsKey('ExpectedHostStartUtcTicks') -and
    (-not $PSBoundParameters.ContainsKey('ReconnectHost') -or $ExpectedHostStartUtcTicks -le 0)) {
    throw 'ExpectedHostStartUtcTicks requires a host PID and a positive timestamp.'
}
if ($ListHosts) {
    & $inventory
    return
}
if ($PSBoundParameters.ContainsKey('ReconnectHost')) {
    if ($ReconnectHost -le 0 -or $DebugBuild -or $Core) { throw 'Use -ReconnectHost with a positive host PID only.' }
    if ($env:AL_SESSION_INSTANCE) { throw 'Reconnect requires the default desktop instance.' }
    $entries = (& $inventory -Json -HostProcessId $ReconnectHost) | ConvertFrom-Json
    $chosen = @($entries | Where-Object { $_.HostPid -eq $ReconnectHost -and $_.HostVerified -and $_.DefaultOwner -and $_.Kind -in @('app','runtime') })
    if ($chosen.Count -ne 1 -or -not $chosen[0].DesktopPath) { throw 'No verified Desktop for this host. Check -ListHosts.' }
    $app = $chosen[0].AppDirectory
    $desktop = $chosen[0].DesktopPath
    $parent = Split-Path -Parent $app
    if ((Split-Path -Parent $parent) -ne $artifacts) { throw 'Selected host is outside this checkout.' }
    $running = Get-Process -Id $ReconnectHost -ErrorAction Stop
    $startedUtc = $running.StartTime.ToUniversalTime().Ticks
    if ($running.Path -ne (Join-Path $app 'AL.SessionHost.exe') -or
        $startedUtc -ne $chosen[0].HostStartUtcTicks -or
        ($ExpectedHostStartUtcTicks -and $startedUtc -ne $ExpectedHostStartUtcTicks)) {
        throw 'Host changed. Check -ListHosts.'
    }
    if ($BuildOnly) { Write-Output $desktop; return }
    $process = Start-Process -FilePath $desktop -WorkingDirectory $app -ArgumentList '--host-browser' -PassThru
    if ($Detach) { return }
    $process.WaitForExit()
    exit $process.ExitCode
}
$moduleProject = Join-Path $artifacts 'dsModuleApps/platform/Abstractions/Abstractions.csproj'
if (-not (Test-Path -LiteralPath $moduleProject -PathType Leaf)) {
    throw 'ModuleApps 0.3.0 is required under artifacts/dsModuleApps. Follow README.md, Build from source.'
}
$python = Get-Command python -CommandType Application | Select-Object -First 1
$selector = Join-Path $PSScriptRoot 'tools/r02/current_release.py'

$app = $null
if (-not ($DebugBuild -or $Core -or $AuditInputs) -and (Test-Path -LiteralPath $artifacts -PathType Container)) {
    Write-Host '[AL] Checking the release cache...'
    $release = & $python.Source -B $selector
    if ($LASTEXITCODE) { throw 'Could not check the desktop release cache.' }
    if ($release) {
        Write-Host "[AL] Using cached release $release"
        $app = Join-Path (Join-Path $artifacts $release) 'app'
    }
}

if (-not $app) {
    $null = Get-Command dotnet -CommandType Application
    $volume = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($artifacts))
    if ($volume.AvailableFreeSpace -lt 3GB) {
        $free = '{0:N2}' -f ($volume.AvailableFreeSpace / 1GB)
        throw "Only $free GiB free on $($volume.Name). Free at least 3 GiB before starting Native AOT publication. Previous build directories are under $artifacts."
    }
    $kind = if ($DebugBuild) { 'run-debug' } else { 'run-release' }
    $stage = Join-Path $artifacts ($kind + '-' + [guid]::NewGuid().ToString('N'))
    $publish = Join-Path $PSScriptRoot 'tools/r02/publish.py'
    $publishArgs = @('-B', '-u', $publish, $stage, '--disable-build-servers')
    if ($Core) {
        $publishArgs += @('--core', (Resolve-Path -LiteralPath $Core).ProviderPath)
    } else {
        $package = Join-Path ([IO.Path]::GetTempPath()) 'AL-VTAlt0003/devolutions.terminal.control.2027.1.0.nupkg'
        if (-not (Test-Path -LiteralPath $package -PathType Leaf)) {
            throw 'Pass -Core with the pinned Devolutions.Terminal.Control package or Core DLL. See README.md.'
        }
    }
    if ($DebugBuild) { $publishArgs += '--debug' }
    if ($Parallel) { $publishArgs += '--parallel-apps' }
    if ($AuditInputs) { $publishArgs += '--audit-inputs' }

    $configuration = if ($DebugBuild) { 'Debug' } else { 'Release' }
    Write-Host "[AL] Preparing $configuration Native AOT build in $stage"
    try {
        if ($BuildOnly) {
            # Keep the executable path as the only success-stream output.
            & $python.Source @publishArgs | ForEach-Object { Write-Host $_ }
        } else {
            & $python.Source @publishArgs
        }
        $publishExit = $LASTEXITCODE
    } finally {
        if (-not ($KeepBuildFiles -or $AuditInputs)) {
            # The installer reads logical project metadata from the isolated source copy.
            foreach ($name in 'artifacts') {
                $intermediate = Join-Path $stage $name
                if (-not (Test-Path -LiteralPath $intermediate -PathType Container)) { continue }
                $resolved = (Resolve-Path -LiteralPath $intermediate).ProviderPath
                $stageItem = Get-Item -LiteralPath $stage -Force
                $item = Get-Item -LiteralPath $resolved -Force
                if ((Split-Path -Parent $resolved) -eq $stage -and
                    (Split-Path -Parent $stage) -eq $artifacts -and
                    -not ($stageItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -and
                    -not ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    for ($attempt = 0; $attempt -lt 3; $attempt++) {
                        try {
                            if (Test-Path -LiteralPath $resolved) {
                                [IO.Directory]::Delete($resolved, $true)
                            }
                            break
                        } catch {
                            if ($attempt -eq 2) { Write-Warning "Could not remove intermediate build files from $resolved. $($_.Exception.Message)" }
                            else { Start-Sleep -Milliseconds 250 }
                        }
                    }
                }
            }
        }
    }
    if ($publishExit -ne 0) {
        throw "Desktop build failed. See the publish logs in $stage."
    }

    $app = Join-Path $stage 'app'
    if (-not $DebugBuild) {
        Write-Host '[AL] Verifying the published files...'
        & $python.Source -B $selector --check $stage
        if ($LASTEXITCODE) { throw 'Could not validate the new desktop release.' }
        $null = New-Item -ItemType File -Path (Join-Path $stage 'run.ready')
    }
}

$desktop = Join-Path $app 'AL.Desktop.exe'
if (-not $DebugBuild) {
    Write-Host '[AL] Checking the session runtime...'
    $installer = Join-Path $PSScriptRoot 'tools/r02/session_runtime.py'
    $desktop = & $python.Source -B $installer (Split-Path -Parent $app)
    if ($LASTEXITCODE -ne 0 -or -not $desktop) { throw 'Could not verify the session runtime.' }
    $app = Split-Path -Parent $desktop
}
if ($BuildOnly) {
    Write-Output $desktop
    return
}

Write-Host "[AL] Starting $desktop"
$process = Start-Process -FilePath $desktop -WorkingDirectory $app -PassThru
Write-Host "[AL] Desktop started (PID $($process.Id)). Waiting for the window to close."
$process.WaitForExit()
Write-Host "[AL] Desktop exited with code $($process.ExitCode)."
exit $process.ExitCode
