#requires -Version 7.0
param(
    [Parameter(Mandatory)] [string] $Exe,
    [Parameter(Mandatory)] [ValidatePattern('^[0-9A-Fa-f]{64}$')] [string] $ExpectedSha256,
    [string] $DiagnosticExe,
    [switch] $Utf8,
    [switch] $PrepareOnly
)
$ErrorActionPreference = 'Stop'
if ((Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash -ne $ExpectedSha256) {
    throw 'EXE hash mismatch'
}
$runId = [guid]::NewGuid().ToString()
$base = Join-Path ([IO.Path]::GetTempPath()) "AL-sandbox-$runId"
$source = New-Item -ItemType Directory -Path "$base\source"
$reports = New-Item -ItemType Directory -Path "$base\reports"
Copy-Item -LiteralPath $Exe -Destination "$source\AL.AotProbe.exe"
Copy-Item -LiteralPath "$PSScriptRoot\Guest.ps1","$PSScriptRoot\Test-Standalone.ps1" -Destination $source.FullName
if ($DiagnosticExe) {
    Copy-Item -LiteralPath $DiagnosticExe -Destination "$source\AL.StdinProbe.exe"
    Copy-Item -LiteralPath "$PSScriptRoot\Watch-Input.ps1" -Destination $source.FullName
}
@{runId=$runId; sha256=$ExpectedSha256; utf8=$Utf8.IsPresent; diagnostic=[bool]$DiagnosticExe} | ConvertTo-Json | Set-Content -LiteralPath "$source\request.json" -Encoding ASCII
$config = "$base\probe.wsb"
$read = [Security.SecurityElement]::Escape($source.FullName)
$write = [Security.SecurityElement]::Escape($reports.FullName)
@"
<Configuration>
  <vGPU>Disable</vGPU>
  <Networking>Disable</Networking>
  <ClipboardRedirection>Disable</ClipboardRedirection>
  <AudioInput>Disable</AudioInput>
  <MappedFolders>
    <MappedFolder><HostFolder>$read</HostFolder><SandboxFolder>C:\ALSource</SandboxFolder><ReadOnly>true</ReadOnly></MappedFolder>
    <MappedFolder><HostFolder>$write</HostFolder><SandboxFolder>C:\ALResult</SandboxFolder><ReadOnly>false</ReadOnly></MappedFolder>
  </MappedFolders>
  <LogonCommand><Command>powershell.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File C:\ALSource\Guest.ps1</Command></LogonCommand>
</Configuration>
"@ | Set-Content -LiteralPath $config -Encoding utf8NoBOM
[void]([xml](Get-Content -LiteralPath $config -Raw))
Write-Output $base
if ($PrepareOnly) { return }
if (Get-Process -Name 'WindowsSandbox*' -ErrorAction SilentlyContinue) {
    throw 'Another Sandbox client exists'
}
$client = Start-Process -FilePath "$env:WINDIR\System32\WindowsSandbox.exe" -WindowStyle Hidden -ArgumentList ('"' + $config + '"') -PassThru
try {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while (!(Test-Path -LiteralPath "$reports\complete.txt")) {
        if (Test-Path -LiteralPath "$reports\failure.txt") { throw 'Guest reported an error' }
        if ($client.HasExited) { throw "Sandbox exited early, code $($client.ExitCode)" }
        if ($timer.Elapsed.TotalSeconds -gt 120) { throw 'Guest deadline exceeded' }
        Start-Sleep -Milliseconds 500
    }
    $data = Get-Content -LiteralPath "$reports\report.json" -Raw | ConvertFrom-Json
    if ((Get-Content -LiteralPath "$reports\complete.txt") -ne '0' -or
        $data.image.imageId -ne $runId -or $data.image.kind -ne 'fresh-image' -or
        $data.result -ne 'CASES_MATCH' -or $data.actualSha256 -ne $ExpectedSha256 -or
        $data.stagedSha256 -ne $ExpectedSha256 -or $data.runtime.sharedRuntimeObserved -ne $false -or
        $data.cases.Count -ne 2 -or $data.cases[0].matched -ne $true -or $data.cases[1].matched -ne $true) {
        throw 'Incomplete evidence. Review the report.'
    }
    Write-Output 'Guest cases match. Review image provenance and environment before approval.'
} finally {
    # Never close a pre-existing guest. Only this process object is held by the test.
    if (!$client.HasExited) {
        $client.Kill($true)
        if (!$client.WaitForExit(10000)) { throw 'Client cleanup unconfirmed' }
    }
    $client.Dispose()
}
