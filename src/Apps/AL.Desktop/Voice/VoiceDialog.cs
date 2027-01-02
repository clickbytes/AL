using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed record VoiceTarget(TerminalView View, Border Outline, string Label, Func<bool> Current, bool ReducedEffects);

internal sealed class VoiceDialog
{
    private const int MaxCharacters = 4096;
    private readonly IVoiceDialogHost owner;
    private readonly TerminalView view;
    private readonly IVoiceSource source;
    private readonly Window dialog;
    private readonly TextBlock status = new()
    {
        Text = "Record up to 30 seconds with your default microphone. Audio stays on this device.",
        TextWrapping = TextWrapping.Wrap, MinHeight = 32
    };
    private readonly TextBox editor = new()
    {
        Name = "VoiceText", Watermark = "Your words will appear here as you speak…",
        TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top,
        IsReadOnly = true, Height = 142, MaxLength = MaxCharacters
    };
    private readonly Button record = WorkspaceButtonStyle.CreateAction("Record", WorkspaceButtonVariant.Primary);
    private readonly Button more = WorkspaceButtonStyle.CreateAction("Add more", WorkspaceButtonVariant.Secondary);
    private readonly Button insert = WorkspaceButtonStyle.CreateAction("Insert", WorkspaceButtonVariant.Primary);
    private readonly VoiceOverlay live;
    private readonly Func<bool> sameTarget;
    private readonly VoiceKeys keys;
    private bool awaitingStart;
    private bool appending;
    private VoiceFinish finish;
    private string? result;
    private bool dismissOnRelease;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Stopwatch elapsed = new();
    private readonly CancellationTokenSource lifetime = new();
    private TaskCompletionSource? stop;
    private Task? pending;

