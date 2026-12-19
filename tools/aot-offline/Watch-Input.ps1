#requires -Version 5.1
param([Parameter(Mandatory)] [string] $Probe, [Parameter(Mandatory)] [string] $OutputFile)
$ErrorActionPreference = 'Stop'
$start = New-Object Diagnostics.ProcessStartInfo
$start.FileName = $Probe
$start.Arguments = '--fixture'
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.RedirectStandardInput = $start.RedirectStandardOutput = $start.RedirectStandardError = $true
$process = [Diagnostics.Process]::Start($start)
try {
    $out = $process.StandardOutput.ReadToEndAsync()
    $err = $process.StandardError.ReadToEndAsync()
    $bytes = [Text.Encoding]::UTF8.GetBytes('{"Columns":80,"Rows":24}')
    $process.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
    $process.StandardInput.BaseStream.Close()
    if (!$process.WaitForExit(10000)) { throw 'Diagnostic timed out' }
    [ordered]@{
        codePage = [Console]::InputEncoding.CodePage
        preamble = [BitConverter]::ToString([Console]::InputEncoding.GetPreamble())
        intent = [BitConverter]::ToString($bytes).Replace('-', '')
        stdout = $out.Result
        stderr = $err.Result
        exitCode = $process.ExitCode
    } | ConvertTo-Json | Set-Content -LiteralPath $OutputFile -Encoding UTF8
} finally {
    if (!$process.HasExited) { $process.Kill(); $null = $process.WaitForExit(5000) }
    $process.Dispose()
}
