# Historical observation only. The script never opens a live process.
$ErrorActionPreference = 'Stop'
$base = Join-Path $PSScriptRoot '../..'
$selection = @(
    '^IT-0004/al/containment-0[12]\.json$',
    '^IT-0005/al/(containment-regression|run-01/01-memory|run-02/0[1-8]-[^/]+|detail-01/(0[12]|containment-regression))\.json$',
    '^IT-0007/al/(containment-regression|session|session15|crash-0[1-3])\.json$',
    '^IT-0008/memory/pairs/0[1-6]-[AB]\.json$'
) -join '|'
$items = foreach ($iteration in 'IT-0004/al', 'IT-0005/al', 'IT-0007/al', 'IT-0008/memory/pairs') {
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $base $iteration) -Filter '*.json' -File -Recurse) {
        $relative = [IO.Path]::GetRelativePath($base, $file.FullName).Replace('\', '/')
        if ($relative -notmatch $selection) { continue }
        $run = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
        $identities = @{}
        if ($run.beforeCrash) {
            foreach ($role in 'owner','root','child') {
                $identities[$role] = $run.beforeCrash.$role
            }
        } else {
            if ($run.negative) {
                $identities['denied'] = @{ pid=$run.negative.rootPid; createdFileTime=$run.negative.rootCreatedFileTime }
                $run = $run.positive
            }
            if (!$run.rootCreatedFileTime) { continue }
            $identities['root'] = @{ pid=$run.rootPid; createdFileTime=$run.rootCreatedFileTime }
            $identities['child'] = @{ pid=$run.childPid; createdFileTime=$run.childCreatedFileTime }
        }
        foreach ($role in $identities.Keys) {
            $id = $identities[$role]
            if (!$id.pid -or !$id.createdFileTime) { throw "Missing identity in $relative" }
            [pscustomobject]@{
                pid = [int]$id.pid
                fileTime = [string]$id.createdFileTime
                source = $relative
                role = $role
            }
        }
    }
}
if ($items.Count -ne 62) { throw 'Expected 50 prior and 12 new identities' }
$groups = @($items | Group-Object pid)
$reused = foreach ($group in $groups) {
    if (@($group.Group.fileTime | Sort-Object -Unique).Count -gt 1) {
        $group.Group | Sort-Object fileTime
    }
}
[ordered]@{
    files = @($items.source | Sort-Object -Unique).Count
    pairs = $items.Count
    distinctPids = $groups.Count
    differentCreationTimesForSamePid = @($reused | Where-Object { $null -ne $_ })
} | ConvertTo-Json -Depth 4
