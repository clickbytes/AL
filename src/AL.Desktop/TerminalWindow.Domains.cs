using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private string? preferredDomain;

    private Task CreateInPreferredDomainAsync(string shell) => preferredDomain is { } domain
        ? controller.CreateInDomainAsync(shell, terminal.GridSize, domain)
        : controller.CreateAsync(shell, terminal.GridSize, keepTabs: true);

    private async Task ChooseDomainAsync()
    {
        var targetController = ActiveController;
        var writer = targetController.ActiveWriter;
        var choices = new ComboBox
        {
            Name = "AdmissionDomainChoices",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(choices, "Domain for new sessions");
        var summary = Label("", 13, Text);
        summary.Name = "AdmissionDomainSummary";
        summary.TextWrapping = TextWrapping.Wrap;
        AutomationProperties.SetLiveSetting(summary, AutomationLiveSetting.Polite);
        var domains = new StackPanel { Spacing = 6 };
        var limit = new NumericUpDown
        {
            Name = "AdmissionDomainLimit",
            Minimum = 1, Maximum = 8, Increment = 1, FormatString = "0", Width = 90
        };
        AutomationProperties.SetName(limit, "Selected domain slot limit");
        var setLimit = ActionButton("Set limit");
        setLimit.Name = "SetAdmissionDomainLimit";
        var effect = Label("", 12, Muted);
        effect.Name = "AdmissionDomainEffect";
        effect.TextWrapping = TextWrapping.Wrap;
        AutomationProperties.SetLiveSetting(effect, AutomationLiveSetting.Polite);
        var editor = new StackPanel
        {
            IsVisible = false,
            Spacing = 6,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8,
                    Children = { limit, setLimit }
                },
                effect
            }
        };
        var cancel = ActionButton("Cancel");
        cancel.IsCancel = true;
        var refresh = ActionButton("Refresh");
        var apply = ActionButton("Apply");
        apply.Name = "ApplyAdmissionDomain";
        apply.IsDefault = true;
        var dialog = new Window
        {
            Title = "Admission domains for this window",
            Width = 430,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = RequestedThemeVariant,
            Background = Surface,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 10,
                Children =
                {
                    Label("Domain for new sessions", 13, Text, FontWeight.SemiBold),
                    choices, summary,
                    new ScrollViewer { MaxHeight = 120, Content = domains },
                    editor,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { refresh, cancel, apply }
                    }
                }
            }
        };
        using var lifetime = new CancellationTokenSource();
        var ids = new List<string?>();
        var limits = new Dictionary<string, int>();
        var unavailableIndex = -1;
        var fetching = false;
        var updating = false;

        void CheckSelection()
        {
            var selected = choices.SelectedIndex;
            var available = selected >= 0 && selected != unavailableIndex;
            editor.IsVisible = available && selected > 0;
            limit.IsEnabled = !fetching && !updating && writer is not null;
            setLimit.IsEnabled = editor.IsVisible && limit.IsEnabled &&
                limit.Value is decimal value && value is >= 1 and <= 8 && value == decimal.Truncate(value);
            apply.IsEnabled = !fetching && !updating && available;
        }

        async Task ReadAsync()
        {
            var selection = choices.SelectedIndex >= 0 ? ids[choices.SelectedIndex] : preferredDomain;
            fetching = true;
            apply.IsEnabled = choices.IsEnabled = refresh.IsEnabled = false;
            summary.Text = "Reading domain limits…";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            ids.Clear();
            ids.Add(null);
            limits.Clear();
            domains.Children.Clear();
            try
            {
                var snapshot = await controller.ReadDomainsAsync(timeout.Token);
                if (lifetime.IsCancellationRequested) return;
                if (snapshot is null)
                {
                    summary.Text = "This host does not support admission domains. Automatic uses local.";
                }
                else
                {
                    summary.Text = $"Root reserved slots: {snapshot.RootReservedSlots} of {snapshot.RootSlotLimit}";
                    foreach (var domain in snapshot.Domains)
                    {
                        ids.Add(domain.Id);
                        limits[domain.Id] = domain.SlotLimit;
                        var details = Label(
                            $"{domain.Id} · Reserved {domain.ReservedSlots} · Limit {domain.SlotLimit} · Effective {domain.EffectiveSlotLimit}",
                            12, Muted);
                        details.TextWrapping = TextWrapping.Wrap;
                        domains.Children.Add(details);
                    }
                }
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return; }
            catch (OperationCanceledException)
            {
                summary.Text = "Reading domain limits timed out.";
            }
            catch (InvalidOperationException failure) when (failure.Message is "unknown_op" or "invalid_session" or "wrong_channel")
            {
                summary.Text = "This host does not support admission domains. Automatic uses local.";
            }
            catch (Exception failure) when (failure is IOException or InvalidOperationException)
            {
                summary.Text = $"Could not read domain limits. {failure.Message}";
            }

            var labels = ids.Select(id => id ?? "Automatic (local)").ToList();
            unavailableIndex = -1;
            if (selection is not null && !ids.Contains(selection))
            {
                unavailableIndex = ids.Count;
                ids.Add(selection);
                labels.Add($"{selection} (unavailable)");
            }
            choices.ItemsSource = labels;
            choices.SelectedIndex = ids.IndexOf(selection);
            fetching = false;
            choices.IsEnabled = refresh.IsEnabled = true;
            CheckSelection();
        }

        choices.SelectionChanged += (_, _) =>
        {
            var index = choices.SelectedIndex;
            if (index > 0 && index < ids.Count && ids[index] is { } id && limits.TryGetValue(id, out var current))
                limit.Value = Math.Clamp(current, 1, 8);
            effect.Text = writer is null ? "Take control before changing domain limits." : "";
            CheckSelection();
        };
        limit.ValueChanged += (_, _) => CheckSelection();
        setLimit.Click += async (_, _) =>
        {
            if (!setLimit.IsEnabled || writer is not { } target ||
                ids[choices.SelectedIndex] is not { } domain || limit.Value is not decimal value)
                return;
            if (ActiveController != targetController || targetController.ActiveWriter != target)
            {
                effect.Text = "Input control changed. Reopen admission domains to edit limits.";
                return;
            }
            updating = true;
            choices.IsEnabled = refresh.IsEnabled = false;
            CheckSelection();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                var result = await targetController.SetDomainLimitAsync(target, domain, (int)value, timeout.Token);
                var applied = result.Domains.Single(item => item.Id == domain);
                if (lifetime.IsCancellationRequested) return;
                await ReadAsync();
                if (!lifetime.IsCancellationRequested)
                    effect.Text = $"{domain} limit set to {applied.SlotLimit}. Effective limit: {applied.EffectiveSlotLimit}.";
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (OperationCanceledException)
            {
                effect.Text = "The change timed out. Refresh to check the host's current limit.";
            }
            catch (Exception failure) when (failure is IOException or InvalidOperationException)
            {
                effect.Text = failure.Message;
            }
            finally
            {
                updating = false;
                choices.IsEnabled = refresh.IsEnabled = true;
                CheckSelection();
            }
        };
        refresh.Click += async (_, _) => await ReadAsync();
        cancel.Click += (_, _) => dialog.Close(false);
        apply.Click += (_, _) => { if (apply.IsEnabled) dialog.Close(true); };
        dialog.Closed += (_, _) => lifetime.Cancel();
        dialog.Opened += async (_, _) =>
        {
            await ReadAsync();
            if (dialog.IsVisible) choices.Focus();
        };
        if (await dialog.ShowDialog<bool>(this))
        {
            var chosen = ids[choices.SelectedIndex];
            if (SaveDesktopPreferences(current => current with { Domain = chosen }))
            {
                preferredDomain = chosen;
                controller.SetMessage($"New sessions use {preferredDomain ?? "Automatic (local)"}.");
            }
        }
        ActiveTerminal.Focus();
    }
}
