using System.Diagnostics;
using static Installations;

/// <summary>The image path of a peer, for the ways an installation can be reached.</summary>
internal static class PeerImageChecks
{
    internal static async Task RunAsync()
    {
        using var folders = new Installations();
        await CurrentNameAsync(folders);
        await OtherFormsAsync(folders);
        await LongPathAsync(folders);
        folders.Passed();
    }

    private static async Task CurrentNameAsync(Installations folders)
    {
        foreach (bool hostSide in new[] { false, true })
        {
            string name = hostSide ? Host : Desktop;
            string directory = folders.Add($"moved-{hostSide}", name);
            Pin(directory, name);
            string image = Path.Combine(directory, name);
            string answer = await AdmitAsync(image, hostSide, Authenticator(directory), _ =>
            {
                File.Move(image, image + ".old");
                File.Copy(Environment.ProcessPath!, image);
            });
            Require(Unknown, answer, $"{name} runs from a file that has another name now");
        }
        Console.WriteLine("PASS a peer is judged by the name its image file has now");
    }

    private static async Task OtherFormsAsync(Installations folders)
    {
        string real = folders.Add("Installed Product", Desktop, Host);
        Pin(real, Desktop, Host);
        await ThroughJunctionAsync(folders, real, async junction =>
        {
            await BothSidesAsync(junction, junction, "started through a junction");
            await BothSidesAsync(real, junction, "the installation is named through a junction");
            await BothSidesAsync(junction, real, "a junction leads to the installation");
        });
        Console.WriteLine("PASS an installation reached through a junction is accepted");

        string drive = FreeDrive();
        Command("subst.exe", drive, real);
        try
        {
            await BothSidesAsync(drive + "\\", drive + "\\", "started from a substituted drive");
            await BothSidesAsync(drive + "\\", real, "a substituted drive leads to the installation");
        }
        finally { Command("subst.exe", drive, "/d"); }
        Console.WriteLine("PASS an installation on a substituted drive is accepted");

        await BothSidesAsync(real.ToLowerInvariant(), real.ToUpperInvariant(), "other letter case");
        await BothSidesAsync(real, @"\\?\" + real, "an installation named with the long path prefix");
        Console.WriteLine("PASS letter case and the long path prefix do not matter");
    }

    // No program starts from a path of this length, but a short junction can lead to one.
    private static async Task LongPathAsync(Installations folders)
    {
        string deep = folders.Add(Path.Combine([.. Enumerable.Repeat(new string('d', 60), 5)]), Desktop, Host);
        Pin(deep, Desktop, Host);
        await ThroughJunctionAsync(folders, deep, async junction =>
            await BothSidesAsync(junction, deep, "an image path over 260 characters"));
        Console.WriteLine("PASS an installation with a long path is accepted");
    }

    private static async Task ThroughJunctionAsync(Installations folders, string target, Func<string, Task> check)
    {
        string junction = Path.Combine(folders.Root, "junction");
        Command("cmd.exe", "/c", "mklink", "/J", junction, target);
        try { await check(junction); }
        finally { Directory.Delete(junction); }
    }

    private static async Task BothSidesAsync(string startedFrom, string installation, string how)
    {
        foreach (bool hostSide in new[] { false, true })
        {
            string image = Path.Combine(startedFrom, hostSide ? Host : Desktop);
            Require("accepted", await AdmitAsync(image, hostSide, Authenticator(installation)),
                $"{how}, {(hostSide ? "host" : "client")}");
        }
    }

    private static string FreeDrive()
    {
        var used = DriveInfo.GetDrives().Select(drive => drive.Name[0]).ToHashSet();
        return "ZYXWVUTSRQPONM".First(letter => !used.Contains(letter) && !Directory.Exists(letter + ":\\")) + ":";
    }

    private static void Command(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"{program} failed: {output}");
    }
}
