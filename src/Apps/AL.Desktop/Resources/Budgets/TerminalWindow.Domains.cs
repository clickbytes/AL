using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private string? preferredDomain;

    private Task<SessionInfo?> CreateInPreferredDomainAsync(string shell) =>
        Shells.StartAsync(controller, new(shell, Domain: preferredDomain), terminal.GridSize, keepTabs: true);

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
        WorkspaceButtonStyle.SetIcon(refresh, WorkspaceIcon.Refresh);
        var apply = ActionButton("Apply", WorkspaceButtonVariant.Primary);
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
                    new ScrollEdgeShadows(new ScrollViewer { MaxHeight = 120, Content = domains }),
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
        var presenter = new AdmissionDomainPresenter(controller.ReadDomainsAsync);
        var targetScope = CaptureCommandTarget(ActiveViewId);
        var updating = false;

        void CheckSelection()
        {
            var selected = choices.SelectedIndex;
            var fetching = presenter.Phase == PresentationPhase.Loading;
            var available = presenter.At(selected)?.Available == true;
            editor.IsVisible = available && selected > 0;
            limit.IsEnabled = !fetching && !updating && writer is not null && CommandBlocker(targetScope) is null;
            setLimit.IsEnabled = editor.IsVisible && limit.IsEnabled &&
                presenter.CanSetLimit(selected, limit.Value);
            apply.IsEnabled = !fetching && !updating && available;
        }

        async Task ReadAsync()
        {
            if (closing || lifetime.IsCancellationRequested || presenter.Phase == PresentationPhase.Loading) return;
            var selection = presenter.At(choices.SelectedIndex) is { } current ? current.Id : preferredDomain;
            apply.IsEnabled = choices.IsEnabled = refresh.IsEnabled = limit.IsEnabled = setLimit.IsEnabled = false;
            summary.Text = "Reading domain limits…";
            domains.Children.Clear();
            await presenter.LoadAsync(selection, lifetime.Token);
            if (closing || lifetime.IsCancellationRequested) return;
            summary.Text = presenter.Summary;
            foreach (var line in presenter.Details)
            {
                var details = Label(line, 12, Muted);
                details.TextWrapping = TextWrapping.Wrap;
                domains.Children.Add(details);
            }
            choices.ItemsSource = presenter.Choices.Select(item => item.Label).ToArray();
            choices.SelectedIndex = presenter.SelectedIndex;
            choices.IsEnabled = refresh.IsEnabled = true;
            CheckSelection();
        }

        choices.SelectionChanged += (_, _) =>
        {
            var index = choices.SelectedIndex;
            if (presenter.At(index)?.Limit is int current)
                limit.Value = Math.Clamp(current, 1, 8);
            effect.Text = writer is null ? "Take control before changing domain limits." : "";
            CheckSelection();
        };
        limit.ValueChanged += (_, _) => CheckSelection();
        setLimit.Click += async (_, _) =>
        {
            if (!setLimit.IsEnabled || writer is not { } target ||
                !presenter.CanSetLimit(choices.SelectedIndex, limit.Value) ||
                presenter.At(choices.SelectedIndex)?.Id is not { } domain || limit.Value is not decimal value)
                return;
            if (CommandBlocker(targetScope) is not null || targetController.ActiveWriter != target)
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
                if (lifetime.IsCancellationRequested || CommandBlocker(targetScope) is not null) return;
                await ReadAsync();
                if (!lifetime.IsCancellationRequested && CommandBlocker(targetScope) is null)
                    effect.Text = $"{domain} limit set to {applied.SlotLimit}. Effective limit: {applied.EffectiveSlotLimit}.";
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (OperationCanceledException)
            {
                effect.Text = "The change timed out. Refresh to check the host's current limit.";
            }
            catch (Exception failure) when (failure is IOException or InvalidDataException or InvalidOperationException)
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
        cancel.Click += (_, _) => CloseAlDialog(dialog, false);
        apply.Click += (_, _) => { if (apply.IsEnabled) CloseAlDialog(dialog, true); };
        bool accepted;
        try
        {
            accepted = await ShowAlDialogAsync<bool>(dialog, async () =>
            {
                choices.Focus();
                await ReadAsync();
            });
        }
        finally { lifetime.Cancel(); }
        if (accepted && !closing && presenter.At(choices.SelectedIndex) is { Available: true } choice)
        {
            var chosen = choice.Id;
            if (SaveDesktopPreferences(current => current with { Domain = chosen }))
            {
                preferredDomain = chosen;
                Notify($"New sessions use {preferredDomain ?? "Automatic (local)"}.", NoticeSeverity.Success);
            }
        }
    }
}
