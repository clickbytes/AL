using System.ComponentModel;
using AL.Session.Contracts;
using global::Modules;

namespace AL.SessionHost;

internal sealed partial class SessionDirectory
{
    internal sealed partial class CreationHandler(SessionDirectory owner, Guid client) :
        IHandler<CreateShell, SessionInfo>,
        IHandler<CreateDomainShell, SessionInfo>,
        IHandler<CreateFolderShell, SessionInfo>,
        IHandler<CreateCliSession, SessionInfo>,
        IHandler<CreateSshSession, SessionInfo>,
        IHandler<CreateProviderSession, SessionInfo>
    {
        public Task<SessionInfo> HandleAsync(CreateShell request, CancellationToken ct) =>
            CreateShellAsync(request.Shell, request.Columns, request.Rows, SessionDomainPolicy.Local, null,
                request.ScrollbackLines, ct);

        public Task<SessionInfo> HandleAsync(CreateDomainShell request, CancellationToken ct) =>
            CreateShellAsync(request.Shell, request.Columns, request.Rows, request.Domain, null, request.ScrollbackLines,
                ct);

        public Task<SessionInfo> HandleAsync(CreateFolderShell request, CancellationToken ct) =>
            RecoveryFolder.IsAvailable(request.WorkingDirectory)
                ? CreateShellAsync(request.Shell, request.Columns, request.Rows, request.Domain, request.WorkingDirectory,
                    request.ScrollbackLines, ct)
                : Task.FromException<SessionInfo>(new ModuleError(SessionErrorCodes.InvalidWorkingDirectory));

        private Task<SessionInfo> CreateShellAsync(string shell, int columns, int rows, string? domain, string? folder,
            int? scrollback, CancellationToken ct) =>
            CreateAsync(KnownShells.Parse(shell).Id, domain, async pending =>
            {
                try
                {
                    if (!owner.Provider.Supports(shell)) throw new ModuleError(SessionErrorCodes.UnsupportedShell);
                    pending.Adopt(folder is null
                        ? await owner.Provider.StartAsync(shell, columns, rows, ct, Lines(scrollback))
                        : await owner.Provider.StartInFolderAsync(shell, folder, columns, rows, ct, Lines(scrollback)));
                }
                catch (ArgumentException) when (folder is not null) { throw new ModuleError(SessionErrorCodes.InvalidWorkingDirectory); }
                catch (NotSupportedException) when (folder is not null) { throw new ModuleError(SessionErrorCodes.WorkingDirectoryUnavailable); }
            }, ct);

        public Task<SessionInfo> HandleAsync(CreateCliSession request, CancellationToken ct) =>
            CreateAsync(request.Launch.ProviderId, request.Domain, async pending =>
            {
                var cli = request.Launch;
                try
                {
                    using var approved = CliLaunchPolicy.OpenApprovedExecutable(cli);
                    if (approved is null) throw new ModuleError(SessionErrorCodes.CliApprovalChanged);
                    pending.Adopt(cli.ProviderId == KnownShells.Custom
                        ? await owner.Provider.StartCustomShellAsync(cli.Executable, cli.Arguments,
                            cli.WorkingDirectory, request.Columns, request.Rows, ct, Lines(request.ScrollbackLines))
                        : await owner.Provider.StartCommandAsync(cli.Executable, cli.Arguments,
                            cli.WorkingDirectory, request.Columns, request.Rows, ct, Lines(request.ScrollbackLines)));
                }
                catch (ArgumentException) { throw new ModuleError(SessionErrorCodes.InvalidCliLaunch); }
                catch (NotSupportedException) { throw new ModuleError(SessionErrorCodes.CliUnavailable); }
            }, ct);

        public Task<SessionInfo> HandleAsync(CreateSshSession request, CancellationToken ct) =>
            CreateAsync("ssh", request.Domain, async pending =>
            {
                if (!SshDestination.IsValidShape(request.Destination)) throw new ModuleError(SessionErrorCodes.InvalidCliLaunch);
                var executable = owner.SshExecutable;
                if (executable is null) throw new ModuleError(SessionErrorCodes.CliUnavailable);
                var destination = request.Destination;
                var args = new List<string>(6);
                if (destination.User is not null) { args.Add("-l"); args.Add(destination.User); }
                if (destination.Port is { } port) { args.Add("-p"); args.Add(port.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
                args.Add("--");
                args.Add(destination.Host);
                try
                {
                    pending.Adopt(await owner.Provider.StartSshAsync(executable, args.ToArray(),
                        Environment.SystemDirectory, request.Columns, request.Rows, ct,
                        Lines(request.ScrollbackLines)));
                }
                catch (ArgumentException) { throw new ModuleError(SessionErrorCodes.InvalidCliLaunch); }
                catch (NotSupportedException) { throw new ModuleError(SessionErrorCodes.CliUnavailable); }
            }, ct);

        public Task<SessionInfo> HandleAsync(CreateProviderSession request, CancellationToken ct) =>
            !PreviewFeatures.ExtensionsEnabled
            ? Task.FromException<SessionInfo>(new ModuleError(SessionErrorCodes.ExtensionsDisabled))
            : CreateAsync(request.Extension.CapabilityId!, request.Domain, async pending =>
            {
                var (terminal, failure) = await owner.StartExtensionSessionAsync(request.Extension, request.Columns,
                    request.Rows, Lines(request.ScrollbackLines), ct);
                pending.Adopt(terminal ?? throw new ModuleError(failure ?? SessionErrorCodes.ExtensionProviderUnavailable));
            }, ct);

        private static int Lines(int? scrollback) => scrollback ?? TerminalHistoryPage.Capacity;

        private async Task<SessionInfo> CreateAsync(string label, string? domain, Func<PendingSession, Task> start,
            CancellationToken ct, TerminalJobLimits? limits = null, Guid? profileId = null)
        {
            ct.ThrowIfCancellationRequested();
            await using var pending = new PendingSession(owner, domain ?? SessionDomainPolicy.Local, limits, profileId);
            try { await start(pending); }
            catch (InvalidDataException) { throw new ModuleError(SessionErrorCodes.ConsoleUnavailable); }
            catch (FileNotFoundException) { throw new ModuleError(SessionErrorCodes.ShellUnavailable); }
            catch (Win32Exception) { throw new ModuleError(SessionErrorCodes.ShellStartFailed); }
            // Nothing was published, so whatever else a start throws means that no terminal started.
            catch (Exception failure) when (failure is not ModuleError && !ct.IsCancellationRequested)
            {
                HostFailures.Report("sessions.start", failure);
                throw new ModuleError(SessionErrorCodes.ShellStartFailed);
            }
            return pending.Publish(label, client, ct);
        }
    }
}
