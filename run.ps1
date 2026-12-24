[CmdletBinding()]
param(
    [string] $Core,
    [switch] $BuildOnly,
    [switch] $AuditInputs,
    [switch] $KeepBuildFiles,
    [switch] $Parallel,
    [switch] $DebugBuild,
    [switch] $EndTerminals
)

$ErrorActionPreference = 'Stop'
if ($Parallel -and $DebugBuild) { throw '-Parallel requires Release.' }
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT -or
    [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
    throw 'AL Desktop requires Windows x64.'
}

$artifacts = Join-Path $PSScriptRoot 'artifacts'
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
        throw "Only $free GiB free on $($volume.Name). Free at least 3 GiB before starting Native AOT publication. Previous build directories are under $artifacts. Run 'python tools/r02/prune.py' to list what can be removed."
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
    if ($KeepBuildFiles -or $AuditInputs) { $publishArgs += '--keep-intermediates' }

    $configuration = if ($DebugBuild) { 'Debug' } else { 'Release' }
    Write-Host "[AL] Preparing $configuration Native AOT build in $stage"
    if ($BuildOnly) {
        # Keep the executable path as the only success-stream output.
        & $python.Source @publishArgs | ForEach-Object { Write-Host $_ }
    } else {
        & $python.Source @publishArgs
    }
    $publishExit = $LASTEXITCODE
    # publish.py removes the compiler intermediates itself. The isolated source copy stays for the installer.
    if ($publishExit -ne 0) {
        throw "Desktop build failed. See the publish logs in $stage."
    }

    $app = Join-Path $stage 'app'
    if (-not $DebugBuild) {
        Write-Host '[AL] Verifying the published files...'
        & $python.Source -B $selector --check $stage
        if ($LASTEXITCODE) { throw 'Could not validate the new desktop release.' }
    }
    # The cleanup keeps marked builds only. The release selector reads run.ready, so a debug build has its own name.
    $null = New-Item -ItemType File -Path (Join-Path $stage $(if ($DebugBuild) { 'debug.ready' } else { 'run.ready' }))
}

$buildRoot = Split-Path -Parent $app
$desktop = Join-Path $app 'AL.Desktop.exe'
if (-not $DebugBuild) {
    Write-Host '[AL] Checking the session runtime...'
    $installer = Join-Path $PSScriptRoot 'tools/r02/session_runtime.py'
    $installArgs = @('-B', $installer, (Split-Path -Parent $app))
    # A build only never ends a host or removes one.
    if ($BuildOnly) { $installArgs += '--keep-hosts' } elseif ($EndTerminals) { $installArgs += '--end-terminals' }
    $answer = & $python.Source @installArgs
    # Exit code 3: the update was refused and the installer has said why.
    if ($LASTEXITCODE -eq 3) { exit 1 }
    if ($LASTEXITCODE -ne 0 -or -not $answer) { throw 'Could not verify the session runtime.' }
    $desktop = $answer | ConvertFrom-Json
    $app = Split-Path -Parent $desktop
}
# Old launcher builds are the main source of disk growth. Never remove anything a process is running from.
try {
    $prune = Join-Path $PSScriptRoot 'tools/r02/prune.py'
    & $python.Source -B $prune --apply --scope launcher --quiet --keep $buildRoot | ForEach-Object { Write-Host $_ }
} catch { Write-Warning "Could not prune old builds. $($_.Exception.Message)" }
$global:LASTEXITCODE = 0  # Pruning is best effort and must not change the launcher result.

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
