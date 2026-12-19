using System.Text;

namespace AL.PtyProbe;

internal sealed record MemoryMeasurement(int SuccessfulChunks, int FirstError, ulong PeakJobMemoryUsed)
{
    public int ChunkBytes => MemoryLoad.ChunkBytes;
    public long RequestedBytes => (SuccessfulChunks + (FirstError != 0 ? 1L : 0)) * ChunkBytes;

    internal static MemoryMeasurement Read(JobObject job, Capture output)
    {
        output.Expect(":DONE", 0);
        var text = Encoding.ASCII.GetString(output.Snapshot());
        var start = text.IndexOf("AL-MEM:", StringComparison.Ordinal);
        if (start < 0) throw new InvalidDataException("No allocation result");
        var fields = text[start..].Split(':');
        return new(int.Parse(fields[1]), int.Parse(fields[2]), job.Settings().PeakJobMemoryUsed);
    }

    internal void Validate(ulong limit)
    {
        if (SuccessfulChunks < 1 || RequestedBytes > 416L * 1024 * 1024 ||
            FirstError is not (8 or 14 or 1455 or 1816) ||
            PeakJobMemoryUsed > limit || PeakJobMemoryUsed + (ulong)ChunkBytes <= limit)
            throw new InvalidDataException("Memory refusal or peak does not establish a job boundary");
    }
}
