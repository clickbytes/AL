using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;

internal static class ExtensionVisibilityChecks
{
    internal static void Run()
    {
        const string variable = PreviewFeatures.ExtensionsEnvironmentVariable;
        const BindingFlags methods = BindingFlags.Instance | BindingFlags.NonPublic;
        var saved = Environment.GetEnvironmentVariable(variable);
        try
        {
            foreach (var value in new string?[] { null, "true", "1" })
            {
                Environment.SetEnvironmentVariable(variable, value);
                var window = new TerminalWindow(diagnostic: true);
                try
                {
                    var home = (Control)typeof(TerminalWindow).GetMethod("BuildHomePage", methods)!.Invoke(window, null)!;
                    var buttons = home.GetLogicalDescendants().OfType<Button>().Select(AutomationProperties.GetName).ToArray();
                    var commands = (IEnumerable<WorkspaceCommand>)typeof(TerminalWindow).GetMethod("Commands", methods)!
                        .Invoke(window, null)!;
                    if (!buttons.Contains("New connection…") || buttons.Contains("Extensions") ||
                        commands.Any(c => c.Title == "Manage external extensions") != (value == "1"))
                        throw new InvalidOperationException("Extension visibility does not match Preview opt-in.");
                }
                finally { window.Close(); }
                if (value != "1")
                {
                    try
                    {
                        ExtensionHostService.Register("unavailable");
                        throw new Exception("Opt-out still allowed registration.");
                    }
                    catch (InvalidOperationException failure) when
                        (failure.Message == SessionFailure.Describe(SessionErrorCodes.ExtensionsDisabled)) { }
                }
            }
            CheckRegistrations();
        }
        finally { Environment.SetEnvironmentVariable(variable, saved); }
    }

    private static void CheckRegistrations()
    {
        const string manifest = """
            {
              "manifestVersion":1,"id":"al.fixture","name":"Fixture","version":"0.1.0","hostApi":">=1.0 <2.0",
              "protocol":{"major":1,"minimumMinor":0,"maximumMinor":0},
              "entrypoints":{"win-x64":"Fixture.exe"},
              "placement":{"preferred":"shared-worker","activation":"on-demand","stateless":true},
              "capabilities":[{"id":"fixture.inspect","kind":"query","operation":"fixture.inspect@1","permission":"fixture.read"}],
              "requestedPermissions":["fixture.read"],"dependencies":[],
              "limits":{"cpuBasisPoints":200,"memoryBytes":67108864,"processes":1}
            }
            """;
        var root = Directory.CreateTempSubdirectory("al-registration-").FullName;
        var first = new TerminalWindow(diagnostic: true);
        var second = new TerminalWindow(diagnostic: true);
        try
        {
            var executable = Path.Combine(root, "Fixture.exe");
            File.WriteAllText(executable, "Registration only. No executable code.");
            File.WriteAllText(Path.Combine(root, "manifest.json"), manifest);
            var left = first.FileTools.Extensions;
            var right = second.FileTools.Extensions;
            SubstituteSessionHost.Wait(left.RegisterAsync(root, CancellationToken.None));
            var original = left.Packages.Single();
            if (right.Packages.Count != 0 || first.extensionHost.Active || !left.Present(original, true, false, () => null).CanStart)
                throw new InvalidOperationException("Registering an extension leaked to another window or started a worker.");
            var duplicate = original with { };
            if (left.Present(duplicate, true, false, () => null).CanStart || left.Remove(duplicate))
                throw new InvalidOperationException("A stale selection controlled a different registration.");
            SubstituteSessionHost.Wait(right.RegisterAsync(root, CancellationToken.None));
            first.Close();
            var registered = right.Packages.Single();
            if (right.Remove(original) || !right.Remove(registered) || second.extensionHost.Active)
                throw new InvalidOperationException("A second window lost its dormant registration.");
            File.WriteAllText(executable, "Revised metadata fixture.");
            SubstituteSessionHost.Wait(right.RegisterAsync(root, CancellationToken.None));
            if (right.Packages.Single().ExecutableSha256 == registered.ExecutableSha256 ||
                right.Present(registered, true, false, () => null).CanStart)
                throw new InvalidOperationException("A changed package retained an earlier selection.");

            var mismatch = right.PerformAsync(_ => Task.FromException(new InvalidOperationException(
                SessionErrorCodes.ExtensionsDisabled)), CancellationToken.None, () => { }, bounded: false);
            SubstituteSessionHost.Wait(mismatch);
            if (mismatch.Result?.Contains("test host", StringComparison.Ordinal) != true)
                throw new InvalidOperationException("A disabled host gave no guidance on how to retry.");
        }
        catch
        {
            Console.Error.WriteLine("Registration fixture retained at " + root);
            throw;
        }
        finally
        {
            first.Close();
            second.Close();
        }
        Directory.Delete(root, true);
    }
}
