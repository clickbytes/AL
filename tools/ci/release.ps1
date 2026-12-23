# Publishes the Native AOT bundle and runs the Windows regression on it.
param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Run,
    [Parameter(Mandatory)][string]$Core
)
$ErrorActionPreference = 'Stop'
# The linker lookup needs vswhere on PATH, and the publisher needs the trailing separator.
$env:PATH = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer;$env:PATH"
$packages = $env:NUGET_PACKAGES ? $env:NUGET_PACKAGES : (Join-Path $HOME '.nuget\packages')
$env:NUGET_PACKAGES = $packages.TrimEnd('\') + '\'

Push-Location $Source
try {
    python -B tools/r02/publish.py "$Run/stage" --tests --parallel-apps --disable-build-servers --work-dir "$Run/work" --core $Core *> "$Run/logs/publish.log"
    if ($LASTEXITCODE) { Get-Content "$Run/logs/publish.log" -Tail 20; throw 'The publication failed.' }
    python -B tools/r02/regression.py "$Run/stage" "$Run/regression" *> "$Run/logs/regression.log"
    $code = $LASTEXITCODE
}
finally { Pop-Location }
$summary = "$Run/regression/summary.json"
if (Test-Path $summary) {
    $cases = (Get-Content $summary -Raw | ConvertFrom-Json -AsHashtable).tests
    foreach ($name in $cases.Keys) {
        "$name $($cases[$name].status)"
        if ($cases[$name].status -ne 'passed') { Get-Content "$Run/regression/$name/report.txt" -TotalCount 2 -ErrorAction Ignore }
    }
}
if ($code) { throw 'The Windows regression failed.' }
"Published app: $Run\stage\app"
