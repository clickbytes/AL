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
                    var home = (Control)typeof(TerminalWindow).GetMethod("BuildAlHomePage", methods)!.Invoke(window, null)!;
                    var buttons = home.GetLogicalDescendants().OfType<Button>().Select(AutomationProperties.GetName).ToArray();
                    var commands = (IEnumerable<WorkspaceCommand>)typeof(TerminalWindow).GetMethod("AvailableCommands", methods)!
                        .Invoke(window, null)!;
                    if (!buttons.Contains("Connections") || buttons.Contains("Extensions") != (value == "1") ||
                        commands.Any(c => c.Title == "Manage external extensions") != (value == "1"))
                        throw new InvalidOperationException("Extension visibility does not match Preview opt-in.");
                }
                finally { window.Close(); }
            }
        }
        finally { Environment.SetEnvironmentVariable(variable, saved); }
    }
}
