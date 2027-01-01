"""Exercise the schedule command with a disposable checkout, fake Git and a fake task scheduler."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import unittest

from scratch import folder


FAKES = """
$ErrorActionPreference = 'Stop'
$global:registered = $null
$global:writes = 0
$global:unsafe = $false
$global:failFetch = $false
$global:dirty = $false
$global:checkout = Join-Path $env:AL_CI_ROOT 'watcher'
function Get-Command { [pscustomobject]@{ Source = (Join-Path $PSHOME 'pwsh.exe') } }
function Get-ScheduledTask { $global:registered }
function Get-ScheduledTaskInfo { [pscustomobject]@{ LastTaskResult = 0x8007010B } }
function New-ScheduledTaskAction($Execute, $WorkingDirectory, $Argument) {
    [pscustomobject]@{ Execute = $Execute; WorkingDirectory = $WorkingDirectory; Arguments = $Argument }
}
function New-ScheduledTaskTrigger { [pscustomobject]@{} }
function New-ScheduledTaskPrincipal { [pscustomobject]@{} }
function New-ScheduledTaskSettingsSet { [pscustomobject]@{} }
function New-ScheduledTask($Action, $Trigger) { [pscustomobject]@{ Actions = @($Action); Triggers = @($Trigger) } }
function Register-ScheduledTask($TaskName, $InputObject) {
    $global:writes++
    $global:registered = $InputObject
}
function Unregister-ScheduledTask { throw 'Unexpected task deletion.' }
function git {
    $global:LASTEXITCODE = 0
    switch ($args[4]) {
        fetch { if ($global:failFetch) { $global:LASTEXITCODE = 1 } }
        rev-parse {
            if ($args -contains '--git-common-dir') { 'common' }
            elseif ($args -contains '--abbrev-ref') { 'HEAD' }
            else { '1' * 40 }
        }
        show { if ($global:unsafe) { 'auto-publish' } else { '--status-only' } }
        status { if ($global:dirty) { ' M tracked.py' } }
        worktree {
            if ($args[5] -ne 'add' -or $args[6] -ne '--force' -or $args[7] -ne '--detach' -or
                $args[8] -ne $global:checkout -or $args[9] -ne ('1' * 40)) { throw 'unexpected worktree' }
            New-Item -ItemType Directory -Path "$global:checkout/tools/ci" -Force | Out-Null
            Set-Content -LiteralPath "$global:checkout/.git" -Value 'test'
            Set-Content -LiteralPath "$global:checkout/ci.ps1" -Value 'test'
            Set-Content -LiteralPath "$global:checkout/tools/ci/watch.py" -Value '--status-only'
        }
        default { throw "unexpected git command $args" }
    }
}
function Try-Register {
    try { & ./tools/ci/schedule.ps1 -Register | Out-Null; 'registered' }
    catch { $_.Exception.Message }
}
"""


@unittest.skipUnless(os.name == "nt" and shutil.which("pwsh"), "task registration needs PowerShell 7 on Windows")
class ScheduleTests(unittest.TestCase):
    def invoke(self, script):
        root = folder(self)
        tools = root / "tools" / "ci"
        tools.mkdir(parents=True)
        shutil.copyfile(Path(__file__).with_name("schedule.ps1"), tools / "schedule.ps1")
        (root / "ci.ps1").write_text("param([switch]$ShowRoot)\n$env:AL_CI_ROOT\n")
        done = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", FAKES + script],
                              cwd=root, env=dict(os.environ, AL_CI_ROOT=str(root / "test ci")),
                              capture_output=True, text=True, timeout=30)
        self.assertEqual(done.returncode, 0, done.stdout + done.stderr)
        return json.loads(done.stdout)

    def test_show_uses_the_registered_paths_and_does_not_repair(self):
        result = self.invoke("""
$action = New-ScheduledTaskAction 'absent.exe' 'missing' 'old'
$global:registered = New-ScheduledTask $action 'trigger'
$report = & ./tools/ci/schedule.ps1 -Show
@{ Report = $report; Writes = $global:writes } | ConvertTo-Json -Depth 4
""")
        self.assertEqual(result["Writes"], 0)
        report = result["Report"]
        self.assertFalse(report["Ready"])
        self.assertEqual(report["LastResult"], "0x8007010B")
        self.assertEqual(report["WorkingDirectory"], "missing")
        self.assertIn("Missing watcher working directory.", report["Problems"])
        self.assertIn("Missing Python executable.", report["Problems"])
        self.assertIn("-Register", report["Recovery"])

    def test_incomplete_registration_is_reported_without_constructing_a_task(self):
        report = self.invoke("""
$global:registered = [pscustomobject]@{ State = 'Disabled' }
& ./tools/ci/schedule.ps1 -Show | ConvertTo-Json
""")
        self.assertFalse(report["Ready"])
        self.assertIn("The task is disabled.", report["Problems"])
        self.assertIn("Missing task trigger.", report["Problems"])
        self.assertIn("Expected exactly one task action.", report["Problems"])

    def test_missing_checkout_is_recreated_and_broken_or_dirty_worktrees_are_detected(self):
        result = self.invoke("""
$first = Try-Register
$ready = & ./tools/ci/schedule.ps1 -Show
$global:dirty = $true
$blocked = Try-Register
Remove-Item -LiteralPath "$global:checkout/tools/ci/watch.py"
$broken = & ./tools/ci/schedule.ps1 -Show
@{ First = $first; Ready = $ready; Broken = $broken; Blocked = $blocked; Writes = $global:writes } |
    ConvertTo-Json -Depth 4
""")
        self.assertEqual(result["First"], "registered")
        self.assertTrue(result["Ready"]["Ready"])
        self.assertIn("--status-only", result["Ready"]["Arguments"])
        self.assertIn("local changes", result["Blocked"])
        self.assertIn("Missing watcher script.", result["Broken"]["Problems"])
        self.assertEqual(result["Writes"], 1)

    def test_unreachable_or_auto_publishing_main_leaves_the_task_untouched(self):
        result = self.invoke("""
$global:failFetch = $true
$failure = Try-Register
$global:failFetch = $false
$global:unsafe = $true
$unsafe = Try-Register
@{ Fetch = $failure; Unsafe = $unsafe; Writes = $global:writes; Created = (Test-Path $global:checkout) } |
    ConvertTo-Json
""")
        self.assertIn("git fetch", result["Fetch"])
        self.assertIn("reporting-only", result["Unsafe"])
        self.assertFalse(result["Created"])
        self.assertEqual(result["Writes"], 0)
