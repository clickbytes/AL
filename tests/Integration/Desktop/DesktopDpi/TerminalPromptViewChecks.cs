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
        var older = false;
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
                    if (request.Op == "terminal.prompts") asked++;
                    await Wire.SendAsync(control, request.Op switch
                    {
                        "shells" => reply with { Shells = ["cmd"] },
                        "list" => reply with { Sessions = [] },
                        "terminal.prompts" when !older => reply with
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
        var view = new TerminalView { CanWrite = true };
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

            older = true;
            Jump(true, 0, "an older host");
            Check(view.Feedback.Text == "NO PROMPT MARKERS", "an older host is said");
            older = false;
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
        }
        finally
        {
            window.Close();
            Wait(controller.DisposeAsync().AsTask());
            control.Dispose();
            data.Dispose();
            SynchronizationContext.SetSynchronizationContext(previous);
        }
        Console.WriteLine("PASS previous and next prompt: history pages, pinned view, older host and full-screen keys");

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
