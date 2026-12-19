param([Parameter(Mandatory)] [string] $Destination)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if (Test-Path -LiteralPath $Destination) { throw 'Use an unused output directory' }
$output = New-Item -ItemType Directory -Path $Destination
$temp = [IO.Directory]::CreateTempSubdirectory('AL-MemoryPairs-')
$source = Join-Path $PSScriptRoot '../../../../spikes/AL.PtyProbe'
$files = Get-ChildItem -LiteralPath $source -File | Where-Object Extension -in '.cs','.csproj' | Sort-Object Name
$apps = @{}
$hashes = @{}
$before = 'private const uint CommitBytes = 384 * 1024 * 1024;'
$after =  'private const uint CommitBytes = 320 * 1024 * 1024;'

foreach ($variant in 'A','B') {
    $tree = New-Item -ItemType Directory -Path (Join-Path $temp.FullName "$variant/AL.PtyProbe") -Force
    foreach ($file in $files) {
        $original = if ($variant -eq 'A') { $file.FullName } else {
            Join-Path $temp.FullName "A/AL.PtyProbe/$($file.Name)"
        }
        Copy-Item -LiteralPath $original -Destination $tree.FullName
    }
    if ($variant -eq 'B') {
        $path = Join-Path $tree.FullName 'ResourceTrial.cs'
        $content = Get-Content -Raw -LiteralPath $path
        if ([regex]::Matches($content, [regex]::Escape($before)).Count -ne 1) { throw 'Unexpected source' }
        Set-Content -LiteralPath $path -NoNewline -Encoding utf8NoBOM -Value $content.Replace($before, $after)
    }
    $list = foreach ($file in $files) {
        $hash = (Get-FileHash -LiteralPath (Join-Path $tree.FullName $file.Name)).Hash
        if ($variant -eq 'A' -or $file.Name -ne 'ResourceTrial.cs') {
            if ($hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) { throw "Changed $($file.Name)" }
        }
        "$hash  $($file.Name)"
    }
    $list | Set-Content -LiteralPath (Join-Path $output.FullName "$variant.sha256") -Encoding utf8NoBOM
    $artifacts = Join-Path $temp.FullName "$variant/out"
    rtk proxy dotnet publish $tree.FullName -c Release --no-self-contained --artifacts-path $artifacts
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for $variant" }
    $apps[$variant] = Join-Path $artifacts 'publish/AL.PtyProbe/release_win-x64/AL.PtyProbe.exe'
    $hashes[$variant] = (Get-FileHash -LiteralPath ([IO.Path]::ChangeExtension($apps[$variant], 'dll'))).Hash
}

Push-Location -LiteralPath $temp.FullName
try {
    $diff = rtk proxy git -c core.autocrlf=false diff --no-index --no-ext-diff -- A/AL.PtyProbe/ResourceTrial.cs B/AL.PtyProbe/ResourceTrial.cs
    if ($LASTEXITCODE -ne 1 -or @($diff | Where-Object { $_ -match '^[+-]    ' }).Count -ne 2) {
        throw 'Unexpected source difference'
    }
    $diff | Set-Content -LiteralPath (Join-Path $output.FullName 'variant.diff') -Encoding utf8NoBOM
} finally {
    Pop-Location
}

$index = 0
foreach ($variant in 'A','B','B','A','A','B') {
    $index++
    $stem = '{0:D2}-{1}' -f $index,$variant
    $app = $apps[$variant]
    $json = rtk proxy $app --measure memory-detail "$PSHOME/pwsh.exe" | Out-String
    $code = $LASTEXITCODE
    Set-Content -LiteralPath (Join-Path $output.FullName "$stem.json") -Value $json -NoNewline -Encoding utf8NoBOM
    "$stem $code" | Add-Content -LiteralPath (Join-Path $output.FullName 'exit.txt') -Encoding utf8NoBOM
    $run = $json | ConvertFrom-Json
    if ($run.probeSha256 -ne $hashes[$variant] -or $run.rootExitCode -ne 79 -or
        $run.childExitCode -ne 79 -or $run.activeAfter -ne 0) { throw 'Unconfirmed binary or cleanup' }
    Write-Output "$stem $code $($run.status) $($run.memory.successfulChunks) $($run.memory.firstError) $($run.memory.peakJobMemoryUsed)"
}
