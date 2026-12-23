#Requires -Version 7
<#
.SYNOPSIS
Runs the whole CI of AL on this computer, against a clean copy of one commit.
.DESCRIPTION
Uncommitted files are never tested. AL needs ConPTY, Windows jobs and a desktop, so nothing here runs in a container.
#>
param(
    [string]$Commit = 'HEAD',
    # Adds the Native AOT publication and the Windows regression. The regression opens AL windows for a short time.
    [switch]$Full,
    [string]$Root = ($env:AL_CI_ROOT ? $env:AL_CI_ROOT : 'F:\Build\AL\ci'),
    [string]$Core
)
$ErrorActionPreference = 'Stop'
trap { "CI STOPPED: $_"; exit 1 }
$steps = Join-Path $PSScriptRoot 'tools/ci'
$watch = [Diagnostics.Stopwatch]::StartNew()

# A Git hook sets these for its own repository. Child commands must find theirs.
Get-ChildItem Env:GIT_* | Where-Object Name -in 'GIT_DIR', 'GIT_WORK_TREE', 'GIT_INDEX_FILE', 'GIT_PREFIX', 'GIT_COMMON_DIR' |
    Remove-Item

function Invoke-Git {
    $output = git -c 'safe.directory=*' @args 2>&1
    if ($LASTEXITCODE) { throw "git $($args -join ' ') failed: $($output -join ' ')" }
    $output | Where-Object { $_ -is [string] }
}

$sha = Invoke-Git -C $PSScriptRoot rev-parse --verify "$Commit^{commit}"
$main = Split-Path (Invoke-Git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir)
$drive = Get-PSDrive (Split-Path $Root -Qualifier).TrimEnd(':')
$needed = $Full ? 8GB : 4GB
if ($drive.Free -lt $needed) { throw "CI needs $($needed / 1GB) GB free on $($drive.Name):. Set AL_CI_ROOT to use another drive." }

New-Item -ItemType Directory -Force $Root | Out-Null
try { $lock = [IO.File]::Open("$Root/ci.lock", 'OpenOrCreate', 'ReadWrite', 'None') }
catch [IO.IOException] { throw 'Another CI run is using this folder.' }
try {
    $source = Join-Path $Root 'src'
    $run = Join-Path $Root 'run'
    # Windows keeps a program file in use for a moment after the program of an earlier run has ended.
    for ($attempt = 1; Test-Path $run; $attempt++) {
        try { Remove-Item -Recurse -Force $run }
        catch { if ($attempt -eq 15) { throw } else { Start-Sleep 1 } }
    }
    New-Item -ItemType Directory "$run/tmp", "$run/logs" | Out-Null
    $env:TEMP = $env:TMP = "$run\tmp"

    # One lasting worktree: Git rewrites only changed files, so the next build is incremental and still correct.
    if (!(Test-Path "$source/.git")) {
        Invoke-Git -C $main worktree prune
        Invoke-Git -C $main worktree add --detach $source $sha | Out-Null
    }
    Invoke-Git -C $source checkout --detach --force $sha | Out-Null
    Invoke-Git -C $source clean -ffdx -e artifacts | Out-Null

    $modules = Join-Path $source 'artifacts/dsModuleApps'
    robocopy "$main/artifacts/dsModuleApps" $modules /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw 'ModuleApps is missing under artifacts/dsModuleApps. See docs/guides/build.md.' }
    Push-Location $source
    try { $pin = python -B -c "import sys; sys.path.insert(0, 'tools/r02'); from publish import CORE; print(CORE)" }
    finally { Pop-Location }
    if (!$Core) {
        $Core = Get-ChildItem "$main/artifacts/*/Devolutions.Terminal.Core.dll" |
            Where-Object { (Get-FileHash $_).Hash -eq $pin } | Select-Object -First 1 -ExpandProperty FullName
    }
    if (!$Core -or (Get-FileHash $Core).Hash -ne $pin) {
        throw 'The pinned Devolutions.Terminal.Core.dll was not found. Build once with run.ps1, or pass -Core.'
    }

    "CI $($Full ? 'full' : 'fast') $($sha.Substring(0, 8)) in $Root"
    $jobs = @(
        Start-ThreadJob -Name 'private data' -ArgumentList $steps, $main, $sha -ScriptBlock {
            param($steps, $repository, $sha)
            python -B "$steps/private_data.py" $repository $sha 2>&1
            if ($LASTEXITCODE) { throw 'failed' }
        }
        Start-ThreadJob -Name 'tools and mockups' -ArgumentList $steps, $source -ScriptBlock {
            param($steps, $source)
            & "$steps/scripts.ps1" -Source $source
        }
        Start-ThreadJob -Name 'Windows programs' -ArgumentList $steps, $source, $Root, $run, $Core, $modules -ScriptBlock {
            param($steps, $source, $root, $run, $core, $modules)
            & "$steps/programs.ps1" -Source $source -Out "$root/build" -Logs "$run/logs" -Core $core -Modules $modules
        }
    )
    $failed = @()
    function Complete-Step($job) {
        $output = Receive-Job $job -Wait -ErrorAction SilentlyContinue -ErrorVariable problem
        $good = $job.State -eq 'Completed'
        "$($good ? 'PASS' : 'FAIL') $($job.Name) ($([int]($job.PSEndTime - $job.PSBeginTime).TotalSeconds) s)" | Out-Host
        $output | ForEach-Object { "    $_" } | Out-Host
        if (!$good) { "    $($problem -join ' ')" | Out-Host }
        $good
    }
    foreach ($job in $jobs) { if (!(Complete-Step $job)) { $failed += $job.Name } }

    # Alone at the end: other work on the machine would distort the regression.
    if ($Full -and !$failed) {
        $release = Start-ThreadJob -Name 'Native AOT and Windows regression' -ArgumentList $steps, $source, $run, $Core -ScriptBlock {
            param($steps, $source, $run, $core)
            & "$steps/release.ps1" -Source $source -Run $run -Core $core
        }
        if (!(Complete-Step $release)) { $failed += $release.Name }
    }

    if ($failed) { "CI FAILED: $($failed -join ', '). Logs: $run\logs" }
    else {
        Remove-Item -Recurse -Force "$run/tmp" -ErrorAction Ignore
        "CI PASSED in $([int]$watch.Elapsed.TotalSeconds) s"
    }
}
finally { $lock.Dispose() }
exit ($failed ? 1 : 0)
