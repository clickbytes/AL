namespace AL.PtyProbe;

internal sealed record ParentSample(ulong PrivateBytes, JobUsage Usage);

internal static class ParentLoad
{
    internal static ParentSample Sample(JobObject job, ProcessLease parent)
    {
        if (job.Active() != 1 || !job.Contains(parent) || parent.Exited(0))
            throw new InvalidDataException("Unexpected tree during parent calibration");
        return new(MemoryDiagnostic.PrivateBytes(parent), job.Sample());
    }

    internal static string Command(string variant, int maximum)
    {
        string probe = Environment.ProcessPath!.Replace("'", "''");
        int extra = variant == "B" ? 1 : 0;
        return "-NoLogo -NoProfile -NonInteractive -Command \"" +
            $"$ErrorActionPreference='Stop'; $extra={extra}; " +
            "$source=[byte[]]::new(1048576); " +
            "$scratch=[Runtime.InteropServices.Marshal]::AllocHGlobal(1048576); " +
            "function Write-ProbeRegion($ptr,$stride) { for($i=0;$i -lt 32;$i++) { " +
            "[Runtime.InteropServices.Marshal]::Copy($source,0,[IntPtr]::Add($ptr,($i*$stride)),1048576) } }; " +
            "Write-ProbeRegion $scratch 0; " +
            "[Console]::WriteLine('AL-PARENT-WARMED'); " +
            "if([Console]::ReadKey($true).KeyChar -ne 'h'){exit 21}; " +
            "$held=$scratch; if($extra){$held=[Runtime.InteropServices.Marshal]::AllocHGlobal(33554432)}; " +
            "Write-ProbeRegion $held ($extra*1048576); " +
            "[Console]::WriteLine('AL-PARENT-HELD'); " +
            "if([Console]::ReadKey($true).KeyChar -ne 'p'){exit 22}; " +
            $"& '{probe}' --allocate {maximum}\"";
    }
}
