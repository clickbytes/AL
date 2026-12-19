$ErrorActionPreference = 'Stop'
$base = Join-Path $PSScriptRoot '../..'
$inputs = @(
    'IT-0004/al/containment-0[12].json',
    'IT-0005/al/containment-regression.json',
    'IT-0005/al/run-01/01-memory.json',
    'IT-0005/al/run-02/0[1-8]-*.json',
    'IT-0005/al/detail-01/0[12].json',
    'IT-0005/al/detail-01/containment-regression.json',
    'IT-0007/al/containment-regression.json',
    'IT-0007/al/session.json',
    'IT-0007/al/session15.json',
    'IT-0007/al/crash-0[1-3].json'
)

function New-IdentityRecord ($source, $role, $processId, $fileTime) {
    if ($processId -le 0 -or $fileTime -notmatch '^[0-9]+$') {
        throw "Missing process identity in $source"
    }
    [pscustomobject]@{
        Source = $source
        Role = $role
        Pid = [int]$processId
        CreatedFileTime = [string]$fileTime
    }
}

$records = foreach ($pattern in $inputs) {
    $files = @(Get-ChildItem -File -Path (Join-Path $base $pattern) | Sort-Object Name)
    if ($files.Count -eq 0) { throw "No evidence matching $pattern" }
    foreach ($file in $files) {
        $source = [IO.Path]::GetRelativePath($base, $file.FullName).Replace('\', '/')
        $run = Get-Content -Raw -LiteralPath $file.FullName | ConvertFrom-Json
        if ($run.beforeCrash) {
            foreach ($role in 'owner', 'root', 'child') {
                $identity = $run.beforeCrash.$role
                New-IdentityRecord $source $role $identity.pid $identity.createdFileTime
            }
        } else {
            if ($run.negative) {
                New-IdentityRecord $source 'denied' $run.negative.rootPid $run.negative.rootCreatedFileTime
                $run = $run.positive
            }
            New-IdentityRecord $source 'root' $run.rootPid $run.rootCreatedFileTime
            New-IdentityRecord $source 'child' $run.childPid $run.childCreatedFileTime
        }
    }
}

$groups = @($records | Group-Object Pid)
$reused = foreach ($group in $groups) {
    $times = @($group.Group.CreatedFileTime | Sort-Object -Unique)
    if ($times.Count -gt 1) { $group.Group }
}
[ordered]@{
    files = @($records.Source | Sort-Object -Unique).Count
    pairs = $records.Count
    distinctPids = $groups.Count
    differentCreationTimesForSamePid = @($reused | Where-Object { $null -ne $_ })
} | ConvertTo-Json -Depth 4
