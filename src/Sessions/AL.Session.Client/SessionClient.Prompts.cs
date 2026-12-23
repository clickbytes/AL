using AL.Session.Contracts;
using AL.Session.Transport;
using global::Modules;

namespace AL.Session.Client;

public sealed partial class SessionClient : IClient<ReadSessionPrompts, TerminalPrompts>
{
    /// <summary>No prompts and no folder when the host is older.</summary>
    public async Task<TerminalPrompts> SendAsync(ReadSessionPrompts request, CancellationToken ct)
    {
        Reply reply;
        try { reply = await control.CallAsync(New("terminal.prompts", request.SessionId), ct); }
        catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.UnknownOp
            or SessionErrorCodes.InvalidSession or SessionErrorCodes.WrongChannel)
        {
            return TerminalPrompts.None;
        }
        var prompts = reply.Prompts ?? throw new InvalidDataException("missing_terminal_prompts");
        if (prompts.Rows is not { Length: <= TerminalPrompts.Limit } rows ||
            prompts.Folder is { Length: > TerminalPrompts.FolderLimit } || prompts.History < 0 ||
            rows.Where((row, i) => row < 0 || i > 0 && row <= rows[i - 1]).Any())
            throw new InvalidDataException("invalid_terminal_prompts");
        return prompts;
    }
}
