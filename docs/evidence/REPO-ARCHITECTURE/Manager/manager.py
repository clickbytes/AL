"""Exercise the actual Session Manager dialog, using a local function or one of two presentation models."""
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
from desktop_trial import Trial


def apply(desktop, toolkit):
    if toolkit:
        project = desktop / "AL.Desktop.csproj"
        text = project.read_text(encoding="utf-8")
        package = '<PackageReference Include="Avalonia.Win32"'
        assert text.count(package) == 1
        project.write_text(text.replace(package,
            '<PackageReference Include="CommunityToolkit.Mvvm" Version="[8.4.0]" />\n    ' + package),
            encoding="utf-8")
    plain = """
internal sealed class HostList(Func<Task<HostEntry[]>> load)
{
    internal event Action<HostListState>? Changed;
    private void Publish(HostListState value) => Changed?.Invoke(value);

    internal async Task ReloadAsync()
"""
    generated = """
internal sealed partial class HostList(Func<Task<HostEntry[]>> load)
    : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private HostListState state = new([], false, null);
    private void Publish(HostListState value) => State = value;

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private async Task ReloadAsync()
"""
    model = """namespace AL.Desktop;

internal sealed record HostListState(HostEntry[] Entries, bool Busy, string? Error);
""" + (generated if toolkit else plain) + """    {
        Publish(new([], true, null));
        HostEntry[] entries;
        try { entries = await load(); }
        catch (Exception failure)
        {
            Publish(new([], false, failure.Message));
            return;
        }
        Publish(new(entries, false, null));
    }
}
"""
    (desktop / "HostList.cs").write_text(model, encoding="utf-8")
    path = desktop / "TerminalWindow.Manager.cs"
    source = path.read_text(encoding="utf-8")
    before = source.index("        async Task ReloadAsync()")
    body = source.index("                info.Text = entries.Length", before)
    end = source.index('            catch (Exception e) { info.Text = "Host list unavailable.', body)
    tail = source.index("        if (!closing && selected", end)
    render = """        var list = new HostList(load);
        void Render(HostListState state)
        {
            if (!IsAlDialogOpen(dialog)) return;
            refresh.IsEnabled = !state.Busy;
            rows.Children.Clear();
            if (state.Busy) { info.Text = "Checking available hosts…"; return; }
            if (state.Error != null) { info.Text = "Host list unavailable. " + state.Error; return; }
            var entries = state.Entries;
""" + source[body:end]
    attach = """        Task Reload() => list.ReloadAsync();
        list.Changed += Render;
"""
    detach = "list.Changed -= Render;"
    if toolkit:
        attach = """        Task Reload() => list.ReloadCommand.ExecuteAsync(null);
        void OnChange(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Render(list.State);
        list.PropertyChanged += OnChange;
"""
        detach = "list.PropertyChanged -= OnChange;"
    glue = attach + """        refresh.Click += async (_, _) => await Reload();
        Func<Task>? selected;
        try { selected = await ShowAlDialogAsync<Func<Task>?>(dialog, () => _ = Reload()); }
        finally { """ + detach + """ }
"""
    path.write_text(source[:before] + render + glue + source[tail:], encoding="utf-8")


def main():
    mode = sys.argv[1]
    if mode not in ("baseline", "guard", "plain", "toolkit"):
        raise ValueError(mode)
    trial = Trial(HERE / "Manager.cs.txt")
    root = trial.root
    if mode == "guard":
        view = root / "src/AL.Desktop/TerminalWindow.Manager.cs"
        source = view.read_text(encoding="utf-8")
        for old, new in [
            ("var entries = await load();", "var entries = await load();\n                if (!IsAlDialogOpen(dialog)) return;"),
            ('catch (Exception e) { info.Text = "Host list unavailable.',
             'catch (Exception e) { if (IsAlDialogOpen(dialog)) info.Text = "Host list unavailable.'),
            ("finally { refresh.IsEnabled = true; }", "finally { if (IsAlDialogOpen(dialog)) refresh.IsEnabled = true; }")
        ]:
            assert source.count(old) == 1
            source = source.replace(old, new)
        view.write_text(source, encoding="utf-8")
    elif mode != "baseline":
        apply(root / "src/AL.Desktop", mode == "toolkit")
    trial.run()


if __name__ == "__main__":
    main()
