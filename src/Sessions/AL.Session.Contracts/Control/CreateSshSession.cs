namespace AL.Session.Contracts;

[global::Modules.Operation("al.session.create.ssh", 1, "Start an interactive OpenSSH connection.", TimeoutMs = 15000)]
public sealed record CreateSshSession(SshDestination Destination, int Columns, int Rows, string? Domain = null,
    int? ScrollbackLines = null)
    : global::Modules.ICommand<SessionInfo>;
