using AL.Session.Contracts;
using AL.Session.Transport;
using global::Modules;

namespace AL.Session.Client;

public sealed partial class SessionClient :
    IClient<CreateShell, SessionInfo>,
    IClient<CreateDomainShell, SessionInfo>,
    IClient<CreateFolderShell, SessionInfo>,
    IClient<CreateCliSession, SessionInfo>,
    IClient<CreateProviderSession, SessionInfo>,
    IClient<CreateSshSession, SessionInfo>
{
    public async Task<SessionInfo> SendAsync(CreateShell request, CancellationToken ct) =>
        Info(await control.CallAsync(New("create") with
        {
            Text = request.Shell, Columns = request.Columns, Rows = request.Rows
        }, ct));

    public async Task<SessionInfo> SendAsync(CreateDomainShell request, CancellationToken ct) =>
        Info(await control.CallAsync(New("create.domain") with
        {
            Text = request.Shell, Columns = request.Columns, Rows = request.Rows, Domain = request.Domain
        }, ct));

    public async Task<SessionInfo> SendAsync(CreateFolderShell request, CancellationToken ct) =>
        Info(await control.CallAsync(New("create.folder") with
        {
            Text = request.Shell, Columns = request.Columns, Rows = request.Rows,
            WorkingDirectory = request.WorkingDirectory, Domain = request.Domain
        }, ct));

    public async Task<SessionInfo> SendAsync(CreateCliSession request, CancellationToken ct)
    {
        Reply capability;
        try { capability = await control.CallAsync(New("cli.capabilities"), ct); }
        catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.UnknownOp or SessionErrorCodes.InvalidSession)
        {
            throw new InvalidOperationException(SessionErrorCodes.CliUnavailable, failure);
        }
        if (capability.CliVersion != 1) throw new InvalidOperationException(SessionErrorCodes.CliUnavailable);
        return Info(await control.CallAsync(New("create.cli") with
        {
            Cli = request.Launch, Columns = request.Columns, Rows = request.Rows, Domain = request.Domain
        }, ct));
    }

    public async Task<SessionInfo> SendAsync(CreateProviderSession request, CancellationToken ct)
    {
        if (!await SupportsExtensionProvidersAsync(ct)) throw new InvalidOperationException(SessionErrorCodes.ExtensionProviderUnavailable);
        return Info(await control.CallAsync(New("create.extension") with
        {
            Extension = request.Extension, Columns = request.Columns, Rows = request.Rows, Domain = request.Domain
        }, ct));
    }

    public async Task<SessionInfo> SendAsync(CreateSshSession request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!SshDestination.IsValidShape(request.Destination)) throw new ArgumentException("Invalid SSH destination.", nameof(request));
        Reply capability;
        try { capability = await control.CallAsync(New("ssh.capabilities"), ct); }
        catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.UnknownOp or SessionErrorCodes.InvalidSession)
        {
            throw new NotSupportedException("Interactive SSH requires a compatible session host.", failure);
        }
        if (capability.SshVersion != 1) throw new NotSupportedException("Interactive SSH requires a compatible session host.");
        return Info(await control.CallAsync(New("create.ssh") with
        {
            Ssh = request.Destination, Columns = request.Columns, Rows = request.Rows, Domain = request.Domain
        }, ct));
    }
}
