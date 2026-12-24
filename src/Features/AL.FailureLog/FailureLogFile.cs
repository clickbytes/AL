using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace AL.FailureLog;

/// <summary>
/// Appends failures to a file that never grows past its limit. An entry holds the time, the build, the operation, the
/// types and the stack. It never holds the message of an exception, because that can contain terminal input, clipboard
/// text or a path of the user.
/// </summary>
public sealed class FailureLogFile(string path, string build, TimeProvider? clock = null, int limit = FailureLogFile.DefaultLimit)
{
    public const int DefaultLimit = 1024 * 1024;
    private const int EntryLimit = 16 * 1024;
    private const int MaximumCauses = 5;
    private static readonly TimeSpan RepeatAfter = TimeSpan.FromMinutes(1);
    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly Lock gate = new();
    private string? last;
    private long lastTime;
    private int repeated;

    public string Path => path;

    /// <summary>The file that holds the older entries.</summary>
    public string PreviousPath => path + ".old";

    /// <summary>Returns false when nothing was written. It never throws, because it runs while something else fails.</summary>
    public bool Write(string operation, Exception failure)
    {
        try
        {
            lock (gate)
            {
                var body = Describe(operation, failure);
                // A failing timer repeats the same entry many times a minute.
                if (body == last && clock.GetElapsedTime(lastTime) < RepeatAfter)
                {
                    repeated++;
                    return false;
                }
                var entry = Entry(body);
                Append(entry);
                (last, lastTime, repeated) = (body, clock.GetTimestamp(), 0);
                return true;
            }
        }
        catch (Exception)
        {
            return false;
        }
    }

    private byte[] Entry(string body)
    {
        var time = clock.GetUtcNow().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        var text = new StringBuilder();
        if (repeated > 0) text.Append(CultureInfo.InvariantCulture, $"The entry above was repeated {repeated} times.\n\n");
        text.Append(CultureInfo.InvariantCulture, $"{time} build {build} process {Environment.ProcessId}\n").Append(body).Append('\n');
        var bytes = Encoding.UTF8.GetBytes(text.ToString());
        return bytes.Length <= Math.Min(EntryLimit, limit) ? bytes : bytes[..Math.Min(EntryLimit, limit)];
    }

    private void Append(byte[] entry)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        // Another process of the same user can write too. It waits for a moment, then gives up its entry.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using (var file = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete))
                {
                    if (file.Length + entry.Length <= limit)
                    {
                        file.Write(entry);
                        file.Flush(flushToDisk: true);
                        return;
                    }
                }
                File.Move(path, PreviousPath, overwrite: true);
            }
            catch (IOException) when (attempt < 5) { Thread.Sleep(20); }
        }
    }

    private static string Describe(string operation, Exception failure)
    {
        var text = new StringBuilder("operation: ").Append(Safe(operation)).Append('\n');
        var cause = failure;
        for (var depth = 0; cause is not null && depth < MaximumCauses; depth++, cause = cause.InnerException)
        {
            if (depth > 0) text.Append("caused by: ");
            text.Append(CultureInfo.InvariantCulture, $"{cause.GetType().FullName} 0x{cause.HResult:X8}\n");
            // Without file information, which would hold paths of the build.
            text.Append(new StackTrace(cause, fNeedFileInfo: false).ToString().ReplaceLineEndings("\n"));
        }
        return text.ToString();
    }

    // An operation can come from a request.
    private static string Safe(string operation) =>
        string.Concat(operation.Take(80).Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or ' ' or '-' or '_' ? c : '?'));
}
