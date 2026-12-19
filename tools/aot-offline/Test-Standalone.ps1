#requires -Version 5.1
param(
    [Parameter(Mandatory)] [string] $Exe,
    [Parameter(Mandatory)] [ValidatePattern('^[0-9A-Fa-f]{64}$')] [string] $ExpectedSha256,
    [Parameter(Mandatory)] [string] $ImageRecord,
    [Parameter(Mandatory)] [string] $Report
)
$ErrorActionPreference = 'Stop'

function Get-StreamDigest([IO.Stream] $Stream) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($sha.ComputeHash($Stream)).Replace('-', '') }
    finally { $sha.Dispose() }
}

function Get-RuntimeEvidence {
    $paths = [ordered]@{
        ProgramFiles = "$env:ProgramFiles\dotnet"
        ProgramFilesX86 = "${env:ProgramFiles(x86)}\dotnet"
        User = "$env:USERPROFILE\.dotnet"
        Local = "$env:LOCALAPPDATA\Microsoft\dotnet"
    }
    $variables = foreach ($scope in 'Process','User','Machine') {
        foreach ($name in 'DOTNET_ROOT','DOTNET_ROOT_X64','DOTNET_ROOT_X86','DOTNET_ROOT(x86)') {
            $value = [Environment]::GetEnvironmentVariable($name, $scope)
            if ($value) {
                $paths["$scope/$name"] = $value
                "$scope/$name"
            }
        }
    }
    $keys = foreach ($view in 'Registry64','Registry32') {
        $hive = [Microsoft.Win32.RegistryKey]::OpenBaseKey('LocalMachine', $view)
        try {
            foreach ($arch in 'x64','x86') {
                $key = $hive.OpenSubKey("SOFTWARE\dotnet\Setup\InstalledVersions\$arch")
                if (!$key) { continue }
                $fx = $null
                try {
                    $location = $key.GetValue('InstallLocation')
                    if ($location) { $paths["$view/$arch"] = $location }
                    $fx = $key.OpenSubKey('sharedfx\Microsoft.NETCore.App')
                    $versions = if ($fx) { $fx.GetValueNames() }
                    [ordered]@{ view=$view; arch=$arch; installLocation=[bool]$location; versions=@($versions | Where-Object { $_ }) }
                } finally {
                    if ($fx) { $fx.Dispose() }
                    $key.Dispose()
                }
            }
        } finally { $hive.Dispose() }
    }
    $hostCommand = Get-Command dotnet.exe -CommandType Application -ErrorAction SilentlyContinue
    if ($hostCommand) { $paths['PATH'] = [IO.Path]::GetDirectoryName($hostCommand.Source) }
    $folders = foreach ($label in $paths.Keys) {
        $root = $paths[$label]
        $folder = Join-Path $root 'shared\Microsoft.NETCore.App'
        $versions = if (Test-Path -LiteralPath $folder -PathType Container) {
            Get-ChildItem -LiteralPath $folder -Directory | Select-Object -ExpandProperty Name
        }
        [ordered]@{ root=$label; host=[IO.File]::Exists((Join-Path $root 'dotnet.exe')); versions=@($versions | Where-Object { $_ }) }
    }
    $detected = @(@($folders) + @($keys) | Where-Object { $_ -and $_.versions.Count -gt 0 }).Count -gt 0
    [ordered]@{
        sharedRuntimeObserved=$detected; dotnetOnPath=[bool]$hostCommand
        variables=@($variables | Where-Object { $_ }); folders=@($folders)
        registry=@($keys | Where-Object { $_ })
    }
}

