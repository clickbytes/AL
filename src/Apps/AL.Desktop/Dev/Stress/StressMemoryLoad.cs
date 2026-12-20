using System.Runtime.InteropServices;
namespace AL.Desktop;

// Memory load: committed native blocks with every page written, held until the stop signal, then freed.
internal static class StressMemoryLoad
{
    private const int PageSize = 4096;
    private const int ChunkBytes = 16 << 20;

    internal static void Run(StressSpec spec, StressStop stop)
    {
        var chunks = new List<IntPtr>();
        try
        {
            for (long remaining = (long)spec.Mib << 20; remaining > 0 && !stop.Poll();)
            {
                var size = (int)Math.Min(remaining, ChunkBytes);
                IntPtr block;
                try { block = Marshal.AllocHGlobal(size); }
                catch (OutOfMemoryException) { break; } // a job memory limit ends the growth; keep what was granted
                chunks.Add(block);
                for (var offset = 0; offset < size; offset += PageSize) Marshal.WriteByte(block, offset, 1);
                remaining -= size;
            }
            stop.WaitUntilRequested();
        }
        finally
        {
            foreach (var block in chunks) Marshal.FreeHGlobal(block);
        }
    }
}
