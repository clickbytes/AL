#Requires -Version 7
<#
.SYNOPSIS
Registers, removes or checks the scheduled task that runs the watcher (tools/ci/watch.py).
.DESCRIPTION
The task runs for the current user and only while that user is signed in, because the regression opens windows.
It has a checkout of its own in the CI folder, which follows main. Nobody works there.
#>
[CmdletBinding(DefaultParameterSetName = 'Show')]
param(
    [Parameter(ParameterSetName = 'Register', Mandatory)][switch]$Register,
    [Parameter(ParameterSetName = 'Unregister', Mandatory)][switch]$Unregister,
    [Parameter(ParameterSetName = 'Show')][switch]$Show,
    [ValidateRange(1, 1440)][int]$EveryMinutes = 15
)
$ErrorActionPreference = 'Stop'
$name = 'AL local CI'

if ($Unregister) {
    Unregister-ScheduledTask -TaskPath '\' -TaskName $name -Confirm:$false
    "Removed the task '$name'."
    return
}

function Invoke-WatcherGit([string]$Directory, [string[]]$Arguments) {
    $safe = $Directory.Replace('\', '/')
    $output = git -c "safe.directory=$safe" -C $Directory @Arguments
    if ($LASTEXITCODE) { throw "Watcher checkout failed at git $($Arguments[0]) in $Directory." }
    $output
}

function Initialize-WatcherCheckout([string]$Repository, [string]$Checkout) {
    $exists = Test-Path -LiteralPath $Checkout
    if ($exists) {
        if (!(Test-Path -LiteralPath "$Checkout/.git" -PathType Leaf)) {
            throw "Expected a linked worktree at $Checkout. Check this folder manually."
        }
        $common = 'rev-parse', '--path-format=absolute', '--git-common-dir'
        if ((Invoke-WatcherGit $Repository $common) -ne (Invoke-WatcherGit $Checkout $common)) {
            throw "The watcher belongs to a different repository. Check $Checkout manually."
        }
        if ((Invoke-WatcherGit $Checkout @('rev-parse', '--abbrev-ref', 'HEAD')) -ne 'HEAD' -or
            (Invoke-WatcherGit $Checkout @('status', '--porcelain'))) {
            throw "The watcher has a branch or local changes. Check $Checkout manually."
        }
    }

    Invoke-WatcherGit $Repository @('fetch', '--quiet', 'origin') | Out-Null
    $target = Invoke-WatcherGit $Repository @('rev-parse', '--verify', 'origin/main^{commit}')
    $script = Invoke-WatcherGit $Repository @('show', "${target}:tools/ci/watch.py")
    if (!($script -match '--status-only')) {
        throw 'Registration requires a reporting-only watcher on origin/main. The checkout has not been changed.'
    }
    if ($exists) {
        Invoke-WatcherGit $Checkout @('checkout', '--quiet', '--detach', $target) | Out-Null
    }
    else {
        # A deleted worktree can still be registered in Git. Never prune unrelated worktrees.
        Invoke-WatcherGit $Repository @('worktree', 'add', '--force', '--detach', $Checkout, $target) | Out-Null
    }
}

function Get-WatcherProblems([string]$Program, [string]$Directory, [string]$Arguments, [string]$Expected) {
    if (!$Program -or !(Test-Path -LiteralPath $Program -PathType Leaf)) { 'Missing Python executable.' }
    if (!$Directory -or !(Test-Path -LiteralPath $Directory -PathType Container)) {
        'Missing watcher working directory.'
    }
    else {
        $script = Join-Path $Directory 'tools/ci/watch.py'
        if (!(Test-Path -LiteralPath $script -PathType Leaf)) { 'Missing watcher script.' }
        elseif (!(Select-String -LiteralPath $script -SimpleMatch '--status-only' -Quiet)) {
            'Checkout does not support reporting-only runs.'
        }
        if (!(Test-Path -LiteralPath "$Directory/ci.ps1" -PathType Leaf)) { 'Missing CI entry point.' }
    }
    if ($Arguments -ne $Expected) { 'Unexpected watcher arguments. Registration needs updating.' }
}

$repository = (Resolve-Path "$PSScriptRoot/../..").Path
$root = & "$repository/ci.ps1" -ShowRoot
$checkout = Join-Path $root 'watcher'
$registered = Get-ScheduledTask -TaskPath '\' -TaskName $name -ErrorAction SilentlyContinue
$expected = "-B `"$checkout\tools\ci\watch.py`" --status-only --root `"$root`" --log"
# pythonw opens no console window.
$python = (Get-Command pythonw.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source

if (!$Register) {
    # Inspect what Windows actually runs. A newly constructed task can hide a broken registration.
    $action = if ($registered.Actions) { $registered.Actions[0] }
    $last = if ($registered) { Get-ScheduledTaskInfo -TaskPath '\' -TaskName $name -ErrorAction SilentlyContinue }
    $program = if ($registered) { $action.Execute } else { $python }
    $directory = if ($registered) { $action.WorkingDirectory } else { $checkout }
    $arguments = if ($registered) { $action.Arguments } else { $expected }
    $problems = @(
        if (!$registered) { 'Task is not registered.' }
        else {
            if ($registered.State -eq 'Disabled') { 'The task is disabled.' }
            if ($registered.Actions.Count -ne 1) { 'Expected exactly one task action.' }
            if (!$registered.Triggers) { 'Missing task trigger.' }
            if ($directory -ne $checkout) { 'Task uses a different CI working directory.' }
        }
        Get-WatcherProblems $program $directory $arguments $expected
    )
    [pscustomobject]@{
        Name              = $name
        Registered        = [bool]$registered
        State             = $registered.State
        LastRun           = $last.LastRunTime
        LastResult        = if ($last) { '0x{0:X8}' -f $last.LastTaskResult }
        Ready             = !$problems.Count
        Problems          = $problems
        Recovery          = if ($problems.Count) { 'Check the CI root and Python installation, then run tools/ci/schedule.ps1 -Register.' }
        Program           = $program
        Arguments         = $arguments
        WorkingDirectory  = $directory
        Every             = if ($registered.Triggers) { $registered.Triggers[0].Repetition.Interval }
        LogonType         = $registered.Principal.LogonType
        RunLevel          = $registered.Principal.RunLevel
        MultipleInstances = $registered.Settings.MultipleInstances
        TimeLimit         = $registered.Settings.ExecutionTimeLimit
        Log               = "$root\watch.log"
    }
    return
}

if ($registered.State -eq 'Running') { throw 'Wait for the current watcher pass to finish.' }
if (!$python) { throw 'Install Python with pythonw.exe on PATH before registering the task.' }
Initialize-WatcherCheckout $repository $checkout
$problems = @(Get-WatcherProblems $python $checkout $expected $expected)
if ($problems.Count) { throw ($problems -join ' ') }
$action = New-ScheduledTaskAction -Execute $python -WorkingDirectory $checkout `
    -Argument $expected
$trigger = New-ScheduledTaskTrigger -Once -At (Get-Date) -RepetitionInterval (New-TimeSpan -Minutes $EveryMinutes)
$principal = New-ScheduledTaskPrincipal -UserId ([Security.Principal.WindowsIdentity]::GetCurrent().Name) `
    -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 2) `
    -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -Priority 5
$task = New-ScheduledTask -Action $action -Trigger $trigger -Principal $principal -Settings $settings `
    -Description 'Tests main and open pull requests of AL and posts commit statuses.'

Register-ScheduledTask -TaskPath '\' -TaskName $name -InputObject $task -Force | Out-Null
"Registered the task '$name', every $EveryMinutes minutes. Output: $root\watch.log"
