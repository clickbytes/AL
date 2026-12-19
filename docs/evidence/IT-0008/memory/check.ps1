param([string] $Folder = (Join-Path $PSScriptRoot 'pairs'))

$ErrorActionPreference = 'Stop'
$exits = Get-Content -LiteralPath (Join-Path $Folder 'exit.txt')
$manifestA = Get-Content -LiteralPath (Join-Path $Folder 'A.sha256')
$manifestB = Get-Content -LiteralPath (Join-Path $Folder 'B.sha256')
$changes = @(Compare-Object $manifestA $manifestB)
if ($changes.Count -ne 2 -or @($changes | Where-Object InputObject -notlike '*  ResourceTrial.cs').Count) {
    throw 'Unconfirmed source difference'
}

$index = 0
$rows = foreach ($variant in 'A','B','B','A','A','B') {
    $index++
    $stem = '{0:D2}-{1}' -f $index,$variant
    $limit = if ($variant -eq 'A') { 384MB } else { 320MB }
    $run = Get-Content -Raw -LiteralPath (Join-Path $Folder "$stem.json") | ConvertFrom-Json
    $points = $run.diagnostic.points
    $success = $points[-2]
    $denied = $points[-1]
    $stream = [Text.Encoding]::ASCII.GetString([Convert]::FromBase64String($run.stream))
    $n = $run.memory.successfulChunks
    if ($run.mode -ne 'memory-detail' -or $points.Count -ne ($n + 2) -or $n -le 0 -or
        $run.memory.chunkBytes -ne 8MB -or $run.memory.requestedBytes -gt 416MB -or
        $run.memory.requestedBytes -ne (($n + 1) * 8MB) -or
        $run.memory.firstError -ne $denied.error -or $denied.error -eq 0 -or
        $run.memory.peakJobMemoryUsed -ne $denied.peakJobMemoryUsed -or
        !$stream.Contains("AL-CHILD:$($run.childPid):$($run.childCreatedFileTime):READY") -or
        !$stream.Contains("AL-MEM:$($n):$($denied.error):DONE")) { throw "$stem incomplete memory data" }
    foreach ($i in 0..($points.Count - 1)) {
        if ($points[$i].attempt -ne $i -or ($i -le $n -and $points[$i].error -ne 0) -or
            !$stream.Contains("AL-STEP:$($points[$i].error):$($i):WAIT")) { throw "$stem step $i" }
    }

    foreach ($settings in $run.beforeResume, $run.afterWork) {
        if ($settings.commitBytes -ne $limit -or $settings.cpuRate -ne 500 -or
            !$settings.hardCap -or !$settings.killOnClose -or $settings.maxProcesses -ne 2) {
            throw "$stem inconsistent policy"
        }
    }
    if (!$run.rootMemberBeforeResume -or $run.previousSuspendCount -ne 1 -or
        !$run.childMember -or $run.activeWithChild -ne 2 -or !$run.sameProcesses -or
        $run.rootPid -eq $run.childPid -or !$run.rootCreatedFileTime -or !$run.childCreatedFileTime -or
        $run.rootExitCode -ne 79 -or $run.childExitCode -ne 79 -or $run.activeAfter -ne 0) {
        throw "$stem invalid identity or cleanup"
    }

    $previous = $success.rootPrivateUsage + $success.childPrivateUsage
    $current = $denied.rootPrivateUsage + $denied.childPrivateUsage
    $jump = $denied.peakJobMemoryUsed - $success.peakJobMemoryUsed
    $over = $denied.peakJobMemoryUsed - $limit
    $expectedExit = if ($run.status -eq 'PASS') { 0 } else { 1 }
    if ($exits[$index - 1] -ne "$stem $expectedExit" -or ($over -gt 0 -and $run.status -ne 'FAIL')) {
        throw "$stem inconsistent exit or peak decision"
    }
    [pscustomobject]@{
        sample = $stem
        limitBytes = $limit
        accepted = $n
        error = $denied.error
        privateLastSuccess = $previous
        privateDenial = $current
        remainingLastSuccess = $limit - $previous
        remainingDenial = $limit - $current
        peakJump = $jump
        peakAboveLimit = $over
        status = $run.status
        expectedPattern = ($denied.error -eq 1455 -and $previous -lt $limit -and $current -lt $limit -and
            $jump -ge 7MB -and $jump -le 9MB -and [Math]::Abs($current - $previous) -lt 1MB)
    }
}
$differences = @(
    ($rows[0].accepted - $rows[1].accepted)
    ($rows[3].accepted - $rows[2].accepted)
    ($rows[4].accepted - $rows[5].accepted)
)
[ordered]@{
    samples = $rows
    acceptedDifferenceAminusB = $differences
    withinPrediction = (@($differences | Where-Object { $_ -lt 7 -or $_ -gt 9 }).Count -eq 0)
    allPatternsObserved = (@($rows | Where-Object { !$_.expectedPattern }).Count -eq 0)
} | ConvertTo-Json -Depth 4
