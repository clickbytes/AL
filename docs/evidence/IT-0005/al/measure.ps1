param(
    [Parameter(Mandatory)] [string] $Probe,
    [Parameter(Mandatory)] [string] $Destination,
    [string] $Shell = "$PSHOME/pwsh.exe"
)

$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Destination) { throw "Use a new evidence directory" }
$output = New-Item -ItemType Directory -Path $Destination
$low = @()
$high = @()
$index = 0
$failed = @()
foreach ($mode in 'memory', 'session', 'cpu5', 'cpu15', 'cpu15', 'cpu5', 'cpu5', 'cpu15') {
    $index++
    $file = Join-Path $output.FullName ("{0:D2}-{1}.json" -f $index, $mode)
    $json = rtk proxy $Probe --measure $mode $Shell | Out-String
    $code = $LASTEXITCODE
    Set-Content -LiteralPath $file -Encoding utf8NoBOM -Value $json -NoNewline
    $run = $json | ConvertFrom-Json
    if ($run.mode -ne $mode -or $code -ne 0 -or $run.status -ne 'PASS') {
        $failed += $mode
        Write-Warning "Probe failed. See $file. Exit $code. $($run.failure)"
        if ($run.mode -ne $mode -or $run.activeAfter -ne 0) { throw 'Cleanup unconfirmed' }
        continue
    }
    if ($mode -eq 'cpu5')  { $low += $run.cpu.meanPercent }
    if ($mode -eq 'cpu15') { $high += $run.cpu.meanPercent }
    Write-Output "$index $mode $($run.status) $($run.cpu.meanPercent)"
}

if ($low.Count -ne 3 -or $high.Count -ne 3) { throw 'CPU comparison incomplete' }
$lowMedian = ($low | Sort-Object)[1]
$highMedian = ($high | Sort-Object)[1]
$gap = $highMedian - $lowMedian
$decision = if ($gap -ge 3) { 'PASS' } else { 'INCONCLUSIVE' }
$summary = [ordered]@{
    lowPercent = $low
    highPercent = $high
    lowMedianPercent = $lowMedian
    highMedianPercent = $highMedian
    differencePoints = $gap
    comparison = $decision
}
$summary | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output.FullName 'comparison.json') -Encoding utf8NoBOM
if ($gap -lt 3) { throw "CPU controls differ by less than 3 percentage points" }
if ($failed.Count -gt 0) { throw "Failed probes: $failed" }
