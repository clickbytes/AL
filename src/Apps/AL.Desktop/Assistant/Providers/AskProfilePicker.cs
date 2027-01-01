using AL.Agents;
using AL.Discovery;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal sealed class AskProfilePicker : StackPanel
{
    private sealed record Choice(string Label, AgentProfile? Account)
    {
        public override string ToString() => Label;
    }

    private readonly AgentAccounts saved;
    private readonly ComboBox accounts = new()
    {
        Name = "AskAccount", HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 160
    };
    private readonly TextBox model = new()
    {
        Name = "AskModel", MaxLength = 96, Watermark = "Model (optional)", MinWidth = 120
    };
    private readonly TextBlock installed = Note();
    private readonly TextBlock status = Note();
    private readonly TextBlock notice = Note();
    private readonly Button check = WorkspaceButtonStyle.CreateAction("Check sign-in", WorkspaceButtonVariant.Secondary);
    private CancellationTokenSource? checking;
    private CliApprovalSnapshot? review;
    private int lifetime;

    internal AskProfilePicker(AskProfile? initial, AgentAccounts saved)
    {
        this.saved = saved;
        Spacing = 5;
        AutomationProperties.SetName(accounts, "Answer provider and agent account");
        AutomationProperties.SetName(model, "Optional model name");
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var choices = new List<Choice> { new("Local only", null) };
        foreach (var profile in saved.Profiles)
            if (AgentCatalog.BuiltIn.Find(profile.AdapterId) is not null)
                choices.Add(new(saved.Label(profile), profile));
        var index = initial is null ? 0 : choices.FindIndex(item => item.Account?.Id == initial.AccountId);
        if (index < 0)
        {
            index = choices.Count;
            choices.Add(new("Account unavailable", null));
        }
        accounts.ItemsSource = choices;
        accounts.SelectedIndex = index;
        model.Text = initial?.Model ?? "";
        var line = new Grid { ColumnDefinitions = new("*,8,*") };
        Grid.SetColumn(model, 2);
        line.Children.Add(accounts);
        line.Children.Add(model);
        Children.Add(line);
        Children.Add(installed);
        Children.Add(notice);
        Children.Add(check);
        Children.Add(status);
        check.Name = "AskCheckAccount";
        check.HorizontalAlignment = HorizontalAlignment.Left;
        check.Click += async (_, _) => await CheckAsync();
        accounts.SelectionChanged += (_, _) =>
        {
            model.Text = "";
            ChangedAccount();
        };
        model.TextChanged += (_, _) => Explain();
        ChangedAccount();
    }

    private static TextBlock Note() => new()
    {
        TextWrapping = TextWrapping.Wrap, FontSize = WorkspaceStyle.FontSize, IsVisible = false
    };

    private AgentProfile? Account => (accounts.SelectedItem as Choice)?.Account;
    private string Model => model.Text?.Trim() ?? "";
    internal bool Valid => checking is null && (accounts.SelectedIndex == 0 ||
        Account is not null && AgentAnswerCommand.ValidModel(Model) && review is null);
    internal AskProfile? Selected => Account is { } account && Valid ? new(account.Id, Model) : null;
    /// <summary>The account and model that are chosen here, or null for Local only.</summary>
    internal string? ProviderName => accounts.SelectedIndex == 0 ? null
        : accounts.SelectedItem is not Choice { Account: not null } choice ? "the saved account"
        : Model.Length == 0 ? choice.Label : $"{choice.Label} · {Model}";
    internal event Action? ProviderChanged;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _ = DetectAsync(++lifetime);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ++lifetime;
        checking?.Cancel();
        base.OnDetachedFromVisualTree(e);
    }

    private async Task DetectAsync(int request)
    {
        string message;
        try { message = await Task.Run(AskAccountCheck.Installations); }
        catch (Exception) { message = "Could not check installed programs."; }
        if (request == lifetime) AgentPageControls.Show(installed, message + " Manage profiles in Agent accounts.");
    }

    private void ChangedAccount()
    {
        checking?.Cancel();
        checking = null;
        review = null;
        check.IsVisible = model.IsEnabled = Account is not null;
        check.IsEnabled = true;
        check.Content = "Check sign-in";
        AgentPageControls.Show(status, null);
        Explain();
    }

    private void Explain()
    {
        string? text = Account switch
        {
            null when accounts.SelectedIndex != 0 => "Choose an available account or Local only.",
            null => null,
            _ when !AgentAnswerCommand.ValidModel(Model) => "Use a model ID starting with a letter or digit. Only letters, digits, dot, underscore and hyphen are allowed.",
            { AdapterId: "codex" } => "A concurrent login refresh in another Codex terminal may require signing in again.",
            _ => null
        };
        AgentPageControls.Show(notice, text);
        ProviderChanged?.Invoke();
    }

    private async Task CheckAsync()
    {
        if (checking is not null || Account is not { } account) return;
        using var request = new CancellationTokenSource();
        checking = request;
        check.IsEnabled = false;
        var snapshot = review;
        AgentPageControls.Show(status, "Checking the program and account…");
        try
        {
            var result = await Task.Run(() => AskAccountCheck.RunAsync(account, snapshot, request.Token), request.Token);
            if (request.IsCancellationRequested) return;
            review = result.Review;
            if (result.Approved) saved.AnnounceApproval(account.AdapterId);
            AgentPageControls.Show(status, result.Message);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception failure)
        {
            if (request.IsCancellationRequested) return;
            review = null;
            AgentPageControls.Show(status, failure is AskFailure ? failure.Message : "Could not check this account.");
        }
        finally
        {
            if (checking == request)
            {
                checking = null;
                check.IsEnabled = true;
                check.Content = review is null ? "Check sign-in" : "Approve & check sign-in";
            }
        }
    }
}
