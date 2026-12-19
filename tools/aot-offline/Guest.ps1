#requires -Version 5.1
# Run only in the disposable guest. All output stays in the mapped result directory.
$ErrorActionPreference = 'Stop'
$output = 'C:\ALResult'
$inputFolder = 'C:\ALSource'
try {
    if ($env:USERNAME -ne 'WDAGUtilityAccount') { throw 'Expected a disposable Windows Sandbox guest' }
    $request = Get-Content -LiteralPath "$inputFolder\request.json" -Raw | ConvertFrom-Json
    $version = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $image = [ordered]@{
        imageId = $request.runId
        kind = 'fresh-image'
        edition = $version.EditionID
        build = "$($version.CurrentBuildNumber).$($version.UBR)"
        source = 'Windows Sandbox WSB mapped read-only inputs with disabled networking'
    }
    $image | ConvertTo-Json | Set-Content -LiteralPath "$output\image.json" -Encoding UTF8
    if ($request.diagnostic) {
        & "$inputFolder\Watch-Input.ps1" -Probe "$inputFolder\AL.StdinProbe.exe" -OutputFile "$output\input-default.json"
        & "$inputFolder\Test-Standalone.ps1" -Exe "$inputFolder\AL.AotProbe.exe" -ExpectedSha256 $request.sha256 -ImageRecord "$output\image.json" -Report "$output\default.json"
    }
    if ($request.utf8) { [Console]::InputEncoding = New-Object Text.UTF8Encoding($false) }
    if ($request.diagnostic) {
        & "$inputFolder\Watch-Input.ps1" -Probe "$inputFolder\AL.StdinProbe.exe" -OutputFile "$output\input-after.json"
    }
    & "$inputFolder\Test-Standalone.ps1" -Exe "$inputFolder\AL.AotProbe.exe" -ExpectedSha256 $request.sha256 -ImageRecord "$output\image.json" -Report "$output\report.json"
    $code = $LASTEXITCODE
    Set-Content -LiteralPath "$output\complete.txt" -Value $code -Encoding ASCII
} catch {
    $_.Exception.Message | Set-Content -LiteralPath "$output\failure.txt" -Encoding UTF8
    exit 1
}
