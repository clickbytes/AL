using System.Text;
using System.Text.Json;
using AL.VtCases;

var cases = new (string Id, string Input, int[] Sizes)[]
{
    ("wide", "A界B", [12]),
    ("combining", "Ae\u0301B", [12]),
    ("astral", "a🐱Z", [12]),
    ("ascii", "abcdefghi", [12, 6, 12]),
    ("mark", "abcde\u0301fghi", [12, 6, 12]),
    ("edge", "abcde界fg", [12, 6, 12]),
    ("wrap", "abcde界fg", [6, 12]),
    ("hard", "abc\r\ndef", [12, 6, 12])
};

foreach (var (id, input, sizes) in cases)
foreach (bool split in new[] { false, true })
{
    using var terminal = new Screen(sizes[0]);
    var bytes = Encoding.UTF8.GetBytes(input);
    if (split)
    {
        for (int i = 0; i < bytes.Length; i++)
            terminal.Feed(bytes.AsSpan(i, 1));
    }
    else terminal.Feed(bytes);

    for (int step = 0; step < sizes.Length; step++)
    {
        if (step > 0) terminal.Resize(sizes[step]);
        var cells = new Slot[terminal.Columns * terminal.Rows];
        for (int y = 0; y < terminal.Rows; y++)
        for (int x = 0; x < terminal.Columns; x++)
            cells[y * terminal.Columns + x] = terminal.Read(x, y);
        var record = new Observation(id, split, step, terminal.Columns, terminal.Rows, terminal.X, terminal.Y, cells);
        Console.WriteLine(JsonSerializer.Serialize(record, SnapshotJson.Default.Observation));
    }
}
