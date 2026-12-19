namespace AL.PtyProbe;

internal static class Owner
{
    internal static async Task Run(string shell, bool brief)
    {
        using var owner = ProcessLease.Observe((uint)Environment.ProcessId);
        using var pty = new ConPty(90, 24);
        using var job = new JobObject(2);
        job.Apply(500, 384 * 1024 * 1024);
        using var root = pty.LaunchSuspended(shell, ControlledScript.ChildOnly("worker"));
        var result = job.Assign(root.Lease, queryOnly: false);
        if (!result.Success) throw new System.ComponentModel.Win32Exception(result.Error);
        ProcessLease? child = null;
        bool confirmed = false;
        try
        {
            var settings = job.Settings();
            if (settings is not { CpuRate: 500, CommitBytes: 402653184, KillOnClose: true,
                MaxProcesses: 2, HardCap: true } || !job.Contains(root.Lease) || job.Active() != 1)
                throw new InvalidDataException("Admission");
            Schedule.Record("admit", new { Process = Identity.Of(root.Lease), Settings = settings });
            if (root.Resume() != 1) throw new InvalidDataException("Suspend count");
            var id = ControlledScript.ReadChild(pty.Output);
            child = ProcessLease.Observe(id.Pid);
            Guid session = Guid.NewGuid();
            Descriptor Verify()
            {
                if (child.Pid == root.Pid || child.CreatedFileTime != id.Created ||
                    !job.Contains(child) || !job.Contains(root.Lease) || job.Active() != 2 ||
                    root.Lease.Exited(0) || child.Exited(0))
                    throw new InvalidDataException("Session membership");
                return new(session, 1, Identity.Of(owner), Identity.Of(root.Lease), Identity.Of(child));
            }
            var descriptor = Verify();
            confirmed = true;
            Schedule.Record("session", new { Reference = descriptor, Brief = brief });
            pty.Send("g");
            pty.Output.WaitPast(0);
            await new Schedule(pty, Verify).Run(brief);
        }
        finally
        {
            using (child)
            {
                JobSettings? policy = null;
                string? diagnostic = null;
                try { policy = job.Settings(); }
                catch (Exception ex) { diagnostic = ex.GetType().Name; }
                finally { job.Stop(79); }
                uint exit = root.WaitForExit();
                uint? other = confirmed ? child!.WaitForExit() : null;
                var count = job.WaitForEmpty();
                Schedule.Record("stop", new { Root = exit, Child = other, Active = count,
                    Owner = Identity.Of(owner), Policy = policy, Diagnostic = diagnostic, Bytes = pty.Output.Length });
                if (diagnostic != null || exit != 79 || other != 79 || count != 0) throw new InvalidDataException("Unconfirmed cleanup");
            }
        }
    }
}
