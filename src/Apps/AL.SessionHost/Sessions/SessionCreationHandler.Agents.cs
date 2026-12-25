using AL.Session.Contracts;
using global::Modules;

namespace AL.SessionHost;

internal sealed partial class SessionDirectory
{
    internal sealed partial class CreationHandler :
        IHandler<CreateAgentSession, SessionInfo>,
        IHandler<CreateAgentShell, SessionInfo>
    {
        public Task<SessionInfo> HandleAsync(CreateAgentSession request, CancellationToken ct) =>
            CreateAsync(request.Executable.ProviderId, request.Domain, async pending =>
            {
                var cli = request.Executable;
                var agent = owner.Agents.Bind(request.ProfileId);
                if (cli.ProviderId != agent.Adapter.Id) throw new ModuleError(SessionErrorCodes.AgentExecutableMismatch);
                var created = request.Start == AgentStartMode.New ? Guid.NewGuid() : (Guid?)null;
                var arguments = AgentLaunchPolicy.Arguments(agent.Adapter, request.Start, request.ConversationId, created);
                try
                {
                    using var approved = CliLaunchPolicy.OpenApprovedExecutable(cli);
                    if (approved is null) throw new ModuleError(SessionErrorCodes.CliApprovalChanged);
                    pending.Adopt(await owner.Provider.StartAgentAsync(cli.Executable, arguments, cli.WorkingDirectory,
                        agent.Context, request.Columns, request.Rows, ct, Lines(request.ScrollbackLines)));
                    if (request.Start != AgentStartMode.SignIn)
                        pending.Run = AgentRunStart.For(agent, request, created);
                }
                catch (ArgumentException) { throw new ModuleError(SessionErrorCodes.InvalidCliLaunch); }
                catch (NotSupportedException) { throw new ModuleError(SessionErrorCodes.CliUnavailable); }
            }, ct, TerminalJobLimits.Agent, request.ProfileId);

        public Task<SessionInfo> HandleAsync(CreateAgentShell request, CancellationToken ct)
        {
            // Never with the user's startup files: they run last and could replace the folder of the account.
            var shell = KnownShells.Parse(request.Shell).Id;
            return CreateAsync(shell, request.Domain, async pending =>
            {
                var folder = request.WorkingDirectory;
                if (folder is not null && !RecoveryFolder.IsAvailable(folder))
                    throw new ModuleError(SessionErrorCodes.InvalidWorkingDirectory);
                if (!owner.Provider.Supports(request.Shell)) throw new ModuleError(SessionErrorCodes.UnsupportedShell);
                // A CLI in a shell that the account cannot reach would silently use another login.
                if (KnownShells.Find(shell) is { UsesAccounts: false })
                    throw new ModuleError(SessionErrorCodes.UnsupportedShell);
                var agent = owner.Agents.Bind(request.ProfileId);
                try
                {
                    pending.Adopt(await owner.Provider.StartProfileShellAsync(shell, folder, agent.Context,
                        request.Columns, request.Rows, ct, Lines(request.ScrollbackLines)));
                }
                catch (ArgumentException) when (folder is not null) { throw new ModuleError(SessionErrorCodes.InvalidWorkingDirectory); }
                catch (NotSupportedException) { throw new ModuleError(SessionErrorCodes.CliUnavailable); }
            }, ct, TerminalJobLimits.Agent, request.ProfileId);
        }
    }
}
