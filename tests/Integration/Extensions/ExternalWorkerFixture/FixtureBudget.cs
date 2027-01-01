using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using AL.Terminal;
using Microsoft.Win32.SafeHandles;

internal static class FixtureBudget
{
    internal static byte[] Run()
    {
        using var callingJob = new SafeFileHandle(IntPtr.Zero, ownsHandle: false);
        if (Native.QueryInformationJobObject(callingJob, Native.JobCpuRateControlInformation,
                out Native.JobCpuRate cpu, (uint)Marshal.SizeOf<Native.JobCpuRate>(), 0) == 0 ||
            Native.QueryInformationJobObject(callingJob, Native.JobExtendedLimitInformation,
                out Native.JobLimits limits, (uint)Marshal.SizeOf<Native.JobLimits>(), 0) == 0)
            throw new Win32Exception();
        if ((cpu.Flags & (Native.JobCpuEnable | Native.JobCpuHardCap)) != (Native.JobCpuEnable | Native.JobCpuHardCap) ||
            (limits.Flags & (Native.JobLimitMemory | Native.JobLimitActiveProcess)) !=
                (Native.JobLimitMemory | Native.JobLimitActiveProcess))
            throw new InvalidOperationException("The budget fixture requires hard limits.");

        var initial = ReadAccounting(callingJob);
        var loadFrom = Environment.TickCount64;
        var stopwatch = Stopwatch.StartNew();
        var working = new byte[4 * 1024 * 1024];
        while (stopwatch.ElapsedMilliseconds < 700)
        {
            for (var index = 0; index < working.Length; index += 4096)
                working[index]++;
        }

        var loadTo = Environment.TickCount64;
        bool memoryDenied;
        try
        {
            var excess = GC.AllocateArray<byte>(72 * 1024 * 1024, pinned: true);
            for (var index = 0; index < excess.Length; index += 4096)
                excess[index] = 1;
            GC.KeepAlive(excess);
            memoryDenied = false;
        }
        catch (OutOfMemoryException) { memoryDenied = true; }

        var accounting = ReadAccounting(callingJob);
        if (Native.QueryInformationJobObject(callingJob, Native.JobExtendedLimitInformation,
                out Native.JobLimits usage, (uint)Marshal.SizeOf<Native.JobLimits>(), 0) == 0)
            throw new Win32Exception();

        if (Native.QueryInformationJobObject(callingJob, Native.JobBasicProcessIdList,
                out Native.FixtureProcessIds ids, (uint)Marshal.SizeOf<Native.FixtureProcessIds>(), 0) == 0)
            throw new Win32Exception();
        var ownPidListed = ids.First == (nuint)Environment.ProcessId || ids.Listed > 1 && ids.Second == (nuint)Environment.ProcessId;
        var childDenied = ChildDenied();
        GC.KeepAlive(working);
        var cpuTicks = accounting.TotalUserTime + accounting.TotalKernelTime - initial.TotalUserTime - initial.TotalKernelTime;
        return Encoding.UTF8.GetBytes(FormattableString.Invariant(
            $"cpu={cpu.Rate} memory={limits.JobMemoryLimit} processes={limits.ActiveProcessLimit} active={accounting.ActiveProcesses} listed={ids.Listed} own_pid={(ownPidListed ? 1 : 0)} cpu_ticks={cpuTicks} peak={usage.PeakJobMemory} mem_denied={(memoryDenied ? 1 : 0)} child_denied={(childDenied ? 1 : 0)} load_from={loadFrom} load_to={loadTo}"));
    }

    private static Native.JobAccounting ReadAccounting(SafeFileHandle callingJob)
    {
        if (Native.QueryInformationJobObject(callingJob, Native.JobBasicAccountingInformation,
                out Native.JobAccounting usage, (uint)Marshal.SizeOf<Native.JobAccounting>(), 0) == 0)
            throw new Win32Exception();
        return usage;
    }

    private static bool ChildDenied()
    {
        var info = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        info.ArgumentList.Add("--budget-child");
        try
        {
            using var child = Process.Start(info) ?? throw new InvalidOperationException("Child process was not created.");
            if (!child.WaitForExit(TimeSpan.FromSeconds(60)))
                throw new TimeoutException("Budget child process did not exit.");
            return false;
        }
        catch (Win32Exception error) when (error.NativeErrorCode is 5 or 1816) { return true; }
    }
}
