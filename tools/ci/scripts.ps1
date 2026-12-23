# Runs the Python and Node test suites at the same time. Fails when any suite fails.
param([Parameter(Mandatory)][string]$Source)
$ErrorActionPreference = 'Stop'

$suites = @(
    @{ Name = 'release tools'; Path = 'tools/r02'; Command = 'python', '-B', '-m', 'unittest', 'discover', '-s', 'tools/r02' }
    @{ Name = 'CI tools'; Path = 'tools/ci'; Command = 'python', '-B', '-m', 'unittest', 'discover', '-s', 'tools/ci' }
    @{ Name = 'mockups'; Path = 'docs/mockups/tests'; Command = 'node', '--test', 'docs/mockups/tests/regression.cjs' }
)
# An older commit may not have every suite.
$results = $suites | Where-Object { Test-Path (Join-Path $Source $_.Path) } | ForEach-Object -Parallel {
    Set-Location $using:Source
    $program, $arguments = $_.Command
    $output = & $program @arguments 2>&1
    [pscustomobject]@{ Name = $_.Name; Code = $LASTEXITCODE; Output = $output }
}
foreach ($result in $results) {
    "$($result.Name): $($result.Code ? 'failed' : 'passed')"
    if ($result.Code) { $result.Output | Select-Object -Last 30 }
}
if (!$results -or ($results.Code -ne 0)) { throw 'Script tests failed.' }
