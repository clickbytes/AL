[CmdletBinding()]
param(
    [string] $Core,
    [switch] $AuditInputs,
    [switch] $BuildOnly
)

& (Join-Path $PSScriptRoot 'run.ps1') -DebugBuild @PSBoundParameters
exit $LASTEXITCODE
