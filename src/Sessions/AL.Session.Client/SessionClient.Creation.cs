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
            Text = request.Shell, Columns = request.Columns, Rows = request.Rows,
            ScrollbackLines = request.ScrollbackLines
        }, ct));

    public async Task<SessionInfo> SendAsync(CreateDomainShell request, CancellationToken ct) =>
        Info(await control.CallAsync(New("create.domain") with
        {
            Text = request.Shell, Columns = request.Columns, Rows = request.Rows,
            ScrollbackLines = request.ScrollbackLines, Domain = request.Domain
        }, ct));

    public async Task<SessionInfo> SendAsync(CreateFolderShell request, CancellationToken ct) =>
        Info(await control.CallAsync(New("create.folder") with
        {
            Text = request.Shell, Columns = request.Columns, Rows = request.Rows,
            ScrollbackLines = request.ScrollbackLines,
            WorkingDirectory = request.WorkingDirectory, Domain = request.Domain
        }, ct));

    public async Task<SessionInfo> SendAsync(CreateCliSession request, CancellationToken ct) =>
        Info(await control.CallAsync(New("create.cli") with
        {
            Cli = request.Launch, Columns = request.Columns, Rows = request.Rows,
            ScrollbackLines = request.ScrollbackLines, Domain = request.Domain
        }, ct));

    public async Task<SessionInfo> SendAsync(CreateProviderSession request, CancellationToken ct) =>
        Info(await control.CallAsync(New("create.extension") with
        {
            Extension = request.Extension, Columns = request.Columns, Rows = request.Rows,
            ScrollbackLines = request.ScrollbackLines, Domain = request.Domain
        }, ct));

    public async Task<SessionInfo> SendAsync(CreateSshSession request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!SshDestination.IsValidShape(request.Destination)) throw new ArgumentException("Invalid SSH destination.", nameof(request));
        return Info(await control.CallAsync(New("create.ssh") with
        {
            Ssh = request.Destination, Columns = request.Columns, Rows = request.Rows,
            ScrollbackLines = request.ScrollbackLines, Domain = request.Domain
        }, ct));
    }
}
