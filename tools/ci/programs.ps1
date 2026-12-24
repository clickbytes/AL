# Builds the solution and runs every test program in Debug and Release. Fails when any program fails.
param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$Logs,
    [Parameter(Mandatory)][string]$Core,
    [Parameter(Mandatory)][string]$Modules
)
$ErrorActionPreference = 'Stop'

# Git Bash starts its children with Ctrl+C ignored, and they pass that on. The terminal tests need Ctrl+C.
Add-Type -Namespace AlCi -Name Console -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
public static extern bool SetConsoleCtrlHandler(System.IntPtr handler, bool add);
[System.Runtime.InteropServices.DllImport("kernel32.dll")]
public static extern uint SetErrorMode(uint mode);
'@
[void][AlCi.Console]::SetConsoleCtrlHandler([IntPtr]::Zero, $false)

# A test starts a damaged program. Under the default error mode, as in a scheduled task, Windows shows a dialog and
# the start waits for someone to close it. Children inherit this mode.
[void][AlCi.Console]::SetErrorMode(0x8003)

$names = @(Get-ChildItem "$Source/tests/Unit" -Filter '*.Tests.csproj' -Recurse | ForEach-Object BaseName) + 'DesktopDpi'
if ($names.Count -lt 2) { throw 'No test programs were found.' }

$builds = foreach ($config in 'Debug', 'Release') {
    Start-ThreadJob -ArgumentList $config, $Source, $Out, $Logs, $Core, $Modules -ScriptBlock {
        param($config, $source, $out, $logs, $core, $modules)
        dotnet build "$source/AL.slnx" -c $config --artifacts-path "$out/$config" "-p:CorePath=$core" "-p:ModuleAppsRoot=$modules" --disable-build-servers -m:4 --nologo -v q *> "$logs/build-$config.log"
        if ($LASTEXITCODE) {
            Select-String "$logs/build-$config.log" -Pattern ': error ' | Select-Object -First 10 -ExpandProperty Line
            throw "The $config build failed."
        }
    }
}
$builds | Receive-Job -Wait

$programs = foreach ($config in 'Debug', 'Release') {
    foreach ($name in $names) {
        $found = @(Get-ChildItem "$Out/$config/bin/$name" -Recurse -Filter "$name.exe")
        if ($found.Count -ne 1) { throw "Expected one executable for $config/$name, found $($found.Count)." }
        [pscustomobject]@{ Label = "$config $name"; File = $found[0].FullName; Log = "$Logs/$config-$name.log" }
    }
}
$results = $programs | ForEach-Object -ThrottleLimit 5 -Parallel {
    $info = [Diagnostics.ProcessStartInfo]::new($_.File)
    $info.WorkingDirectory = Split-Path $_.File
    $info.RedirectStandardOutput = $info.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($info)
    $errors = $process.StandardError.ReadToEndAsync()
    $text = $process.StandardOutput.ReadToEndAsync()
    $late = !$process.WaitForExit(300000)
    if ($late) { $process.Kill($true) }
    # A process that the program left behind can keep the output open after the program has ended.
    $read = [Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]($text, $errors), 60000)
    ($read ? $text.Result + $errors.Result : 'The program left a process that keeps its output open.') | Set-Content $_.Log
    $code = $late ? 'timeout' : $read ? $process.ExitCode : 'output left open'
    [pscustomobject]@{ Label = $_.Label; Code = $code; Log = $_.Log }
}
$bad = @($results | Where-Object Code -ne 0 | Sort-Object Label)
"$($results.Count - $bad.Count) of $($results.Count) programs passed"
foreach ($item in $bad) {
    "$($item.Label): exit $($item.Code)"
    Get-Content $item.Log -Tail 12
}
if ($bad) { throw 'Test programs failed.' }
