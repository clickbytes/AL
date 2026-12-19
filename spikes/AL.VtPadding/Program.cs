using System.Text;
using System.Text.Json;
using Devolutions.Terminal.Core;

var options = new JsonSerializerOptions { IncludeFields = true };
foreach (string text in new[] { "abcde界fg", "abcde 界fg" })
{
    using var engine = new TerminalEngine(12, 5);
    byte[] bytes = Encoding.UTF8.GetBytes(text);
    engine.Feed(bytes);
    Observe("original");
    engine.Resize(6, 5);
    Observe("narrow");
    engine.Resize(12, 5);
    Observe("restored");

    void Observe(string step)
    {
        var buffer = engine.Buffer;
        var snapshot = engine.CreateSnapshot(includeHistory: true);
        if (buffer.HistoryCount != 0 || snapshot.Buffer.Lines.Count != engine.Rows)
            throw new InvalidDataException("This comparison expects no history.");
        for (int y = 0; y < engine.Rows; y++)
        {
            var live = buffer.GetRow(y);
            var saved = snapshot.Buffer.Lines[y].Cells;
            if (live.Length != engine.Columns || saved.Count != engine.Columns)
                throw new InvalidDataException("Unexpected row length.");
            for (int x = 0; x < engine.Columns; x++)
            {
                if (JsonSerializer.Serialize(live[x], options) != JsonSerializer.Serialize(saved[x], options))
                    throw new InvalidDataException($"Live cell differs from snapshot at ({x},{y}).");
            }
        }
        var state = new { engine.CursorX, engine.CursorY, visible = buffer.GetVisibleText(), buffer, snapshot };
        Console.WriteLine(JsonSerializer.Serialize(new { text, hex = Convert.ToHexString(bytes), step, state }, options));
    }
}
