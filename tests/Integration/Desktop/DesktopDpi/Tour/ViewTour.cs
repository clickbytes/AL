using System.Diagnostics;
using System.Globalization;
using AL.Desktop;
using Avalonia.Threading;

/// <summary>
/// Draws every view into a folder, for the pictures before and after a change. It opens each view of
/// <see cref="TourViewList"/> in a window of its own and runs no check. A view that fails is reported as SKIP.
/// </summary>
internal static class ViewTour
{
    /// <summary>Returns the exit code: 1 when a view was skipped, a failure was reported or the tour did not start.</summary>
    internal static int Run(string directory)
    {
        if (Refusal(directory) is { } refusal)
        {
            Console.WriteLine("View tour: " + refusal);
            return 1;
        }
        var folder = Path.GetFullPath(directory);
        var watch = Stopwatch.StartNew();
        Neutralize();
        var computer = new TourComputer();
        int pictures = 0, skipped = 0;
        foreach (var state in new[] { TourState.Empty, TourState.Live, TourState.Connected })
        {
            var name = state.ToString().ToLowerInvariant();
            var views = TourViewList.Views.Where(view => view.States.HasFlag(state)).ToArray();
            if (state == TourState.Connected && !Prepared(computer))
            {
                skipped += views.Length;
                continue;
            }
            var tables = new TourTables(computer.Hide);
            foreach (var view in views)
            {
                if (Draw(state, view, computer, tables, folder, $"{name}-{view.Group}-{view.Name}")) pictures++;
                else skipped++;
            }
            tables.Write(folder, name);
            if (!Listed(state, computer, Path.Combine(folder, name + "-commands.tsv"))) skipped++;
        }
        var problems = UiFailureReporter.Problems();
        if (problems is not null) Console.WriteLine("Failures were reported: " + problems.ReplaceLineEndings(" "));
        var passed = skipped == 0 && problems is null;
        if (passed) computer.Remove();
        else
            foreach (var kept in computer.Kept()) Console.WriteLine("The data of the tour is kept: " + kept);
        Console.WriteLine($"View tour: {pictures} pictures, {skipped} skipped, {watch.Elapsed.TotalSeconds:0} s, in {folder}");
        return passed ? 0 : 1;
    }

    private static string? Refusal(string directory)
    {
        // Pictures go into public pull requests, so no path in them may name a person.
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (profile.Length > 0 && Path.GetFullPath(TourComputer.Folder)
                .StartsWith(Path.TrimEndingDirectorySeparator(profile) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
            return "TEMP is under the user profile. Set TEMP and TMP to a folder on the build drive, " +
                   @"for example F:\Build\AL\<job>\tmp.";
        return TourFolder.Prepare(directory);
    }

    // The language and the developer mode of this computer stay out of the pictures.
    private static void Neutralize()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        Environment.SetEnvironmentVariable("AL_DEV", null);
        // Store calls finish on another thread; their results must return to the UI thread.
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        TaskScheduler.UnobservedTaskException += (_, failure) =>
        {
            failure.SetObserved();
            UiFailureReporter.ReportUnhandled(failure.Exception, "View tour background task");
        };
    }

    private static bool Prepared(TourComputer computer)
    {
        try
        {
            computer.AddAccounts();
            return true;
        }
        catch (Exception error)
        {
            Skip("connected", error);
            return false;
        }
    }

    // The picture is written only when nothing was reported up to the end of the view's cleanup.
    private static bool Draw(TourState state, TourView view, TourComputer computer, TourTables tables, string folder,
        string full)
    {
        var reported = UiFailureReporter.Ledger.Received;
        try
        {
            byte[] picture;
            TourRows rows;
            using (var scene = TourScene.Open(state, computer))
            {
                view.Show(new TourStage(scene));
                picture = TourCapture.Settle(scene.Surface, () => scene.Loading, computer.Hide);
                rows = tables.Read($"{view.Group}-{view.Name}", scene.Surface);
            }
            var problems = UiFailureReporter.Problems();
            if (UiFailureReporter.Ledger.Received != reported)
                throw new InvalidOperationException("A failure was reported: " + problems);
            File.WriteAllBytes(Path.Combine(folder, full + ".png"), picture);
            tables.Add(rows);
            return true;
        }
        catch (Exception error)
        {
            Skip(full, error);
            var problems = UiFailureReporter.Problems();
            if (UiFailureReporter.Ledger.Received != reported) Console.WriteLine($"  reported by {full}: " +
                problems?.ReplaceLineEndings(" "));
            return false;
        }
    }

    private static bool Listed(TourState state, TourComputer computer, string file)
    {
        try
        {
            TourCommands.Write(state, computer, file);
            return true;
        }
        catch (Exception error)
        {
            Skip(Path.GetFileNameWithoutExtension(file), error);
            return false;
        }
    }

    private static void Skip(string view, Exception error) =>
        Console.WriteLine($"SKIP {view}: {error.GetType().Name}: {error.Message.ReplaceLineEndings(" ")}");
}
