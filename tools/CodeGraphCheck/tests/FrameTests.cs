using AL.IpcProbe;

await FrameTests.RejectsInvalidLengths();
Console.WriteLine("FrameTests.RejectsInvalidLengths OK");

internal static class FrameTests
{
    public static async Task RejectsInvalidLengths()
    {
        await Frames.CheckFailures();
        foreach (byte[] header in new byte[][] { [0, 0, 0, 0], [255, 255, 255, 255] })
        {
            using var invalid = new MemoryStream(header);
            try
            {
                await Frames.Read(invalid, Frames.JsonLimit, default);
                throw new InvalidOperationException("Accepted nonpositive size");
            }
            catch (InvalidDataException ex) when (ex.Message == "frame_size") { }
        }

        using var valid = new MemoryStream();
        byte[] boundary = new byte[Frames.JsonLimit];
        boundary[^1] = 42;
        await Frames.Write(valid, boundary, default);
        valid.Position = 0;
        if (!(await Frames.Read(valid, Frames.JsonLimit, default)).SequenceEqual(boundary))
            throw new InvalidDataException("Boundary frame mismatch");
    }
}