    internal VoiceDialog(IVoiceDialogHost owner, VoiceTarget target, IVoiceSource source, KeyChord? shortcut)
    {
        this.owner = owner;
        view = target.View;
        this.source = source;
        AutomationProperties.SetName(editor, "STT transcript");
        sameTarget = target.Current;
        keys = new VoiceKeys(shortcut);
        var cancel = WorkspaceButtonStyle.CreateAction("Cancel", WorkspaceButtonVariant.Secondary);
        cancel.IsCancel = true;
        record.Name = "VoiceRecord";
        more.Name = "VoiceMore";
        more.IsVisible = false;
        ToolTip.SetTip(more, "Append another recording to this draft");
        insert.Name = "VoiceInsert";
        insert.IsVisible = insert.IsEnabled = false;
        ToolTip.SetTip(insert, "Insert without sending · Ctrl+Enter");
        dialog = new Window
        {
            Title = $"STT · {target.Label}", Width = 560, SizeToContent = SizeToContent.Height,
            Content = new StackPanel { Margin = new Thickness(16), Spacing = 10, Children =
            {
                status, editor,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8, Children = { cancel, record, more, insert } }
            } }
        };
        live = new VoiceOverlay(target, () => Finish(VoiceFinish.Insert),
            () => Finish(VoiceFinish.Edit), () => owner.Dialogs.Close(dialog));
        cancel.Click += (_, _) => owner.Dialogs.Close(dialog);
        more.Click += (_, _) => Start(append: true);
        insert.Click += (_, _) => Insert();
        editor.TextChanged += (_, _) => RefreshActions();
        record.Click += (_, _) => Start();
        timer.Tick += (_, _) => UpdateCapture();
    }

    internal async Task<string?> RunAsync(bool startImmediately, bool fromShortcut)
    {
        try
        {
            owner.Deactivated += Deactivated;
            awaitingStart = startImmediately;
            if (fromShortcut) keys.StartHold();
            owner.KeyReleased += Released;
            var open = owner.Dialogs.ShowAsync<string?>(dialog, () =>
            {
                awaitingStart = false;
                if (startImmediately) Start(fromDialog: false);
                else record.Focus();
            }, OnKey);
            // Hide the setup card before the first render, even if Loaded is delayed.
            if (awaitingStart) owner.PresentInPlace(dialog, live);
            return await open;
        }
        finally
        {
            owner.Deactivated -= Deactivated;
            owner.KeyReleased -= Released;
            timer.Stop();
            lifetime.Cancel();
            try { if (pending is not null) await pending; }
            finally { lifetime.Dispose(); }
        }
    }

    internal void Disable()
    {
        if (!owner.Dialogs.Contains(dialog) || lifetime.IsCancellationRequested) return;
        timer.Stop();
        lifetime.Cancel();
        // Keep only a finished or edited draft available for copying. A live
        // preview must never be treated as final text or pasted after re-enable.
        var draft = result ?? editor.Text;
        result = null;
        if (string.IsNullOrWhiteSpace(draft))
        {
            if (keys.IsDown)
            {
                dismissOnRelease = true;
                live.Finishing();
                live.ShowWords("STT disabled");
            }
            else owner.Dialogs.Close(dialog);
            return;
        }
        owner.PresentInPlace(dialog, null);
        status.Text = "STT disabled. Copy your draft before closing.";
        editor.Text = draft;
        editor.IsReadOnly = true;
        record.IsVisible = insert.IsVisible = more.IsVisible = false;
        editor.Focus();
    }

    private void Deactivated(object? sender, EventArgs e)
    {
        keys.Reset();
        if (awaitingStart || dismissOnRelease) owner.Dialogs.Close(dialog);
        else if (stop is not null || result is not null) Finish(VoiceFinish.Hold);
    }

    private void Released(object? sender, KeyEventArgs e)
    {
        if (keys.Released(e.Key))
        {
            if (awaitingStart) owner.Dialogs.Close(dialog);
            else if (stop is not null) Finish(VoiceFinish.Insert);
        }
        if (dismissOnRelease && !keys.IsDown) owner.Dialogs.Close(dialog);
        else TryInsertResult();
    }

    private void OnKey(KeyEventArgs e)
    {
        var chord = new KeyChord(e.Key, e.KeyModifiers);
        if (keys.IsRepeat(chord))
        {
            e.Handled = true;
            return;
        }
        if (stop is not null && keys.IsShortcut(chord))
        {
            e.Handled = true;
            keys.Consume(chord);
            Finish(VoiceFinish.Insert);
            return;
        }
        if (e.Key != Key.Enter) return;
        if (awaitingStart || dismissOnRelease)
        {
            e.Handled = true;
            keys.Consume(chord);
            dismissOnRelease = true;
        }
        else if (stop is not null || result is not null)
        {
            e.Handled = true;
            keys.Consume(chord);
            if (e.KeyModifiers == KeyModifiers.None && live.CancelFocused)
            {
                dismissOnRelease = true;
                live.Finishing();
                lifetime.Cancel();
            }
            else if (e.KeyModifiers == KeyModifiers.Shift || e.KeyModifiers == KeyModifiers.None && live.EditFocused)
                Finish(VoiceFinish.Edit);
            else if (e.KeyModifiers == KeyModifiers.None) Finish(VoiceFinish.Insert);
        }
        else if (e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            Insert();
        }
    }

    private void Insert()
    {
        if (stop is null && insert.IsEnabled && insert.IsVisible) owner.Dialogs.Close(dialog, editor.Text);
    }

    private void RefreshActions()
    {
        insert.IsEnabled = !editor.IsReadOnly && !string.IsNullOrWhiteSpace(editor.Text);
        more.IsEnabled = (editor.Text?.Length ?? 0) < MaxCharacters - 1;
    }

    private void Start(bool append = false, bool fromDialog = true)
    {
        if (lifetime.IsCancellationRequested || stop is not null || dismissOnRelease) return;
        if (!owner.IsActive || !sameTarget())
        {
            owner.Dialogs.Close(dialog);
            return;
        }
        appending = append;
        // A time limit or an unsolicited final result is never an instruction to paste.
        finish = VoiceFinish.Hold;
        stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
        pending = RecordAsync(editor.Text ?? "", stop.Task, fromDialog);
    }

    private enum VoiceFinish { Hold, Insert, Edit }

    private void Finish(VoiceFinish action)
    {
        if (lifetime.IsCancellationRequested) return;
        if (result is not null)
        {
            finish = action;
            if (action == VoiceFinish.Hold) live.Ready(result);
            else if (action == VoiceFinish.Edit) ShowEditor(result);
            else TryInsertResult();
            return;
        }
        if (stop is null) return;
        if (!stop.TrySetResult())
        {
            // Losing focus while the final decode is pending revokes a previous quick insert.
            if (action == VoiceFinish.Hold)
            {
                finish = action;
                live.KeepDraft();
            }
            return;
        }
        finish = action;
        elapsed.Stop();
        live.Stopping();
    }

    private void TryInsertResult()
    {
        // A held Enter must never repeat into the shell after the overlay closes.
        if (result is null || keys.IsDown || dismissOnRelease || !owner.Dialogs.Contains(dialog)) return;
        if (!sameTarget()) owner.Dialogs.Close(dialog);
        else if (finish == VoiceFinish.Insert && owner.IsActive) owner.Dialogs.Close(dialog, result);
    }

    private void UpdateCapture()
    {
        if (!sameTarget())
        {
            owner.Dialogs.Close(dialog);
            return;
        }
        live.Place();
        if (!elapsed.IsRunning) return;
        var seconds = elapsed.Elapsed.TotalSeconds;
        if (seconds >= 30) Finish(VoiceFinish.Hold);
        else live.Tick(seconds);
    }

    private async Task RecordAsync(string draft, Task stopped, bool fromDialog)
    {
        more.IsVisible = false;
        record.IsVisible = false;
        insert.IsVisible = insert.IsEnabled = false;
        editor.IsReadOnly = true;
        owner.PresentInPlace(dialog, live);
        live.Begin(appending);
        timer.Start();
        try
        {
            string text = await source.RecordAsync(() =>
            {
                if (stopped.IsCompleted || lifetime.IsCancellationRequested) return;
                elapsed.Restart();
                live.Listening(source.Backend);
            }, level =>
            {
                if (!stopped.IsCompleted && !lifetime.IsCancellationRequested) live.ShowLevel(level);
            }, preview =>
            {
                if (stopped.IsCompleted || lifetime.IsCancellationRequested) return;
                live.ShowWords(preview.Text);
            }, () =>
            {
                if (lifetime.IsCancellationRequested || !owner.Dialogs.Contains(dialog)) return;
                // At the duration cap there may be no user Stop. A later Enter
                // cannot convert the pending draft into an unsolicited paste.
                stop?.TrySetResult();
                elapsed.Stop();
                live.Finishing(finish == VoiceFinish.Insert);
            }, stopped, lifetime.Token);
            if (lifetime.IsCancellationRequested || !owner.Dialogs.Contains(dialog) || dismissOnRelease) return;
            if (!sameTarget()) { owner.Dialogs.Close(dialog); return; }
            var notice = source.Notice;
            // A text that may lack its end is never inserted on its own.
            if (notice is not null && finish == VoiceFinish.Insert) finish = VoiceFinish.Hold;
            var combined = Join(draft, text);
            if (appending || finish == VoiceFinish.Edit || combined.Length > MaxCharacters)
                ShowEditor(combined, combined.Length > MaxCharacters ? "The prompt reached the text limit. Check the last sentence." :
                    notice ?? (string.IsNullOrWhiteSpace(text) ? "No speech detected. Try again or type your prompt." : null));
            else if (string.IsNullOrWhiteSpace(text))
                Dismiss(notice ?? "No speech detected.");
            else
            {
                result = text;
                if (!owner.IsActive) finish = VoiceFinish.Hold;
                if (finish == VoiceFinish.Hold) live.Ready(text);
                else TryInsertResult();
                if (notice is not null)
                {
                    live.EndedEarly();
                    view.Feedback.Announce(notice, failed: true);
                }
            }
        }
        catch (Exception failure) when (failure is IOException or OperationCanceledException or
            System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            if (lifetime.IsCancellationRequested || !owner.Dialogs.Contains(dialog)) return;
            var message = failure is OperationCanceledException ? "Voice recognition timed out." : failure.Message;
            // A model that is still loading is no reason to close the dialog that the person opened.
            if ((appending || fromDialog && failure is VoiceLoadingException) && sameTarget()) ShowEditor(draft, message);
            else Dismiss(message);
        }
        finally
        {
            if (result is null) timer.Stop();
            elapsed.Reset();
            stop = null;
        }
    }

    private void Dismiss(string message)
    {
        live.Finishing();
        live.ShowWords(message);
        if (keys.IsDown) dismissOnRelease = true;
        else owner.Dialogs.Close(dialog);
        if (sameTarget()) view.Feedback.Announce(message, failed: true);
    }

    private void ShowEditor(string text, string? message = null)
    {
        timer.Stop();
        result = null;
        status.Text = message ?? "Review your prompt · Ctrl+Enter to insert without sending";
        owner.PresentInPlace(dialog, null);
        editor.IsReadOnly = false;
        editor.Text = text.Length <= MaxCharacters ? text : text[..MaxCharacters];
        editor.CaretIndex = editor.Text.Length;
        insert.IsVisible = more.IsVisible = true;
        more.Content = string.IsNullOrWhiteSpace(editor.Text) ? "Retry" : "Add more";
        RefreshActions();
        editor.Focus();
    }

    private static string Join(string draft, string addition) =>
        draft.Length == 0 || addition.Length == 0 || char.IsWhiteSpace(draft[^1])
            ? draft + addition : draft + " " + addition;
}
