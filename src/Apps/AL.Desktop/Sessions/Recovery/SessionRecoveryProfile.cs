using System.Security.Cryptography;
using System.Text;
using AL.Session.Contracts;

namespace AL.Desktop;

// One explicit recovery choice per logical session. Never infer arguments from PTY text.
// The agent profile is the account that owns the conversation; an entry without one asks before resuming.
internal sealed record SessionRecoveryProfile(string Folder, string Tool, string Reference, Guid? AgentProfileId = null)
{
    internal static SessionRecoveryProfile Empty => new("", "", "");

    internal string[] Arguments() => Tool switch
    {
        "" when Reference.Length == 0 => [],
        "codex" when Reference.Length == 0 => ["resume"],
        "claude" when Reference.Length == 0 => ["--resume"],
        "codex" when ConversationId() => ["resume", Reference],
        "claude" when ConversationId() => ["--resume", Reference],
        "ssh" when Reference.Length is >= 1 and <= 128 && char.IsAsciiLetterOrDigit(Reference[0]) &&
            Reference.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') => [Reference],
        _ => throw new InvalidDataException("Enter a conversation UUID or a single SSH host alias.")
    };

    private bool ConversationId() => Guid.TryParseExact(Reference, "D", out var id) && id != Guid.Empty &&
        Reference.Length == 36;

    internal void Validate()
    {
        if (this == Empty) return;
        if (!RecoveryFolder.IsAvailable(Folder))
            throw new InvalidDataException("Choose an existing folder on a local fixed drive without redirects.");
        _ = Arguments();
        CheckAccount();
    }

    private void CheckAccount()
    {
        if (AgentProfileId is { } id && (id == Guid.Empty || !RecoveryAccounts.Uses(Tool)))
            throw new InvalidDataException("Only an agent tool can have an account.");
    }

    internal byte[]? Protect(Guid session)
    {
        Validate();
        if (this == Empty) return null;
        var bytes = Encoding.UTF8.GetBytes($"AL2\n{session:D}\n{Folder}\n{Tool}\n{Reference}\n{AgentProfileId?.ToString("D")}");
        try { return ArchiveProtection.Transform(bytes, true); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    internal static SessionRecoveryProfile Read(Guid session)
    {
        var data = WorkspaceStorage.Recovery().Load(session);
        return data is null ? Empty : Decode(session, data);
    }

    internal static SessionRecoveryProfile Decode(Guid session, byte[] data)
    {
        var plain = ArchiveProtection.Transform(data, false);
        try
        {
            var fields = Encoding.UTF8.GetString(plain).Split('\n');
            var version = (fields.Length, fields[0]) switch { (5, "AL1") => 1, (6, "AL2") => 2, _ => 0 };
            if (version == 0 || fields[1] != session.ToString("D") || fields[2].Any(char.IsControl))
                throw new InvalidDataException("Invalid recovery profile.");
            Guid? account = null;
            if (version == 2 && fields[5].Length > 0)
                account = Guid.TryParseExact(fields[5], "D", out var id)
                    ? id : throw new InvalidDataException("Invalid recovery profile.");
            var profile = new SessionRecoveryProfile(fields[2], fields[3], fields[4], account);
            _ = profile.Arguments();
            profile.CheckAccount();
            return profile;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
}
