param(
    [Parameter(Mandatory = $true)][string]$Lab,
    [switch]$Domains
)

$ErrorActionPreference = 'Stop'
$labPath = (Resolve-Path -LiteralPath $Lab).Path
$trialRoot = Join-Path ([IO.Path]::GetTempPath()) ('AL-DomainLoad-' + [guid]::NewGuid())
$labCopy = Join-Path $trialRoot 'lab'
$published = Join-Path $trialRoot 'publish'
New-Item -ItemType Directory -Path $trialRoot | Out-Null
Copy-Item -LiteralPath $labPath -Destination $labCopy -Recurse

rtk proxy dotnet publish (Join-Path $PSScriptRoot 'DomainLoad.csproj') -c Release -r win-x64 -p:PublishAot=true -p:IlcTreatWarningsAsErrors=true -o $published
if ($LASTEXITCODE -ne 0) { throw 'DomainLoad AOT publish failed.' }

# Use the existing test-only client role in the isolated lab.
$client = Join-Path $labCopy 'AL.SessionProbe.exe'
Copy-Item -LiteralPath (Join-Path $published 'AL.SessionProbe.exe') -Destination $client
$sha = [Security.Cryptography.SHA256]::Create()
try {
    $hash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($client))).Replace('-', '')
} finally {
    $sha.Dispose()
}
$manifest = Join-Path $labCopy 'session.images'
$pins = @([IO.File]::ReadAllLines($manifest) | Where-Object { -not $_.EndsWith(' AL.SessionProbe.exe') })
if ($pins.Count -ne [IO.File]::ReadAllLines($manifest).Length - 1) { throw 'Expected one lab probe pin.' }
[IO.File]::WriteAllLines($manifest, $pins + "$hash AL.SessionProbe.exe")

$previousInstance = $env:AL_SESSION_INSTANCE
$env:AL_SESSION_INSTANCE = [guid]::NewGuid().ToString()
$arguments = @()
if ($Domains) { $arguments += '--domains' }
try {
    Push-Location -LiteralPath $labCopy
    try {
        rtk proxy $client @arguments | Tee-Object -FilePath (Join-Path $trialRoot 'multiload.log')
        if ($LASTEXITCODE -ne 0) { throw "DomainLoad failed. Trial: $trialRoot" }
    } finally {
        Pop-Location
    }
} finally {
    $env:AL_SESSION_INSTANCE = $previousInstance
    Write-Output "Trial: $trialRoot"
}
