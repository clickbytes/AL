using System.Globalization;
using System.IO;
using System.Text.Json;

namespace AL.PtyProbe;

internal static class PriorIdentity
{
    internal static long? Latest(string path, uint pid, long created)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path),
            new JsonDocumentOptions { AllowDuplicateProperties = false });
        var root = document.RootElement;
        if (root.GetProperty("schema").GetString() != "AL/pid-history/1")
            throw new InvalidDataException("Unknown PID history format");
        long? latest = null;
        foreach (var item in root.GetProperty("entries").EnumerateArray())
        {
            uint id = item.GetProperty("pid").GetUInt32();
            string? text = item.GetProperty("createdFileTime").GetString();
            if (id == 0 || !long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long time)
                || time <= 0 || time.ToString(CultureInfo.InvariantCulture) != text)
                throw new InvalidDataException("Invalid process identity");
            if (id == pid && time < created && (!latest.HasValue || time > latest.Value))
                latest = time;
        }
        return latest;
    }
}
