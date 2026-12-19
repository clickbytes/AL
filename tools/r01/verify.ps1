#requires -Version 7.0
param(
    [Parameter(Mandatory)] [string] $ModuleAppsRoot,
    [switch] $Full,
    [switch] $Sandbox
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
    throw 'Windows x64 required'
}
$modules = (Resolve-Path -LiteralPath $ModuleAppsRoot).Path
$commit = rtk proxy git -C $modules rev-parse HEAD
if ($LASTEXITCODE -or $commit -ne '287c6d8d5119fabbd9f5cea82de1ad8b17a1ab5e') {
    throw 'Expected the pinned checkout of ModuleApps 0.3.0'
}
$changed = rtk proxy git -C $modules status --porcelain -- platform/Abstractions
if ($LASTEXITCODE -or $changed) { throw 'Review changes in Abstractions' }
$work = Join-Path ([IO.Path]::GetTempPath()) "AL-runtime-$([guid]::NewGuid())"
$null = New-Item -ItemType Directory -Path $work
Write-Output $work

function Invoke-VerifiedCommand {
    rtk proxy @args
    if ($LASTEXITCODE) { throw "Command failed ($LASTEXITCODE): $($args[0])" }
}

Push-Location (Join-Path $PSScriptRoot '../..')
try {
    [xml] $solution = Get-Content -LiteralPath 'AL.slnx' -Raw
    $paths = @{}
    foreach ($entry in $solution.SelectNodes('//Project[@Path]')) {
        $name = [IO.Path]::GetFileNameWithoutExtension($entry.Path)
        if ($paths.ContainsKey($name)) { throw "Ambiguous project in AL.slnx: $name" }
        $paths[$name] = $entry.Path
    }
    foreach ($required in 'AL.Runtime','AL.Composition.Tests','AL.Runtime.Tests') {
        if (!$paths.ContainsKey($required) -or !(Test-Path -LiteralPath $paths[$required] -PathType Leaf)) {
            throw "Missing project in AL.slnx: $required"
        }
    }
    $flags = @('-c', 'Release', "-p:ModuleAppsRoot=$modules")
    foreach ($test in 'AL.Composition.Tests','AL.Runtime.Tests') {
        Invoke-VerifiedCommand dotnet build $paths[$test] @flags --artifacts-path "$work/unit"
        Invoke-VerifiedCommand "$work/unit/bin/$test/release/$test.exe"
    }
    $project = $paths['AL.Runtime']
    Invoke-VerifiedCommand dotnet publish $project @flags -r win-x64 --no-self-contained '-p:PublishAot=false' --artifacts-path "$work/managed"
    foreach ($native in $project,$paths['AL.Runtime.Tests']) {
        Invoke-VerifiedCommand dotnet publish $native @flags -r win-x64 '-p:PublishAot=true' '-p:IlcTreatWarningsAsErrors=true' --artifacts-path "$work/native"
    }
    Invoke-VerifiedCommand "$work/native/publish/AL.Runtime.Tests/release_win-x64/AL.Runtime.Tests.exe"
    $app = 'publish/AL.Runtime/release_win-x64/AL.Runtime.exe'
    $pair = @("$work/managed/$app","$work/native/$app")
    Invoke-VerifiedCommand python -B tests/PublishedAot/verify_runtime.py @pair "$work/cli"
    Invoke-VerifiedCommand python -B tests/Integration/diagnose_ipc.py @pair "$work/cli/manifest.json" "$work/selfcheck.json"
    Invoke-VerifiedCommand python -B tests/Integration/broker_peers.py @pair
    foreach ($exe in $pair) {
        Invoke-VerifiedCommand python -B tests/Integration/interrupt.py $exe
    }
    if ($Full) {
        Invoke-VerifiedCommand "$work/unit/bin/AL.Runtime.Tests/release/AL.Runtime.Tests.exe" --flow
        Invoke-VerifiedCommand "$work/native/publish/AL.Runtime.Tests/release_win-x64/AL.Runtime.Tests.exe" --flow
        Invoke-VerifiedCommand "$work/unit/bin/AL.Runtime.Tests/release/AL.Runtime.Tests.exe" --flow-transport
        Invoke-VerifiedCommand "$work/native/publish/AL.Runtime.Tests/release_win-x64/AL.Runtime.Tests.exe" --flow-transport
        Invoke-VerifiedCommand "$work/unit/bin/AL.Runtime.Tests/release/AL.Runtime.Tests.exe" --buffered-recovery
        Invoke-VerifiedCommand "$work/native/publish/AL.Runtime.Tests/release_win-x64/AL.Runtime.Tests.exe" --buffered-recovery
        Invoke-VerifiedCommand "$work/unit/bin/AL.Runtime.Tests/release/AL.Runtime.Tests.exe" --receiver-checks
        Invoke-VerifiedCommand "$work/native/publish/AL.Runtime.Tests/release_win-x64/AL.Runtime.Tests.exe" --receiver-checks
        Invoke-VerifiedCommand python -B tests/Integration/broker_policy.py @pair
        Invoke-VerifiedCommand python -B tests/Integration/broker_race.py @pair "$work/race"
        Invoke-VerifiedCommand python -B tests/Integration/broker_idle.py @pair "$work/idle"
    }
    if ($Sandbox) {
        Invoke-VerifiedCommand python -B tests/Integration/runtime_sandbox.py $pair[1] "$work/cli/manifest.json" "$work/sandbox"
    }
    Write-Output "Managed $($pair[0])"
    Write-Output "Native $($pair[1])"
}
finally { Pop-Location }
