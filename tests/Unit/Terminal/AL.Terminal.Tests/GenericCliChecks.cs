using System.Text;
using AL.Session.Contracts;
using AL.Terminal;

internal static class GenericCliChecks
{
    internal static async Task RunAsync(CancellationToken ct)
    {
        string[] adversarialArguments = ["", "space tab\t", "ends in slash\\", "two slashes\\\\\"quote", "& | > %PATH% !", "Zażółć 日本語"];
        var executable = @"C:\Program Files\fixture.exe";
        var encoded = new string(CommandLaunch.Encode(executable, ["", "trail\\", "a\"b"]));
        Check(encoded == "\"C:\\Program Files\\fixture.exe\" \"\" \"trail\\\\\" \"a\\\"b\"\0", "argv encoding");
        Reject(() => CommandLaunch.Encode(executable, ["nul\0argument"]));
        Reject(() => CommandLaunch.Encode(executable, new string[65]));
        Reject(() => CommandLaunch.Encode(executable, Enumerable.Repeat(new string('\\', 4096), 8).ToArray()));
        Reject(() => CommandLaunch.Prepare("cmd.exe", [], Environment.SystemDirectory));
        Reject(() => CommandLaunch.Prepare(@"\\example.invalid\share\tool.exe", [], Environment.SystemDirectory));
        Reject(() => CommandLaunch.Prepare(Path.Combine(Environment.SystemDirectory, "fixture.cmd"), [], Environment.SystemDirectory));

        var workspace = Directory.CreateTempSubdirectory("al cli trial ");
        try
        {
            var provider = new WindowsTerminalProvider();
            var pythonRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Python");
            var python = new[] { "Python314", "Python313", "Python312" }
                .Select(version => Path.Combine(pythonRoot, version, "python.exe")).FirstOrDefault(File.Exists);
            if (python is not null)
            {
                var ordinaryEnvironment = CommandLaunch.Prepare(python, [], workspace.FullName).Environment!;
                var sshEnvironment = CommandLaunch.Prepare(python, [], workspace.FullName, includeSshEnvironment: true).Environment!;
                var ordinaryNames = new string(ordinaryEnvironment).Split('\0', StringSplitOptions.RemoveEmptyEntries)
                    .Select(entry => entry[..entry.IndexOf('=')]).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var sshNames = new string(sshEnvironment).Split('\0', StringSplitOptions.RemoveEmptyEntries)
                    .Select(entry => entry[..entry.IndexOf('=')]).ToHashSet(StringComparer.OrdinalIgnoreCase);
                Check(!ordinaryNames.Contains("ProgramData") && !ordinaryNames.Contains("USERPROFILE"), "ordinary CLI environment remains restricted");
                Check(sshNames.Contains("ProgramData") && sshNames.Contains("USERPROFILE"), "SSH gets Windows OpenSSH profile roots");
                const string canary = "AL_GENERIC_CLI_TEST_CANARY";
                var previous = Environment.GetEnvironmentVariable(canary);
                try
                {
                    Environment.SetEnvironmentVariable(canary, "fixture-only");
                    var expected = string.Join(',', adversarialArguments.Select(value => Convert.ToHexString(Encoding.UTF8.GetBytes(value))));
                    const string script = """
                        import os, sys
                        assert os.path.normcase(os.getcwd()) == os.path.normcase(sys.argv[1])
                        assert [s.encode('utf-8').hex().upper() for s in sys.argv[3:]] == sys.argv[2].split(',')
                        assert set(os.environ) == {'SYSTEMROOT', 'SYSTEMDRIVE', 'TEMP', 'TMP'}, set(os.environ)
                        print('AL-PYTHON-ARGV-CWD-ENV', flush=True)
                        """;
                    await using var terminal = await provider.StartCommandAsync(python,
                        ["-I", "-S", "-c", script, workspace.FullName, expected, .. adversarialArguments], workspace.FullName, 100, 24, ct);
                    await ExpectAsync(terminal, "AL-PYTHON-ARGV-CWD-ENV", ct);
                    Check(terminal.ReadResources().LocalCpuBasisPoints.Value == 500, "GenericCLI bound to capped Job Object");
                    Console.WriteLine("PASS GenericCLI Python argv, cwd, environment allowlist and 5% job cap");
                }
                finally { Environment.SetEnvironmentVariable(canary, previous); }
            }
            else Console.WriteLine("NOT RUN standalone Python unavailable in the known local install directories");

            var git = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "mingw64", "bin", "git.exe");
            if (File.Exists(git))
            {
                await using var terminal = await provider.StartCommandAsync(git, ["--version"], workspace.FullName, 100, 24, ct);
                await ExpectAsync(terminal, "git version", ct);
                Console.WriteLine("PASS GenericCLI Git --version through ConPTY");
            }
            else Console.WriteLine("NOT RUN native Git unavailable in the known local install directory");
        }
        finally { workspace.Delete(recursive: true); }
    }

    private static async Task ExpectAsync(ITerminalSession terminal, string marker, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(5));
        while (!limit.IsCancellationRequested)
        {
            var frame = terminal.Snapshot(-1);
            if (frame.Runs.Any(run => run.Text.Contains(marker, StringComparison.Ordinal))) return;
            await Task.Delay(20, limit.Token);
        }
        throw new InvalidOperationException($"Missing GenericCLI fixture marker {marker}.");
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Invalid GenericCLI launch was accepted.");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
