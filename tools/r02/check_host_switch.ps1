[CmdletBinding()]
param([Parameter(Mandatory)][string]$Stage)

# Run against a private copy under this checkout. Only close the new window we opened.
$ErrorActionPreference = 'Stop'
if ($env:AL_SESSION_INSTANCE) { throw 'This check requires the default instance of an isolated package.' }
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$source = (Resolve-Path -LiteralPath (Join-Path $Stage 'app')).Path
$work = Join-Path $root ('artifacts\HostSwitch-' + [Guid]::NewGuid().ToString('N'))
$app = Join-Path $work 'app'
$desktop = Join-Path $app 'AL.Desktop.exe'
$manifest = Get-Content -LiteralPath (Join-Path $Stage 'app.json') -Raw | ConvertFrom-Json
New-Item -Path $work -ItemType Directory | Out-Null
Copy-Item -LiteralPath $source -Destination $app -Recurse
foreach ($file in Get-ChildItem -LiteralPath $app -File -Recurse) {
    $relative = $file.FullName.Substring($app.Length+1).Replace('\','/')
    $algorithm = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($file.FullName)
    try { $hash = [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-', '') }
    finally { $stream.Dispose(); $algorithm.Dispose() }
    if ($hash -ne $manifest.$relative) {
        throw "Unexpected file in test package $relative"
    }
}
$owner = Start-Process -FilePath (Join-Path $app 'AL.SessionHost.exe') -WorkingDirectory $app -WindowStyle Hidden -PassThru
Start-Sleep -Milliseconds 400
& (Join-Path $root 'run.ps1') -ReconnectHost $owner.Id -Detach
$limit = [datetime]::UtcNow.AddSeconds(10)
do {
    Start-Sleep -Milliseconds 200
    $window = Get-Process AL.Desktop -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $desktop -and $_.MainWindowHandle -ne 0 }
} until ($window -or [datetime]::UtcNow -gt $limit)
if (@($window).Count -ne 1 -or !$window) { throw 'Expected one Desktop in the private package.' }
try {
    Start-Sleep -Seconds 6
    if ($owner.HasExited) { throw 'Host exited while its Desktop should have been attached.' }
} finally {
    if (!$window.CloseMainWindow() -or !$window.WaitForExit(6000)) { throw 'Window did not close normally.' }
}
if (!$owner.WaitForExit(12000) -or $owner.ExitCode -ne 0) { throw 'Expected idle exit after Desktop closed.' }
'PASS verified launcher, matching Desktop connected beyond idle timeout, graceful client close and host idle exit'
