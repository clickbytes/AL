using System.Diagnostics;
using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Threading;

/// <summary>
/// Draws every view into a folder, for the pictures before and after a change. It opens each view of
/// <see cref="TourViewList"/> in a window of its own and runs no check. A view that fails is reported as SKIP.
/// </summary>
internal static class ViewTour
{
    /// <summary>Returns the exit code: 1 when a view was skipped.</summary>
    internal static int Run(string directory)
    {
        var folder = Directory.CreateDirectory(directory).FullName;
        var watch = Stopwatch.StartNew();
        // Store calls finish on another thread; their results must return to the UI thread.
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        var computer = new TourComputer();
        int pictures = 0, skipped = 0;
        foreach (var state in new[] { TourState.Empty, TourState.Live, TourState.Connected })
        {
            var name = state.ToString().ToLowerInvariant();
            if (state == TourState.Connected) computer.AddAccounts();
            var tables = new TourTables();
            foreach (var view in TourViewList.Views.Where(view => view.States.HasFlag(state)))
            {
                var full = $"{name}-{view.Group}-{view.Name}";
                var reported = UiFailureReporter.Ledger.Received;
                try
                {
                    using var stage = TourStage.Open(state, computer);
                    view.Show(stage);
                    var picture = TourCapture.Settle(stage.Surface, () => stage.Loading);
                    if (UiFailureReporter.Ledger.Received != reported)
                        throw new InvalidOperationException("A failure was reported: " + UiFailureReporter.Problems());
                    File.WriteAllBytes(Path.Combine(folder, full + ".png"), picture);
                    tables.Add($"{view.Group}-{view.Name}", stage.Surface);
                    pictures++;
                }
                catch (Exception error)
                {
                    skipped++;
                    Console.WriteLine($"SKIP {full}: {error.GetType().Name}: {error.Message.ReplaceLineEndings(" ")}");
                }
            }
            tables.Write(folder, name);
        }
        if (skipped == 0) computer.Remove();
        else Console.WriteLine("The data of the tour is kept: " + computer.Root);
        Console.WriteLine($"View tour: {pictures} pictures, {skipped} skipped, {watch.Elapsed.TotalSeconds:0} s, in {folder}");
        return skipped == 0 ? 0 : 1;
    }
}
