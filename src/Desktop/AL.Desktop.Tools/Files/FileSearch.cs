using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace AL.Desktop;

internal sealed record FileSearchBatch(FileEntry[] Matches, int Visited, int Skipped, string? End = null);

/// <summary>One worker per submitted query. The UI only receives bounded batches of immutable entries.</summary>
internal sealed class FileSearch
{
    internal const int ResultLimit = 1000;
    internal const int ContentLimit = 1024 * 1024;
    private const int VisitLimit = 50000, TotalBytes = 64 * ContentLimit, MaxDepth = 32;
    private readonly Stopwatch elapsed = new();
    private readonly List<FileEntry> pending = [];
    private readonly Stack<(string Path, int Depth)> folders = [];
    private readonly UTF8Encoding utf8 = new(false, true);
    private byte[]? buffer;
    private int visited, skipped, found, read;
    private long delivered;
    private string? end;

    internal void Run(string root, FileQuery query, Action<FileSearchBatch> report, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        elapsed.Start();
        try
        {
            LocalFiles.CheckFolder(root);
            if (string.IsNullOrWhiteSpace(query.Text)) throw new ArgumentException("Enter a search term.");
            var matcher = new FileMatcher(query);
            folders.Push((root, 0));
            while (end is null && folders.TryPop(out var folder))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    LocalFiles.CheckFolder(folder.Path);
                    foreach (var item in LocalFiles.Children(new DirectoryInfo(folder.Path)))
                    {
                        token.ThrowIfCancellationRequested();
                        if (++visited > VisitLimit) { end = "Entry limit"; break; }
                        if (elapsed.Elapsed.TotalSeconds > 20) { end = "Time limit"; break; }
                        try { Check(LocalFiles.Describe(item), folder.Depth, query, matcher, token); }
                        catch (Exception failure) when (Unavailable(failure)) { skipped++; }
                        if (end is not null) break;
                        if (pending.Count >= 100 || elapsed.ElapsedMilliseconds - delivered >= 120) Send(null);
                    }
                }
                catch (Exception failure) when (Unavailable(failure)) { skipped++; }
            }
        }
        catch (RegexMatchTimeoutException) { end = "Pattern timed out"; }
        catch (Exception e) when (e is ArgumentException or NotSupportedException || Unavailable(e)) { end = e.Message; }
        Send(end ?? "Done");

        void Send(string? reason)
        {
            token.ThrowIfCancellationRequested();
            report(new([.. pending], visited, skipped, reason));
            pending.Clear();
            delivered = elapsed.ElapsedMilliseconds;
        }
    }

    private static bool Unavailable(Exception e) => e is IOException or UnauthorizedAccessException or DecoderFallbackException;

    private void Check(FileEntry entry, int depth, FileQuery query, FileMatcher matcher, CancellationToken token)
    {
        if (matcher.Excluded(entry)) return;
        if (entry.IsFolder && query.Subfolders)
        {
            if (depth < MaxDepth && folders.Count < 4096) folders.Push((entry.Path, depth + 1));
            else skipped++;
        }
        if (!matcher.Candidate(entry)) return;
        if (query.Contents)
        {
            var line = FirstLine(entry, matcher, token);
            if (line == 0) return;
            entry = entry with { MatchLine = line };
        }
        pending.Add(entry);
        if (++found >= ResultLimit) end = "Result limit";
    }

    private int FirstLine(FileEntry entry, FileMatcher matcher, CancellationToken token)
    {
        if (entry.Size > ContentLimit) { skipped++; return 0; }
        if (read + entry.Size > TotalBytes) { end = "Read limit"; return 0; }
        LocalFiles.CheckFile(entry.Path);
        using var stream = new FileStream(entry.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length != entry.Size) { skipped++; return 0; }
        buffer ??= new byte[ContentLimit];
        var length = (int)entry.Size;
        for (var start = 0; start < length;)
        {
            token.ThrowIfCancellationRequested();
            var bytes = stream.Read(buffer, start, Math.Min(16384, length - start));
            if (bytes == 0) { skipped++; return 0; }
            start += bytes;
            read += bytes;
        }
        var span = buffer.AsSpan(0, length);
        if (span.Contains((byte)0)) { skipped++; return 0; }
        return matcher.FirstLine(utf8.GetString(span.StartsWith(Encoding.UTF8.Preamble) ? span[3..] : span));
    }
}