function Invoke-GridCase($Path, $Text, $ExpectedCode, $ExpectedOutput, $ExpectedError) {
    $process = New-Object Diagnostics.Process
    $start = $process.StartInfo
    $start.FileName = $Path
    $start.WorkingDirectory = [IO.Path]::GetDirectoryName($Path)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $start.RedirectStandardOutput = $start.RedirectStandardError = $true
    $started = $false
    try {
        $started = $process.Start()
        if (!$started) { throw 'No child process' }
        $out = $process.StandardOutput.ReadToEndAsync()
        $err = $process.StandardError.ReadToEndAsync()
        $bytes = [Text.Encoding]::UTF8.GetBytes($Text)
        $process.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
        $process.StandardInput.BaseStream.Close()
        if (!$process.WaitForExit(10000)) { throw 'Probe timeout' }
        if (!$out.Wait(2000) -or !$err.Wait(2000)) { throw 'Output timeout' }
        [ordered]@{
            input=$Text; exitCode=$process.ExitCode; stdout=$out.Result; stderr=$err.Result
            matched=($process.ExitCode -eq $ExpectedCode -and
                $out.Result.Replace("`r`n","`n") -ceq $ExpectedOutput -and
                $err.Result.Replace("`r`n","`n") -ceq $ExpectedError)
        }
    } finally {
        try {
            if ($started -and !$process.HasExited) {
                $process.Kill()
                if (!$process.WaitForExit(5000)) { throw 'Unconfirmed probe cleanup' }
            }
        } finally { $process.Dispose() }
    }
}

if (![Environment]::Is64BitProcess -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64') {
    throw 'Windows x64 PowerShell required'
}
$version = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$image = Get-Content -LiteralPath $ImageRecord -Raw -Encoding UTF8 | ConvertFrom-Json
if ([string]::IsNullOrWhiteSpace($image.imageId) -or [string]::IsNullOrWhiteSpace($image.source) -or
    $image.kind -notin 'local-control','fresh-image' -or $image.edition -ne $version.EditionID -or
    $image.build -ne "$($version.CurrentBuildNumber).$($version.UBR)") { throw 'Missing or inconsistent image documentation' }

$source = (Get-Item -LiteralPath $Exe).FullName
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Report)
$record = [ordered]@{
    utc=[DateTime]::UtcNow.ToString('o'); image=$image; architecture=$env:PROCESSOR_ARCHITECTURE
    powerShell=$PSVersionTable.PSVersion.ToString(); runtime=Get-RuntimeEvidence
    expectedSha256=$ExpectedSha256; actualSha256=$null; stagedSha256=$null
    cases=@(); result='ERROR'; gate='AOT-01 OPEN'
}
$file = [IO.File]::Open($destination, 'CreateNew', 'Write', 'None')
$code = 1
try {
    $original = [IO.File]::OpenRead($source)
    try {
        $record.actualSha256 = Get-StreamDigest $original
        if ($record.actualSha256 -ne $ExpectedSha256) {
            $record.result = 'HASH_MISMATCH'
            $code = 2
        } else {
            $directory = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
            $staged = Join-Path $directory 'AL.AotProbe.exe'
            $null = New-Item -ItemType Directory -Path $directory
            try {
                [IO.File]::Copy($source, $staged)
                $lock = [IO.File]::OpenRead($staged)
                try {
                    $record.stagedSha256 = Get-StreamDigest $lock
                    if ($record.stagedSha256 -ne $ExpectedSha256) { throw 'Staged copy mismatch' }
                    $record.cases += Invoke-GridCase $staged '{"Columns":80,"Rows":24}' 0 "cells=1920 overflow=rejected reuse=ok reflection=off`n" ''
                    $record.cases += Invoke-GridCase $staged '{"Columns":0,"Rows":24}' 2 '' "invalid_grid`n"
                } finally { $lock.Dispose() }
            } finally {
                [IO.File]::Delete($staged)
                [IO.Directory]::Delete($directory)
            }
            $record.result = 'CASE_MISMATCH'
            if ($record.cases.Count -eq 2 -and $record.cases[0].matched -and $record.cases[1].matched) {
                $record.result = 'CASES_MATCH'
                $code = 0
            }
        }
    } finally { $original.Dispose() }
} catch {
    $record.failure = $_.Exception.Message
    $code = 1
} finally {
    try {
        $data = [Text.Encoding]::UTF8.GetBytes(($record | ConvertTo-Json -Depth 8) + "`n")
        $file.Write($data, 0, $data.Length)
    } finally { $file.Dispose() }
}
exit $code
