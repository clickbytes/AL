param(
    [Parameter(Mandatory)][string]$Root,
    [Parameter(Mandatory)][string]$Core,
    [string]$Modules = "$PWD/artifacts/dsModuleApps"
)
$ErrorActionPreference = 'Stop'
$report = Join-Path $Root 'managed-results.tsv'
if (Test-Path -LiteralPath $report) { throw 'Use a fresh output directory for each candidate.' }
"configuration`tprogram`texit" | Set-Content -LiteralPath $report
if (!(Test-Path -LiteralPath $Core -PathType Leaf)) { throw "Missing pinned Core DLL" }
$projects = @(Get-ChildItem tests/Unit -Filter '*.Tests.csproj' -Recurse | ForEach-Object BaseName) + @('DesktopDpi')
if ($projects.Count -ne 17) { throw "Expected 17 test programs, found $($projects.Count)" }
foreach ($config in 'Debug','Release') {
    $out = Join-Path $Root "managed/$config"
    dotnet build AL.slnx -c $config --artifacts-path $out "-p:CorePath=$Core" "-p:ModuleAppsRoot=$Modules" --disable-build-servers -m:1 --nologo
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    foreach ($project in $projects) {
        $files = @(Get-ChildItem "$out/bin/$project" -Recurse -Filter "$project.exe" -File)
        if ($files.Count -ne 1) { throw "Expected one executable for $config/$project" }
        Push-Location $files[0].DirectoryName
        try {
            & $files[0].FullName
            $code = $LASTEXITCODE
            "$config`t$project`t$code" | Add-Content -LiteralPath $report
            if ($code) { exit $code }
        } finally { Pop-Location }
    }
}
