using global::Modules;

namespace AL.Session.Contracts;

[Operation("al.session.create", 1, "Start a shell in the default admission domain.", TimeoutMs = 15000)]
public sealed record CreateShell(string Shell, int Columns, int Rows, int? ScrollbackLines = null)
    : ICommand<SessionInfo>;

[Operation("al.session.create.domain", 1, "Start a shell in a specified admission domain.", TimeoutMs = 15000)]
public sealed record CreateDomainShell(string Shell, int Columns, int Rows, string Domain,
    int? ScrollbackLines = null) : ICommand<SessionInfo>;

[Operation("al.session.create.folder", 1, "Start a shell in a working directory.", TimeoutMs = 15000)]
public sealed record CreateFolderShell(string Shell, int Columns, int Rows, string WorkingDirectory,
    string? Domain = null, int? ScrollbackLines = null) : ICommand<SessionInfo>
{
    public override string ToString() => nameof(CreateFolderShell);
}

[Operation("al.session.create.cli", 1, "Start an approved command-line tool.", TimeoutMs = 15000)]
public sealed record CreateCliSession(CliLaunchRequest Launch, int Columns, int Rows,
    string? Domain = null, int? ScrollbackLines = null) : ICommand<SessionInfo>
{
    public override string ToString() => nameof(CreateCliSession);
}

[Operation("al.session.create.extension", 1, "Start a declared extension session provider.", TimeoutMs = 15000)]
public sealed record CreateProviderSession(ExtensionControl Extension, int Columns, int Rows,
    string? Domain = null, int? ScrollbackLines = null) : ICommand<SessionInfo>
{
    public override string ToString() => nameof(CreateProviderSession);
}
