using AL.Memory;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class AssistantPanel
{
    private CancellationTokenSource? recording;
    private TaskCompletionSource? stop;
    private bool submitFinal;
    private int press;
    private bool holding;

    private void ConfigureVoiceButton()
    {
        ToolTip.SetTip(mic, "Click to start or stop STT. Hold and release for a draft.");
        mic.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (recording is null && request is null && e.GetCurrentPoint(mic).Properties.IsLeftButtonPressed)
                _ = HoldAsync(++press);
        }, RoutingStrategies.Tunnel);
        mic.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            press++;
            if (!holding) return;
            submitFinal = false;
            stop?.TrySetResult();
            // Button raises Click during this pointer release. Consume it before the next input.
            Dispatcher.UIThread.Post(() => holding = false, DispatcherPriority.Send);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        mic.PointerCaptureLost += (_, _) =>
        {
            press++;
            if (!holding) return;
            stop?.TrySetResult();
            Dispatcher.UIThread.Post(() => holding = false, DispatcherPriority.Send);
        };
    }
    internal Func<AskProfile, string, IReadOnlyList<AskSource>, CancellationToken, Task<AskAnswer>> Answer { get; set; }
        = AskProvider.AskAsync;

    private async Task HoldAsync(int current)
    {
        await Task.Delay(350);
        if (press != current || !connected || !mic.IsEffectivelyVisible || !mic.IsPressed || !owner.IsActive ||
            recording is not null || request is not null) return;
        holding = true;
        await UiCommand.RunAsync(RecordAsync, "STT");
    }

    private void SubmitKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && CancelPending()) { e.Handled = true; return; }
        if (e.Key != Key.Enter) return;
        if (recording is not null)
        {
            e.Handled = true;
            submitFinal = e.KeyModifiers == KeyModifiers.None;
            stop?.TrySetResult();
            return;
        }
        if (e.KeyModifiers != KeyModifiers.None) return;
        e.Handled = true;
        if (request is null) _ = UiCommand.RunAsync(AskAsync, "Ask AL");
    }

    internal bool CancelPending()
    {
        press++;
        if (recording is null && request is null) return false;
        submitFinal = false;
        recording?.Cancel();
        request?.Cancel();
        return true;
    }

    private void Deactivated(object? sender, EventArgs e)
    {
        submitFinal = false;
        stop?.TrySetResult();
    }

    private async Task RecordAsync()
    {
        if (recording is not null) { stop?.TrySetResult(); return; }
        if (!VoiceProcess.Installed || request is not null) return;
        var prefix = question.Text?.Trim() ?? "";
        var revision = service.Revision;
        using var cancel = new CancellationTokenSource();
        recording = cancel;
        stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        submitFinal = false;
        question.Focus();
        question.IsReadOnly = true;
        ask.IsEnabled = false;
        mic.Content = "● Stop";
        status.Text = "Starting STT…";
        var send = false;
        string Combine(string transcript) => string.Join(" ", new[] { prefix, transcript.Trim() }
            .Where(s => s.Length > 0));
        void Post(Action update) => Dispatcher.UIThread.Post(() =>
        {
            if (connected && recording == cancel && !cancel.IsCancellationRequested) update();
        });
        try
        {
            using var source = owner.CreateVoiceSource();
            var final = await source.RecordAsync(() => Post(() => status.Text = "Recording · Enter to ask · Esc to cancel"),
                _ => { }, preview => Post(() => question.Text = Combine(preview.Text)), stop.Task, cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            var line = Combine(final);
            question.Text = line[..Math.Min(question.MaxLength, line.Length)];
            send = submitFinal && !string.IsNullOrWhiteSpace(final) && owner.IsActive &&
                revision == service.Revision && IsEffectivelyVisible && line.Length <= question.MaxLength;
            status.Text = line.Length > question.MaxLength ? "Question shortened. Review before sending." : "Review your question.";
        }
        catch (OperationCanceledException)
        {
            if (revision == service.Revision) question.Text = prefix;
            status.Text = "Recording cancelled.";
        }
        catch (Exception e) when (AssistantOptions.Expected(e))
        {
            if (revision == service.Revision) question.Text = prefix;
            status.Text = "STT unavailable. Type your question instead.";
        }
        finally
        {
            recording = null;
            stop = null;
            question.IsReadOnly = false;
            ask.IsEnabled = true;
            mic.Content = "STT";
        }
        if (send && connected) await AskAsync();
    }

    private async Task AskAsync()
    {
        if (request is not null) { request.Cancel(); return; }
        if (recording is not null) return;
        var promptText = question.Text?.Trim();
        if (string.IsNullOrWhiteSpace(promptText)) { question.Focus(); return; }
        if (Selection.Length == 0) { await owner.ConfigureAssistantAsync(); return; }
        loading?.Cancel();
        using var operation = new CancellationTokenSource();
        var token = operation.Token;
        request = operation;
        ask.Content = "Cancel";
        mic.IsEnabled = notes.IsEnabled = false;
        ClearAnswer();
        UpdateSuggestion();
        status.Text = "Finding evidence…";
        try
        {
            var options = service.Options;
            var revision = service.Revision;
            var filter = Filter(balanced: true);
            var results = await service.Store.QueryAsync(filter, token);
            token.ThrowIfCancellationRequested();
            var live = service.Waiting.Where(x => filter.Projects.Contains(x.ProjectId) && service.StillWaiting(x)).ToArray();
            var packet = AssistantEvidence.Build(options, results.Items, live);
            var total = results.Summary.Sum(s => s.Count);
            var rows = packet.Sources.Select(s => packet.References[s.Id]).ToArray();
            showingAnswer = true;
            summary.Text = $"{total:N0} recorded · {live.Length} waiting now · {rows.Length} selected";
            summary.Text += service.Coverage.Length > 0 ? "\n" + service.Coverage : "\nGaps possible while AL was closed";
            foreach (var source in packet.Sources)
            {
                var row = packet.References[source.Id];
                citations[(row.ProjectId, row.Key)] = source.Id;
            }
            ShowRows(rows);
            response.Text = AssistantEvidence.Overview(options, results, packet);
            answerScroll.MaxHeight = 110;
            answerScroll.IsVisible = !string.IsNullOrEmpty(response.Text);
            answerScroll.Offset = default;
            previousQuestion = promptText;
            handoff.IsVisible = rows.Length > 0;
            if (rows.Length == 0) { status.Text = "No matching evidence. Check projects, time range and source access."; return; }
            if (options.Profile is not { } profile)
            {
                status.Text = "Showing local facts. Select an assistant profile in Settings for an AI answer.";
                return;
            }
            var disclosed = rows.Select(i => i.ProjectId).Distinct().ToArray();
            if (!service.Approved(disclosed) || rows.Any(row => row.Kind == "decision"))
            {
                var preview = $"Provider: {AskProvider.Label(profile)}\nThe CLI may send this question and evidence to the cloud. " +
                    "Sharing is allowed for these projects until settings change or AL closes. Decisions always need review. " +
                    "Sharing a CLI login with another process can require signing in again.\n\n" + promptText + "\n\n" +
                    string.Join("\n\n", packet.Sources.Select(s => $"[{s.Id}] {s.Project}\n{s.Text}"));
                if (!await owner.ReviewAssistantTextAsync("Review sources for Ask AL", preview, "Allow and ask"))
                {
                    status.Text = "Nothing sent.";
                    return;
                }
                token.ThrowIfCancellationRequested();
                service.Approve(disclosed);
            }
            status.Text = "Asking " + AskProvider.Label(profile) + "…";
            if (!await service.StillAllowedAsync(revision, token)) return;
            if (live.Any(item => !service.StillWaiting(item)))
            {
                status.Text = "A waiting pane changed. Ask again for current information.";
                return;
            }
            var answer = await Answer(profile, promptText, packet.Sources, token);
            token.ThrowIfCancellationRequested();
            response.Text = answer.Text;
            answerScroll.MaxHeight = 175;
            answerScroll.IsVisible = true;
            answerScroll.Offset = default;
            ShowRows(answer.Sources.Select(id => packet.References[id]));
            status.Text = $"{AskProvider.Label(profile)} · {answer.Sources.Length} sources · Open a source to verify";
            if (question.Text?.Trim() == promptText) question.Text = "";
        }
        catch (OperationCanceledException) { if (connected) status.Text = "Question cancelled."; }
        catch (AskFailure failure) { status.Text = failure.Message; }
        catch (Exception e) when (AssistantOptions.Expected(e)) { status.Text = "Could not read the selected evidence."; }
        finally
        {
            request = null;
            if (connected && !showingAnswer && dirty) Reload();
            ask.Content = "Ask";
            mic.IsEnabled = notes.IsEnabled = true;
        }
    }
}
