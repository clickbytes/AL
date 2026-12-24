using System.Reflection;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>A search result above the live screen stays in view while output arrives.</summary>
internal static class TerminalSearchViewChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int ScreenRows = 8;

    internal static void Run()
    {
        Check(TerminalHistoryPage.Limit, held: true);
        // The history reaches the page limit while the match is already selected.
        Check(TerminalHistoryPage.Limit - 2, held: true);
        // A shorter history only grows, so the view follows new output as before.
        Check(TerminalHistoryPage.Limit / 2, held: false);
        Console.WriteLine("PASS terminal search: an older match stays selected and in view, resume releases it");
    }

    private static void Check(int historyRows, bool held)
    {
        var view = new TerminalView { CanWrite = true };
        var panel = new TerminalSearchPanel();
        var window = new Window { Width = 400, Height = 200, Content = new Grid { Children = { view, panel } } };
        var controller = new SessionController();
        try
        {
            window.Show();
            var state = (AttachmentState)typeof(SessionController).GetField("state", Members)!.GetValue(controller)!;
            var session = new SessionInfo(Guid.NewGuid(), "cmd", 1, 1, 1, true, false);
            state.Reset(session);
            var all = Enumerable.Range(0, historyRows + 40).Select(row => $"line {row}").ToArray();
            all[5] = "needle old";
            var written = 0;
            // At the page limit each new row drops the oldest one, so every row changes its number.
            void Output(int rows)
            {
                written += rows;
                var end = historyRows + written;
                var history = all[Math.Max(0, end - TerminalHistoryPage.Limit)..end];
                state.Apply(new(session, new TerminalFrame(1 + written, 40, ScreenRows, 0, 0, true, false, false,
                    [new TerminalRun(0, 0, "needle live", 0xCDD8E3, 0x15191F)], history), Signals: TerminalSignals.None));
                view.ShowLive(controller);
                Dispatcher.UIThread.RunJobs();
            }
            int Above() => (int)typeof(TerminalView).GetField("historyOffset", Members)!.GetValue(view)!;
            var latest = () => controller.Frame;

            Output(0);
            panel.Open(view);
            var query = panel.GetVisualDescendants().OfType<TextBox>().Single();
            query.Text = "needle";
            Dispatcher.UIThread.RunJobs();
            void Step(KeyModifiers modifiers) => query.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, KeyModifiers = modifiers
            });
            void ExpectOldInView(string label)
            {
                var history = view.SearchFrame!.History;
                var top = history.Length - Above();
                var row = Array.IndexOf(history, "needle old");
                Require(row >= top && row < top + ScreenRows, $"{label}: the match left the view");
                Require(panel.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text is "1 of 2" or "1/2"),
                    $"{label}: the older match is no longer selected");
            }

            Step(KeyModifiers.None);
            ExpectOldInView("selected");
            if (held && historyRows < TerminalHistoryPage.Limit) Output(TerminalHistoryPage.Limit - historyRows);
            Output(3);
            ExpectOldInView("after output");
            Require(ReferenceEquals(view.SearchFrame, latest()) != held,
                held ? "the view did not stay" : "a growing history was held");
            if (!held) return;

            // Closing the search keeps the place, as after a jump to a prompt. Resume live output releases it.
            panel.Dismiss();
            Output(1);
            Require(Above() > 0 && !ReferenceEquals(view.SearchFrame, latest()), "closing the search moved the view");
            view.ScrollToBottom();
            Require(Above() == 0 && ReferenceEquals(view.SearchFrame, latest()), "resume did not show live output");

            // A match on the live screen releases the view.
            panel.Open(view);
            query.Text = "needle";
            Dispatcher.UIThread.RunJobs();
            Step(KeyModifiers.None);
            Output(1);
            Require(!ReferenceEquals(view.SearchFrame, latest()), "the second older match was not held");
            Step(KeyModifiers.Shift);
            Require(Above() == 0 && ReferenceEquals(view.SearchFrame, latest()), "the live match stayed pinned");
            Output(1);
            Require(ReferenceEquals(view.SearchFrame, latest()), "output stopped after the live match");
        }
        finally
        {
            panel.Dismiss(restoreFocus: false);
            window.Close();
            controller.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static void Require(bool condition, string failure)
    {
        if (!condition) throw new InvalidOperationException("Search view: " + failure + ".");
    }
}
