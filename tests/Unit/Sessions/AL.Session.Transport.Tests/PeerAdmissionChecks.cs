using AL.Session.Transport;
using static Installations;

/// <summary>Which peers the authenticator lets in: name, folder, hash, manifest, session and lifetime.</summary>
internal static class PeerAdmissionChecks
{
    private const string Other = "AL.Other.exe";

    internal static async Task RunAsync()
    {
        using var folders = new Installations();
        await FixedImagesAsync(folders);
        await ContentAddressedAsync(folders);
        Manifests(folders);
        await ExitedAsync(folders);
        folders.Passed();
    }

    private static async Task FixedImagesAsync(Installations folders)
    {
        string home = folders.Add("home", Desktop, Host, Other);
        string elsewhere = folders.Add("elsewhere", Desktop, Host);
        Pin(home, Desktop, Host, Other);
        foreach (bool hostSide in new[] { false, true })
        {
            string name = hostSide ? Host : Desktop, wrongRole = hostSide ? Desktop : Host;
            string side = hostSide ? "host" : "client";
            var authenticator = Authenticator(home);
            Require("accepted", await AdmitAsync(Path.Combine(home, name), hostSide, authenticator), $"the {side}");
            foreach (string refused in new[] { Path.Combine(home, Other), Path.Combine(home, wrongRole),
                Path.Combine(elsewhere, name) })
                Require(Unknown, await AdmitAsync(refused, hostSide, authenticator), $"{refused} as the {side}");
            Require(Unknown, await AdmitAsync(Path.Combine(home, name), hostSide, Authenticator(home, Session + 1)),
                $"the {side} of another Windows session");
        }
        Console.WriteLine("PASS only the expected name in the installation folder and Windows session is accepted");

        foreach (bool hostSide in new[] { false, true })
        {
            string name = hostSide ? Host : Desktop;
            string directory = folders.Add($"changed-{hostSide}", name);
            Pin(directory, name);
            Change(Path.Combine(directory, name));
            Require("UnauthorizedAccessException image_mismatch",
                await AdmitAsync(Path.Combine(directory, name), hostSide, Authenticator(directory)), $"a changed {name}");

            Pin(directory, "AL.Session.Transport.dll");
            Require("UnauthorizedAccessException unregistered_image",
                await AdmitAsync(Path.Combine(directory, name), hostSide, Authenticator(directory)), $"an unnamed {name}");
        }
        Console.WriteLine("PASS a changed file and a file that the manifest does not name are refused");
    }

    private static async Task ContentAddressedAsync(Installations folders)
    {
        string directory = folders.Add("runtime", Host);
        string hash = Hash(Environment.ProcessPath!).ToLowerInvariant();
        string name = $"AL.Desktop.{hash}.exe", image = Path.Combine(directory, name);
        string misnamed = $"AL.Desktop.{new string('0', 64)}.exe";
        File.Copy(Environment.ProcessPath!, image);
        File.Copy(Environment.ProcessPath!, Path.Combine(directory, misnamed));
        File.WriteAllText(Path.Combine(directory, "session.runtime"), "runtime");
        Pin(directory, Host);
        Require(Unknown, await AdmitAsync(image, false, Authenticator(directory)),
            "a content-addressed client outside a runtime folder");

        Pin(directory, Host, "session.runtime");
        string roster = Path.Combine(directory, "session.clients");
        const string unregistered = "UnauthorizedAccessException unregistered_image";
        File.WriteAllText(roster, "");
        Require(unregistered, await AdmitAsync(image, false, Authenticator(directory)), "an unregistered client");

        File.WriteAllLines(roster, [$"{hash} {name}", $"{hash} {misnamed}"]);
        Require("accepted", await AdmitAsync(image, false, Authenticator(directory)), "a registered client");
        Require(unregistered, await AdmitAsync(Path.Combine(directory, misnamed), false, Authenticator(directory)),
            "a client whose name and hash differ");

        File.WriteAllText(roster, "not a roster line");
        Require("InvalidDataException invalid_manifest", await AdmitAsync(image, false, Authenticator(directory)),
            "a client of a malformed roster");
        Console.WriteLine("PASS a content-addressed client needs its registration and a name that is its hash");
    }

    private static void Manifests(Installations folders)
    {
        string directory = Directory.CreateDirectory(Path.Combine(folders.Root, "manifests")).FullName;
        string hash = new('A', 64);
        string[][] malformed =
        [
            [$"{hash}"], [$"{hash} a b"], [$"{hash[1..]} {Desktop}"], [$"{hash} {Desktop}", $"{hash} {Desktop}"], [""]
        ];
        foreach (string[] lines in malformed)
        {
            File.WriteAllLines(Path.Combine(directory, "session.images"), lines);
            try
            {
                _ = new ImagePins(directory);
                throw new InvalidOperationException($"a malformed manifest was read: {string.Join('|', lines)}");
            }
            catch (InvalidDataException e) when (e.Message == "invalid_manifest") { }
        }
        Console.WriteLine("PASS a malformed manifest is refused");
    }

    private static async Task ExitedAsync(Installations folders)
    {
        string directory = folders.Add("exited", Desktop, Host);
        Pin(directory, Desktop, Host);
        Require(Unknown, await AdmitAsync(Path.Combine(directory, Desktop), false, Authenticator(directory),
            peer => peer.Exit()), "a client that has exited");
        Require("IOException owner_exited", await AdmitAsync(Path.Combine(directory, Host), true,
            Authenticator(directory), peer => peer.Exit()), "a host that has exited");
        Console.WriteLine("PASS an exited client is refused and an exited host can be retried");
    }

    // Bytes after the image leave the program able to start.
    private static void Change(string file)
    {
        using var stream = new FileStream(file, FileMode.Append);
        stream.WriteByte(1);
    }
}
