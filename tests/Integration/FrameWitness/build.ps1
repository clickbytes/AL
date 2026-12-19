param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw 'Use an empty new build path' }
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Visual Studio C++ tools required' }
Import-Module (Join-Path $vs 'Common7/Tools/Microsoft.VisualStudio.DevShell.dll')
Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64'
New-Item $Out -ItemType Directory | Out-Null
Push-Location $Out
try {
    & cl.exe /nologo /std:c++20 /utf-8 /O2 /EHsc /W4 /MT /Fe:FrameWitness.exe (Join-Path $PSScriptRoot 'Main.cpp') /link user32.lib d3d11.lib windowsapp.lib
    if ($LASTEXITCODE) { throw 'FrameWitness failed to build' }
} finally {
    Pop-Location
}
