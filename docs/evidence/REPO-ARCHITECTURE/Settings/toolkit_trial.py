"""Exercise a generated command with the same storage rules as candidate.py."""
import subprocess


def apply(scratch):
    desktop = scratch / "src/AL.Desktop"

    def edit(file, old, new):
        path = desktop / file
        text = path.read_text(encoding="utf-8")
        if text.count(old) != 1:
            raise ValueError(f"Check the baseline for {file}")
        path.write_text(text.replace(old, new), encoding="utf-8")

    edit("AL.Desktop.csproj", '<PackageReference Include="Avalonia.Win32"',
         '<PackageReference Include="CommunityToolkit.Mvvm" Version="[8.4.0]" />\n    <PackageReference Include="Avalonia.Win32"')
    (desktop / "FooterViewModel.cs").write_text("""
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AL.Desktop;

internal sealed record VisibilityChange(FooterItems Item, bool Visible);

internal sealed partial class FooterViewModel : ObservableObject
{
    private readonly Func<VisibilityChange, FooterItems?> save;

    internal FooterViewModel(Func<VisibilityChange, FooterItems?> save) => this.save = save;

    [ObservableProperty]
    private FooterItems hidden;

    [RelayCommand]
    private void Toggle(VisibilityChange change)
    {
        if (save(change) is { } committed) Hidden = committed;
        else OnPropertyChanged(nameof(Hidden));
    }

    internal static int Verify()
    {
        var model = new FooterViewModel(c => c.Visible ? null : c.Item);
        int notifications = 0;
        model.PropertyChanged += (_, e) => notifications += e.PropertyName == nameof(Hidden) ? 1 : 0;
        model.ToggleCommand.Execute(new VisibilityChange(FooterItems.Git, false));
        model.ToggleCommand.Execute(new VisibilityChange(FooterItems.Git, true));
        return notifications == 2 && model.Hidden == FooterItems.Git ? 0 : 1;
    }
}
""", encoding="utf-8")
    edit("Program.cs", "MainTick = Stopwatch.GetTimestamp();",
         'if (args is ["--verify-commands"]) return FooterViewModel.Verify();\n        MainTick = Stopwatch.GetTimestamp();')
    edit("TerminalWindow.Settings.cs", "private void ChangeFooter(FooterItems field, bool visible)\n    {",
         """private FooterItems? ChangeFooter(VisibilityChange change)
    {
        var (field, visible) = change;""")
    edit("TerminalWindow.Settings.cs", """                window.settingsView?.SetFooter(value);
                window.RefreshFooters(true);
            }
        }
        RefreshSettingsView();""",
         """                if (window.footerModel is { } model) model.Hidden = value;
                window.RefreshFooters(true);
            }
            RefreshSettingsView();
            return value;
        }
        RefreshSettingsView();
        return null;""")
    edit("TerminalWindow.Settings.cs", "private FooterItems hiddenFooter;",
         "private FooterItems hiddenFooter;\n    private FooterViewModel? footerModel;")
    edit("TerminalWindow.Settings.cs", "view.FooterChanged += ChangeFooter;", """var model = footerModel = new FooterViewModel(ChangeFooter) { Hidden = hiddenFooter };
        model.PropertyChanged += (_, _) => view.SetFooter(model.Hidden);
        view.FooterChanged += (field, visible) => model.ToggleCommand.Execute(new VisibilityChange(field, visible));""")


def verify(scratch, env):
    subprocess.run(["rtk", "proxy", "dotnet", "publish", "src/AL.Desktop", "-c", "Release",
                    "-r", "win-x64", "-p:PublishAot=true", "-p:IlcTreatWarningsAsErrors=true",
                    "-o", str(scratch / "publish")], cwd=scratch, env=env, check=True, timeout=300)
    subprocess.run(["rtk", "proxy", str(scratch / "publish/AL.Desktop.exe"), "--verify-commands"],
                   cwd=scratch, env=env, check=True, timeout=30)
    print("PASS native generated command and property notifications")
