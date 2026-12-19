# Windows PowerShell 5.1 in the disposable guest only.
$ErrorActionPreference = 'Stop'
if ($PSScriptRoot -ne 'C:\ALSource' -or !(Test-Path -LiteralPath 'C:\ALResult')) {
    throw 'Expected isolated test guest'
}

function Invoke-DesktopCase([string] $Arguments, [string] $Name, [bool] $Sample) {
    $file = "$script:work\$Name.json"
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = "$script:work\AL.Desktop.exe"
    $start.WorkingDirectory = $script:work
    $start.UseShellExecute = $false
    $start.Arguments = "$Arguments $file"
    $before = [Diagnostics.Stopwatch]::GetTimestamp()
    $child = [Diagnostics.Process]::Start($start)
    try {
        $memory = $null
        if ($Sample) {
            Start-Sleep -Milliseconds 850
            $watch = [Diagnostics.Stopwatch]::StartNew()
            while (!(Test-Path -LiteralPath "$file.ready")) {
                if ($child.HasExited -or $watch.Elapsed.TotalSeconds -gt 15) { throw 'Readiness deadline' }
                Start-Sleep -Milliseconds 15
            }
            $child.Refresh()
            $memory = @{
                tick = [Diagnostics.Stopwatch]::GetTimestamp()
                privateBytes = $child.PrivateMemorySize64
                rss = $child.WorkingSet64
            }
        }
        if (!$child.WaitForExit(45000)) { throw 'GUI deadline' }
        if (!(Test-Path -LiteralPath $file)) { throw "No report for $Name" }
        $report = Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json
        if (!$report.Passed -or $child.ExitCode -ne 0) { throw "Desktop case failed at $Name $($report.Error)" }
        if ($Sample -and ($report.ProcessId -ne $child.Id -or $report.Frequency -ne [Diagnostics.Stopwatch]::Frequency -or
            $report.MainTick -lt $before -or $report.ReadyTick -lt $report.MainTick)) { throw 'Timestamp mismatch' }
        return @{before=$before; desktop=$report; memory=$memory; pid=$child.Id; exit=$child.ExitCode}
    } finally {
        if (!$child.HasExited) { $child.Kill() }
        $child.Dispose()
    }
}

try {
    $request = Get-Content -LiteralPath C:\ALSource\request.json -Raw | ConvertFrom-Json
    $env:AL_SESSION_INSTANCE = [guid]::NewGuid().ToString()
    $work = 'C:\ALGuest'
    if (Test-Path -LiteralPath $work) { throw 'Used guest' }
    Copy-Item -LiteralPath 'C:\ALSource\lab' -Destination $work -Recurse
    foreach ($entry in $request.files.PSObject.Properties) {
        if ((Get-FileHash -LiteralPath "$work\$($entry.Name)").Hash -ne $entry.Value) { throw 'Staging mismatch' }
    }
    $result = [ordered]@{
        image = $request.image
        build = [Environment]::OSVersion.Version.ToString()
        instance = $env:AL_SESSION_INSTANCE
        dotnet = [bool](Get-Command dotnet.exe -ErrorAction SilentlyContinue)
        shared = (Test-Path -LiteralPath "$env:ProgramFiles\dotnet\shared\Microsoft.NETCore.App")
        desktop = (Get-FileHash "$work\AL.Desktop.exe").Hash
        owner = (Get-FileHash "$work\AL.SessionHost.exe").Hash
        freq = [Diagnostics.Stopwatch]::Frequency
    }
    if (Get-Process -Name 'AL.SessionHost' -ErrorAction SilentlyContinue) { throw 'Unexpected owner' }
    $result.first = Invoke-DesktopCase '--perf start' 'first' $true
    $hostProcess = @(Get-Process -Name 'AL.SessionHost')
    if ($hostProcess.Count -ne 1) { throw 'Expected one owner' }
    $result.ownerPid = $hostProcess[0].Id
    $result.ownerBirth = $hostProcess[0].StartTime.ToUniversalTime().Ticks
    $result.warm = Invoke-DesktopCase '--perf start' 'warm' $true
    if ($hostProcess[0].HasExited -or @(Get-Process -Name 'AL.SessionHost').Count -ne 1) { throw 'Owner changed' }

    if ($request.full) {
        $result.firstWindow = Invoke-DesktopCase '--lifecycle create' 'create' $false
        $env:AL_TEST_EXPECTED_SESSION = $result.firstWindow.desktop.Session
        Start-Sleep -Milliseconds 4500
        $result.nextWindow = Invoke-DesktopCase '--lifecycle return' 'return' $false
        $result.shells = Invoke-DesktopCase '--probe' 'shells' $false
    }
    if (!$hostProcess[0].WaitForExit(12000)) { throw 'Owner stayed alive' }
    $result.idleExit = $true
    $result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath C:\ALResult\report.json -Encoding UTF8
    'OK' | Set-Content -LiteralPath C:\ALResult\done.txt -Encoding ASCII
} catch {
    $_.Exception.Message | Set-Content -LiteralPath C:\ALResult\error.txt -Encoding UTF8
    exit 1
}
