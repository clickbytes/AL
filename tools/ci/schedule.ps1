#Requires -Version 7
<#
.SYNOPSIS
Registers, removes or shows the scheduled task that runs the watcher (tools/ci/watch.py).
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
    Unregister-ScheduledTask -TaskName $name -Confirm:$false
    "Removed the task '$name'."
    return
}

$repository = (Resolve-Path "$PSScriptRoot/../..").Path
$root = & "$repository/ci.ps1" -ShowRoot
$checkout = Join-Path $root 'watcher'
if ($Register -and !(Test-Path "$checkout/.git")) {
    git -c 'safe.directory=*' -C $repository fetch --quiet origin
    git -c 'safe.directory=*' -C $repository worktree add --detach $checkout origin/main
    if ($LASTEXITCODE) { throw "Could not create the checkout of the watcher: $checkout" }
}
# pythonw opens no console window.
$python = (Get-Command pythonw.exe -CommandType Application | Select-Object -First 1).Source
$action = New-ScheduledTaskAction -Execute $python -WorkingDirectory $checkout `
    -Argument "-B `"$checkout\tools\ci\watch.py`" --root `"$root`" --log"
$trigger = New-ScheduledTaskTrigger -Once -At (Get-Date) -RepetitionInterval (New-TimeSpan -Minutes $EveryMinutes)
$principal = New-ScheduledTaskPrincipal -UserId ([Security.Principal.WindowsIdentity]::GetCurrent().Name) `
    -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 2) `
    -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -Priority 5
$task = New-ScheduledTask -Action $action -Trigger $trigger -Principal $principal -Settings $settings `
    -Description 'Tests main and open pull requests of AL and posts commit statuses.'

if ($Register) {
    Register-ScheduledTask -TaskName $name -InputObject $task -Force | Out-Null
    "Registered the task '$name', every $EveryMinutes minutes. Output: $root\watch.log"
    return
}

$registered = Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue
[pscustomobject]@{
    Name              = $name
    Registered        = [bool]$registered
    Program           = $task.Actions[0].Execute
    Arguments         = $task.Actions[0].Arguments
    WorkingDirectory  = $task.Actions[0].WorkingDirectory
    Every             = $task.Triggers[0].Repetition.Interval
    LogonType         = $task.Principal.LogonType
    RunLevel          = $task.Principal.RunLevel
    MultipleInstances = $task.Settings.MultipleInstances
    TimeLimit         = $task.Settings.ExecutionTimeLimit
    Log               = "$root\watch.log"
} | Format-List
