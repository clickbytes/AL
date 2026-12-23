using AL.Session.Contracts;
using Devolutions.Terminal.Core;

namespace AL.Terminal;

/// <summary>The OSC 8 links of the visible screen, scanned once for each output offset.</summary>
internal sealed class ScreenLinks(TerminalEngine terminal)
{
    internal const int AddressLimit = 2048;
    internal const int LinkLimit = 500;
    /// <summary>Signals travel with every frame, so their addresses together are bounded too.</summary>
    internal const int TotalLimit = 256 * 1024;
    private TerminalLink[]? links;
    private long scanned = -1;

    internal TerminalLink[]? Read(long offset)
    {
        if (scanned == offset) return links;
        links = Scan();
        scanned = offset;
        return links;
    }

    private TerminalLink[]? Scan()
    {
        List<TerminalLink>? found = null;
        int total = 0;
        for (int y = 0; y < terminal.Rows; y++)
        {
            var row = terminal.Buffer.GetRow(y);
            string? address = null;
            int start = 0;
            // One step past the last column closes the run that ends there.
            for (int x = 0; x <= terminal.Columns; x++)
            {
                if (x < terminal.Columns && row[x].IsWideContinuation) continue;
                var next = x < terminal.Columns ? row[x].HyperlinkUri : null;
                if (string.Equals(next, address, StringComparison.Ordinal)) continue;
                if (address is { Length: > 0 and <= AddressLimit })
                {
                    total += address.Length;
                    if (total > TotalLimit) return found?.ToArray();
                    (found ??= []).Add(new(y, start, x - start, address));
                    if (found.Count == LinkLimit) return found.ToArray();
                }
                address = next;
                start = x;
            }
        }
        return found?.ToArray();
    }
}
