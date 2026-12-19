# Invoked from the staged guest harness with its original EXE lock held.
function Test-BrokerOwner($Path) {
    $id = [Guid]::NewGuid().ToString()
    $status = & $Path broker $id status | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0 -or $status.instance -ne $id -or
        $status.result.protocol -ne 1 -or $status.result.reflection -ne $false -or
        ($status.result.modules.id -join ',') -ne 'al.grid,al.display' -or
        ($status.result.modules.state -join ',') -ne 'running,running') {
        throw 'Status mismatch'
    }
    $owner = [Diagnostics.Process]::GetProcessById($status.ownerPid)
    try {
        $null = $owner.Handle
        if ($owner.HasExited -or $owner.MainModule.FileName -ne $Path) { throw 'Owner mismatch' }
        $measure = '{"columns":80,"rows":24}' | & $Path broker $id measure --generation $status.generation | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0 -or $measure.instance -ne $id -or
            $measure.generation -ne $status.generation -or $measure.ownerPid -ne $status.ownerPid -or
            $measure.requestId -eq $status.requestId -or $measure.result.cells -ne 1920 -or
            $measure.result.displayed -ne 1920) { throw 'Measurement mismatch' }
        if (!$owner.WaitForExit(10000) -or $owner.ExitCode -ne 0) { throw 'Owner exit mismatch' }
        [ordered]@{ status=$status; measure=$measure; exitCode=$owner.ExitCode; imageMatched=$true }
    } finally { $owner.Dispose() }
}
