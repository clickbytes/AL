using AL.Session.Transport;

namespace AL.SessionHost;

internal static class CommandPolicy
{
    internal static string? Check(Request r, bool data)
    {
        if (r.Version != 1) return "unsupported_version";
        if (r.RequestId == default) return "missing_id";
        if (data != (r.Op is "read" or "follow")) return "wrong_channel";
        if ((r.Session == default) != (r.Op is "list" or "create" or "shells")) return "invalid_session";
        if (r.Op is "take" or "write" or "resize" or "close")
        {
            if (r.Epoch <= 0) return "invalid_epoch";
        }
        else if (r.Epoch != 0) return "invalid_epoch";

        if (r.Op is "create" or "resize")
        {
            if (r.Columns is < 1 or > 240 || r.Rows is < 1 or > 100) return "invalid_size";
        }
        else if (r.Columns != 0 || r.Rows != 0) return "unexpected_size";
        if (r.After < -1 || (!data && r.After != -1)) return "invalid_offset";
        return r.Op switch
        {
            "create" => r.Text is { Length: > 0 and <= 24 } ? null : "unsupported_shell",
            "write" => r.Text is { Length: > 0 and <= 16384 } ? null : "invalid_input",
            "shells" or "list" or "read" or "follow" or "attach" or "detach" or "take" or "resize" or "close"
                => r.Text is null ? null : "unexpected_text",
            _ => "unknown_op"
        };
    }
}
