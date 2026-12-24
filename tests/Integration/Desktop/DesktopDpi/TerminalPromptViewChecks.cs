using System.Globalization;
using System.IO.Pipes;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.Desktop;

/// <summary>Jumping between prompts in a real view, against a substitute host with 250 rows of history.</summary>
internal static class TerminalPromptViewChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int History = 250;

    internal static void Run()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new Avalonia.Threading.AvaloniaSynchronizationContext());
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var names = (Control: $"al-prompts-{Guid.NewGuid():N}", Data: $"al-prompts-{Guid.NewGuid():N}");
        using var control = Server(names.Control);
        using var data = Server(names.Data);
        var rows = Enumerable.Range(0, History).Select(row => $"line {row}").ToArray();
        var session = new SessionInfo(Guid.NewGuid(), "cmd", 1, 1, 1, true, false);
        var (generation, client) = (Guid.NewGuid(), Guid.NewGuid());
        var asked = 0;
        var bare = false;
        TaskCompletionSource? gate = null;
        var reported = 1L;
        var server = Task.Run(async () =>
        {
            await control.WaitForConnectionAsync(limit.Token);
            await data.WaitForConnectionAsync(limit.Token);
            try
            {
                while (true)
                {
                    var request = await Wire.ReadRequestAsync(control, limit.Token);
                    var reply = new Reply(request.RequestId, generation, client);
                    if (request.Op == "terminal.prompts")
                    {
                        asked++;
                        if (gate is { } answer) await answer.Task.WaitAsync(limit.Token);
                    }
                    await Wire.SendAsync(control, request.Op switch
                    {
                        "shells" => reply with { Shells = ["cmd"] },
                        "list" => reply with { Sessions = [] },
                        "terminal.prompts" when bare => reply with
                        {
                            Prompts = new(reported, History, [], null, false)
                        },
                        "terminal.prompts" => reply with
                        {
                            Prompts = new(reported, History, [10, 120, 200, 249, 252], null, false)
                        },
                        TerminalHistoryPage.Operation => reply with { History = Page(request.Text!) },
                        _ => reply with { Error = SessionErrorCodes.UnknownOp }
                    }, limit.Token);
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
        });

        TerminalHistoryPage Page(string cursor)
        {
            var parts = cursor.Split('/').Select(part => int.Parse(part, CultureInfo.InvariantCulture)).ToArray();
            var end = History - parts[1];
            var start = Math.Max(0, end - parts[2]);
            return new(parts[0], History, start, rows[start..end], false);
        }

        var controller = new SessionController(new SessionConnection(async ct =>
        {
            var lanes = new object[2];
            var lane = typeof(SessionClient).Assembly.GetType("AL.Session.Client.Lane", true)!;
            var index = 0;
            foreach (var name in (string[])[names.Control, names.Data])
            {
                var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(ct);
                lanes[index++] = Activator.CreateInstance(lane, pipe, default((int, long)), null)!;
            }
            return new Connection((SessionClient)typeof(SessionClient).GetConstructors(Members).Single()
                .Invoke([lanes[0], lanes[1], new Reply(Guid.NewGuid(), generation, client)]));
        }));
        // The checks hold the answer on purpose, so only the one about a busy host uses a short limit.
        var view = new TerminalView { CanWrite = true, PromptKeyHold = TimeSpan.FromMinutes(1) };
        var window = new Window { Width = 400, Height = 200, Content = view };
        var sent = new List<string>();
        view.Input += text => { sent.Add(text); return Task.CompletedTask; };
        try
        {
            window.Show();
            Wait(controller.StartAsync());
            var state = (AttachmentState)typeof(SessionController).GetField("state", Members)!.GetValue(controller)!;
            state.Reset(session);
            void Show(long offset, bool alternate = false)
            {
                state.Apply(new(session, new TerminalFrame(offset, 40, 8, 0, 0, true, alternate, false, [],
                    alternate ? [] : rows[^100..], false), Signals: TerminalSignals.None));
                view.ShowLive(controller);
                Dispatcher.UIThread.RunJobs();
            }
            int Above() => (int)typeof(TerminalView).GetField("historyOffset", Members)!.GetValue(view)!;
            void Jump(bool previousPrompt, int above, string label)
            {
                Wait(view.JumpToPromptAsync(previousPrompt));
                var history = view.SearchFrame!.History;
                Check(Above() == above && (above == 0 || history[history.Length - above] == $"line {History - above}"),
                    $"{label}: {Above()} rows above instead of {above}");
            }

            Show(1);
            Jump(true, 1, "the nearest prompt");
            Jump(true, 50, "an earlier prompt");
            Jump(true, 130, "a prompt in a page that was not loaded");
            Jump(true, 240, "a prompt two pages further");
            Jump(true, 240, "no earlier prompt");
            Check(view.Feedback.Text == "NO EARLIER PROMPT" && asked == 1, "the rows are asked once for one frame");
            Show(2);
            Jump(false, 130, "new output keeps a view that is far back");
            Jump(false, 50, "a later prompt");
            Jump(false, 1, "the last prompt");
            Jump(false, 0, "the live screen");
            Check(asked == 1 && sent.Count == 0, "a jump sends no input");

            // The live screen shows offset 2, and the substitute reports offset 1: output is still arriving.
            Jump(true, 0, "rows of another offset are not used");
            Check(view.Feedback.Text == "OUTPUT IS STILL ARRIVING · TRY AGAIN", "arriving output is said");

            bare = true;
            reported = 2;
            Jump(true, 0, "a terminal without marks");
            Check(view.Feedback.Text == "NO PROMPT MARKERS", "a terminal without marks is said");
            bare = false;
            reported = 3;
            Press(Key.Up);
            Check(sent is ["\u001b[1;6A"], "a terminal without marks then keeps the keys");
            sent.Clear();
            Show(3);
            Jump(true, 1, "the command asks again");
            Jump(false, 0, "and back");
            Press(Key.Up);
            Settle(() => Above() == 1, "the key jumps");
            Press(Key.Down);
            Settle(() => Above() == 0, "the key jumps back");
            Check(sent.Count == 0, "the keys of a jump stay in AL");
            Show(4, alternate: true);
            Press(Key.Up);
            Check(sent is ["\u001b[1;6A"], "a full-screen program keeps the keys");
            sent.Clear();
            view.Paste += () => { sent.Add("paste"); return Task.CompletedTask; };

            // A terminal that was never asked: the first press and everything after it reach the program in order.
            void Attach(long offset)
            {
                session = session with { Id = Guid.NewGuid() };
                state.Reset(session);
                Show(offset);
                sent.Clear();
            }
            Task HoldAnswer()
            {
                gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Press(Key.Up);
                Press(Key.Down);
                view.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "x" });
                Press(Key.Up);
                var paste = view.RequestPasteAsync();
                Dispatcher.UIThread.RunJobs();
                Check(sent.Count == 0 && !paste.IsCompleted, "input waits for the answer: " + Sent());
                gate.SetResult();
                gate = null;
                return paste;
            }
            string Sent() => string.Join(" + ", sent).Replace("\u001b", "ESC");

            bare = true;
            reported = 5;
            Attach(5);
            var before = asked;
            Wait(HoldAnswer());
            Check(sent is ["\u001b[1;6A", "\u001b[1;6B", "x", "\u001b[1;6A", "paste"] && asked == before + 1,
                "every press reaches a program without marks, in order: " + Sent());
            sent.Clear();
            Press(Key.Down);
            Check(sent is ["\u001b[1;6B"] && asked == before + 1, "later presses are not held: " + Sent());
            sent.Clear();
            Wait(view.JumpToPromptAsync(previous: true));
            Wait(view.JumpToPromptAsync(previous: false));
            Check(sent.Count == 0, "the palette commands send no key: " + Sent());
            Attach(6);
            reported = 6;
            Wait(view.JumpToPromptAsync(previous: true));
            Check(sent.Count == 0, "the first palette command sends no key: " + Sent());

            // With marks the held prompt keys stay in AL, and the typed text is still sent.
            bare = false;
            reported = 7;
            Attach(7);
            Wait(HoldAnswer());
            Settle(() => Above() == 1, "the held key jumps");
            Check(sent is ["x", "paste"], "a terminal with marks gets only what was typed: " + Sent());

            // Input held for a terminal that is no longer shown is dropped.
            Attach(8);
            bare = true;
            reported = 8;
            gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Press(Key.Up);
            var moved = view.RequestPasteAsync();
            Attach(9);
            gate.SetResult();
            gate = null;
            Settle(() => !(bool)typeof(TerminalView).GetField("jumping", Members)!.GetValue(view)!, "the question ends");
            Wait(moved);
            Check(sent.Count == 0, "keys and a paste never move to another terminal: " + Sent());

            // A busy host does not keep what was typed. The prompt key that waited too long is not sent.
            Attach(10);
            reported = 10;
            view.PromptKeyHold = TimeSpan.FromMilliseconds(30);
            gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Press(Key.Up);
            view.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "c" });
            Settle(() => sent.Count != 0, "typed input is released while the host is busy");
            Check(sent is ["c"], "a busy host does not hold what was typed: " + Sent());
            gate.SetResult();
            gate = null;
            Settle(() => !(bool)typeof(TerminalView).GetField("jumping", Members)!.GetValue(view)!, "the late answer ends");
            Check(sent is ["c"], "a late answer sends nothing more: " + Sent());
            Press(Key.Down);
            Check(sent is ["c", "\u001b[1;6B"], "after the late answer the keys go to the program: " + Sent());
        }
        finally
        {
            window.Close();
            Wait(controller.DisposeAsync().AsTask());
            control.Dispose();
            data.Dispose();
            SynchronizationContext.SetSynchronizationContext(previous);
        }
        Console.WriteLine("PASS previous and next prompt: history pages, pinned view, no marks, full-screen keys and unmarked key order");

        void Press(Key key)
        {
            view.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = KeyModifiers.Control | KeyModifiers.Shift
            });
            Dispatcher.UIThread.RunJobs();
        }

        void Wait(Task task)
        {
            Settle(() => task.IsCompleted, "a call did not end");
            task.GetAwaiter().GetResult();
        }

        void Settle(Func<bool> done, string label)
        {
            var until = DateTime.UtcNow.AddSeconds(10);
            while (!done())
            {
                Check(DateTime.UtcNow < until, label);
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(5);
            }
        }
    }

    private static NamedPipeServerStream Server(string name) => new(name, PipeDirection.InOut, 1,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
