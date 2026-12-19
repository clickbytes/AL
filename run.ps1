[CmdletBinding()]
param(
    [string] $Core,
    [switch] $BuildOnly,
    [switch] $DebugBuild
)

$ErrorActionPreference = 'Stop'
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT -or
    [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
    throw 'AL Desktop requires Windows x64.'
}

$artifacts = Join-Path $PSScriptRoot 'artifacts'
$python = Get-Command python -CommandType Application | Select-Object -First 1
$selector = Join-Path $PSScriptRoot 'tools/r02/current_release.py'

$app = $null
if (-not ($DebugBuild -or $Core) -and (Test-Path -LiteralPath $artifacts -PathType Container)) {
    $release = & $python.Source -B $selector
    if ($LASTEXITCODE) { throw 'Could not check the desktop release cache.' }
    if ($release) { $app = Join-Path (Join-Path $artifacts $release) 'app' }
}

if (-not $app) {
    $null = Get-Command dotnet -CommandType Application
    $kind = if ($DebugBuild) { 'run-debug' } else { 'run-release' }
    $stage = Join-Path $artifacts ($kind + '-' + [guid]::NewGuid().ToString('N'))
    $publish = Join-Path $PSScriptRoot 'tools/r02/publish.py'
    $publishArgs = @('-B', $publish, $stage)
    if ($Core) {
        $publishArgs += @('--core', (Resolve-Path -LiteralPath $Core).ProviderPath)
    } else {
        $package = Join-Path ([IO.Path]::GetTempPath()) 'AL-VTAlt0003/devolutions.terminal.control.2027.1.0.nupkg'
        if (-not (Test-Path -LiteralPath $package -PathType Leaf)) {
            throw 'Pass -Core with the pinned Devolutions.Terminal.Control package or Core DLL. See README.md.'
        }
    }
    if ($DebugBuild) { $publishArgs += '--debug' }

    & $python.Source @publishArgs
    if ($LASTEXITCODE -ne 0) {
        throw "Desktop build failed. See the publish logs in $stage."
    }

    $app = Join-Path $stage 'app'
    if (-not $DebugBuild) {
        & $python.Source -B $selector --check $stage
        if ($LASTEXITCODE) { throw 'Could not validate the new desktop release.' }
        $null = New-Item -ItemType File -Path (Join-Path $stage 'run.ready')
    }
}

$desktop = Join-Path $app 'AL.Desktop.exe'
if ($BuildOnly) {
    Write-Output $desktop
    return
}

$process = Start-Process -FilePath $desktop -WorkingDirectory $app -PassThru
$process.WaitForExit()
exit $process.ExitCode
