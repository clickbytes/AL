using AL.Desktop;

internal static class FileLocationPreviewChecks
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("al-file-location-");
        try
        {
            var path = Path.Combine(root.FullName, "Program.cs");
            File.WriteAllText(path, string.Join("\r\n", Enumerable.Range(1, 10000).Select(i => $"line {i}")));
            var excerpt = FileLocationPreview.Read(new(path, 5000, 4));
            Check(excerpt.Contains("4999  line 4999") && excerpt.Contains("›    5000  line 5000") &&
                excerpt.Contains("5001  line 5001") && !excerpt.Contains("line 5100"), "numbered context past the plain preview limit");
            Check(FileLocationPreview.Read(new(path, 10000)).Contains("10000  line 10000"), "last line");
            Check(FileLocationPreview.Read(new(path, int.MaxValue)).Contains("outside"), "unavailable line");
            Check(FileLocationPreview.Read(new(path)) == LocalFiles.Preview(path), "plain preview");
            File.WriteAllText(path, new string('a', 100000) + "here" + new string('b', 3000000));
            var clipped = FileLocationPreview.Read(new(path, 1, 100001));
            Check(clipped.Contains("here") && clipped.Length < 400, "column in an oversized line");
            Check(FileLocationPreview.Read(new(path, 2)).Contains("beyond"), "bounded input");
            File.WriteAllBytes(path, [1, 0, 3]);
            Check(FileLocationPreview.Read(new(path, 1)).StartsWith("Binary"), "binary refusal");
            root.Delete(recursive: true);
            Console.WriteLine("PASS numbered file excerpts, column, binary and size limits");
        }
        catch
        {
            Console.Error.WriteLine("File location preview check data kept in " + root.FullName);
            throw;
        }
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException("File location preview check failed for " + label);
    }
}
