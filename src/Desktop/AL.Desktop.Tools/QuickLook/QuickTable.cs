using System.IO.Compression;
using System.Text;

namespace AL.Desktop;

/// <summary>Small read-only tables. Cells always contain literal text, including formulas and archive names.</summary>
internal sealed record QuickTable(string[][] Rows, string Caption) : QuickDocument(Caption)
{
    internal const int RowLimit = 200;
    private const int ColumnLimit = 24;
    private const int CellLimit = 256;

    internal static QuickTable Delimited(string text, char separator, bool partialInput = false)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false, afterQuote = false, clipped = partialInput;
        int widest = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (rows.Count == RowLimit) { clipped = true; break; }
            var c = text[i];
            if (quoted)
            {
                if (c != '"') Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { Append('"'); i++; }
                else { quoted = false; afterQuote = true; }
            }
            else if (c == separator) FinishCell();
            else if (c is '\r' or '\n')
            {
                FinishRow();
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            }
            else if (afterQuote) throw new InvalidDataException("Expected a delimiter after a quoted field.");
            else if (c == '"')
            {
                if (cell.Length != 0) throw new InvalidDataException("A quoted field must start with a quote.");
                quoted = true;
            }
            else Append(c);
        }
        if (quoted && !partialInput) throw new InvalidDataException("The last quoted field is not closed.");
        if ((!partialInput || rows.Count == 0) && (row.Count > 0 || cell.Length > 0 || afterQuote || quoted)) FinishRow();
        return new(rows.ToArray(), $"{rows.Count} rows · {widest} columns" + (clipped ? " · Partial preview" : ""));

        void Append(char value)
        {
            if (cell.Length < CellLimit) cell.Append(value);
            else { clipped = true; if (cell.Length == CellLimit) cell.Append('…'); }
        }

        void FinishCell()
        {
            if (row.Count < ColumnLimit) row.Add(cell.ToString());
            else clipped = true;
            cell.Clear();
            afterQuote = false;
        }

        void FinishRow()
        {
            FinishCell();
            widest = Math.Max(widest, row.Count);
            rows.Add(row.ToArray());
            row.Clear();
        }
    }

    internal static QuickTable Zip(Stream stream)
    {
        // ZipArchive reads the central directory eagerly. Budget bytes actually read, even for large archives.
        using var limited = new DirectoryStream(stream);
        using var archive = new ZipArchive(limited, ZipArchiveMode.Read, leaveOpen: true);
        var rows = new List<string[]> { new[] { "Name", "Size", "Packed" } };
        foreach (var item in archive.Entries.Take(RowLimit))
        {
            var name = item.FullName.Replace('\r', ' ').Replace('\n', ' ');
            if (name.Length > CellLimit) name = name[..CellLimit] + "…";
            rows.Add([name, $"{item.Length:N0} B", $"{item.CompressedLength:N0} B"]);
        }
        return new(rows.ToArray(), $"ZIP · {archive.Entries.Count} entries" +
            (archive.Entries.Count > RowLimit ? $" · First {RowLimit}" : ""));
    }

    private sealed class DirectoryStream(Stream inner) : Stream
    {
        private int remaining = 1024 * 1024;
        public override bool CanRead => true;
        public override bool CanWrite => false;
        public override bool CanSeek => true;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            if (remaining <= 0) throw new InvalidDataException("The ZIP index exceeds the preview limit.");
            var count = inner.Read(buffer[..Math.Min(buffer.Length, remaining)]);
            remaining -= count;
            return count;
        }
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
