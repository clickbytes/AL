using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>Edits host group limits with the writer and command scope captured when the dialog opens.</summary>
internal sealed class DomainLimitsDialog(SessionController controller, IWindowLife life, IDialogs dialogs,
    LaunchDefaults defaults, ThemeBrushes brushes)
{
    internal async Task EditAsync(SessionController targetController, Func<bool> currentTarget,
        Avalonia.Styling.ThemeVariant? theme)
    {
        var writer = targetController.ActiveWriter;
        var choices = new ComboBox
        {
            Name = "AdmissionDomainChoices",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(choices, "Limit group");
        var summary = Label("", 13, brushes.Text);
        summary.Name = "AdmissionDomainSummary";
        summary.TextWrapping = TextWrapping.Wrap;
        AutomationProperties.SetLiveSetting(summary, AutomationLiveSetting.Polite);
        var domains = new StackPanel { Spacing = 6 };
        var limit = new NumericUpDown
        {
            Name = "AdmissionDomainLimit",
            Minimum = 1, Maximum = LimitGroups.MostTerminals(null), Increment = 1, FormatString = "0", Width = 90
        };
        AutomationProperties.SetName(limit, "Terminal limit of the selected group");
        var setLimit = WorkspaceButtonStyle.CreateAction("Set limit", WorkspaceButtonVariant.Secondary);
        setLimit.Name = "SetAdmissionDomainLimit";
        var effect = Label("", 12, brushes.Muted);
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
        var close = WorkspaceButtonStyle.CreateAction("Close", WorkspaceButtonVariant.Secondary);
        close.IsCancel = true;
        var refresh = WorkspaceButtonStyle.CreateAction("Refresh", WorkspaceButtonVariant.Secondary);
        WorkspaceButtonStyle.SetIcon(refresh, WorkspaceIcon.Refresh);
        var dialog = new Window
        {
            Title = "Group limits",
            Width = 430,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = theme,
            Background = brushes.Surface,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 10,
                Children =
                {
                    Label("Limit group", 13, brushes.Text, FontWeight.SemiBold),
                    choices, summary,
                    new ScrollEdgeShadows(new ScrollViewer { MaxHeight = 120, Content = domains }),
                    editor,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { refresh, close }
                    }
                }
            }
        };
        using var lifetime = new CancellationTokenSource();
        var presenter = new AdmissionDomainPresenter(controller.ReadDomainsAsync);
        var updating = false;

        void CheckSelection()
        {
            var selected = choices.SelectedIndex;
            var fetching = presenter.Phase == PresentationPhase.Loading;
            var available = presenter.At(selected)?.Available == true;
            editor.IsVisible = available && selected > 0;
            limit.IsEnabled = !fetching && !updating && writer is not null && currentTarget();
            setLimit.IsEnabled = editor.IsVisible && limit.IsEnabled &&
                presenter.CanSetLimit(selected, limit.Value);
        }

        async Task ReadAsync()
        {
            if (life.Ending || lifetime.IsCancellationRequested || presenter.Phase == PresentationPhase.Loading) return;
            var selection = presenter.At(choices.SelectedIndex) is { } current ? current.Id : defaults.Domain;
            choices.IsEnabled = refresh.IsEnabled = limit.IsEnabled = setLimit.IsEnabled = false;
            summary.Text = "Reading group limits…";
            domains.Children.Clear();
            await presenter.LoadAsync(selection, lifetime.Token);
            if (life.Ending || lifetime.IsCancellationRequested) return;
            summary.Text = presenter.Summary;
            foreach (var line in presenter.Details)
            {
                var details = Label(line, 12, brushes.Muted);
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
            if (presenter.At(index) is { Limit: int current } group)
            {
                limit.Maximum = LimitGroups.MostTerminals(group.Id);
                limit.Value = Math.Clamp(current, 1, LimitGroups.MostTerminals(group.Id));
            }
            effect.Text = writer is null ? "Take control before changing group limits." : "";
            CheckSelection();
        };
        limit.ValueChanged += (_, _) => CheckSelection();
        setLimit.Click += async (_, _) =>
        {
            if (!setLimit.IsEnabled || writer is not { } target ||
                !presenter.CanSetLimit(choices.SelectedIndex, limit.Value) ||
                presenter.At(choices.SelectedIndex)?.Id is not { } domain || limit.Value is not decimal value)
                return;
            if (!currentTarget() || targetController.ActiveWriter != target)
            {
                effect.Text = "Input control changed. Reopen group limits to edit them.";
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
                if (lifetime.IsCancellationRequested || !currentTarget()) return;
                await ReadAsync();
                if (!lifetime.IsCancellationRequested && currentTarget())
                    effect.Text = $"{LimitGroups.Label(domain)}: limit set to {applied.SlotLimit}. Running limit now: {applied.EffectiveSlotLimit}.";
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
        close.Click += (_, _) => dialogs.Close(dialog, false);
        try
        {
            await dialogs.ShowAsync<bool>(dialog, async () =>
            {
                choices.Focus();
                await ReadAsync();
            });
        }
        finally { lifetime.Cancel(); }
    }

    private static TextBlock Label(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal) =>
        new() { Text = text, FontSize = size, Foreground = brush, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis };
}
