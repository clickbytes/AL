using AL.Desktop;
using AL.Session.Contracts;
using Avalonia.Input;
using static TerminalCheckScreen;

internal static class TerminalLinkHoverChecks
{
    internal static void Run()
    {
        var surface = new TerminalSurface(() => { });
        var selection = new TerminalSelection(surface);
        var feedback = new PaneFeedback();
        var scrollback = Scrollback(surface, selection, feedback);
        var log = new List<string>();
        var allowed = false;
        var links = new TerminalLinkHover(surface, scrollback, feedback, () => log.Add("focus"),
            target =>
            {
                log.Add("ask " + target);
                return Task.FromResult(allowed);
            },
            hover => log.Add("hover " + hover?.Target))
        {
            OpenTarget = target => log.Add("open " + target)
        };
        surface.Frame = Frame(1, [], false, "go http://a.io/b", "EADDRINUSE 3000", "run 'app.js',");
        string Log()
        {
            var text = string.Join(", ", log);
            log.Clear();
            return text;
        }

        // A destination shows only while Ctrl is down.
        links.Track(At(5, 0), false);
        Same("", Log());
        links.Track(At(5, 0), true);
        Same("hover http://a.io/b", Log());
        Same(true, links.Hover!.Web);
        links.Hold(false);
        Same("hover ", Log());

        // Only a Ctrl+click on the address opens it.
        Same(false, links.Press(PointerUpdateKind.LeftButtonPressed, false, At(5, 0), KeyModifiers.None));
        Same(false, links.Press(PointerUpdateKind.LeftButtonPressed, false, At(5, 0),
            KeyModifiers.Control | KeyModifiers.Alt));
        Same(false, links.Press(PointerUpdateKind.LeftButtonPressed, false, At(18, 0), KeyModifiers.Control));
        Same("", Log());
        Same(true, links.Press(PointerUpdateKind.LeftButtonPressed, false, At(5, 0), KeyModifiers.Control));
        Same("focus, open http://a.io/b", Log());

        // A right click keeps what it hit and where, and each is taken once.
        Same(false, links.Press(PointerUpdateKind.RightButtonPressed, true, At(5, 0), KeyModifiers.None));
        Same("http://a.io/b", links.ContextLink?.Address);
        Same("http://a.io/b", links.TakeContextHit()?.Link?.Address);
        Same<string?>(null, links.ContextLink?.Address);
        Same(At(5, 0), links.ContextPoint(fromMenu: true)!.Value);
        Same(false, links.ContextPoint(fromMenu: true).HasValue);

        // A program that shows another address than it opens is asked about, and other addresses are refused.
        var cells = new CellSelection(new(0, 0), new(0, 3));
        links.OpenAsync(new("http://b.io/", "http://a.io/", cells, true)).GetAwaiter().GetResult();
        Same("ask http://b.io/", Log());
        allowed = true;
        links.OpenAsync(new("http://b.io/", "http://a.io/", cells, true)).GetAwaiter().GetResult();
        Same("ask http://b.io/, open http://b.io/", Log());
        links.OpenAsync(new("file:///c:/windows", "text", cells, true)).GetAwaiter().GetResult();
        Same("", Log());
        Same("LINK NOT OPENED · WEB ADDRESSES ONLY", feedback.Text);

        // A command takes the selection, else what was hit, else the word under the pointer or at the cursor.
        var context = new TerminalContextText(surface, selection, scrollback, links);
        links.Track(At(0, 1), false);
        Same("EADDRINUSE 3000", context.For(null, fromMenu: false));
        links.Track(At(6, 2), false);
        Same("app.js", context.For(null, fromMenu: false));
        links.Track(null, false);
        Same("go", context.For(null, fromMenu: false));
        links.Track(At(5, 0), false);
        var hit = links.Hovered();
        Same("http://a.io/b", context.For(hit, fromMenu: false));
        selection.Press(new(2, 0), clicks: 3);
        Same("run 'app.js',", context.For(hit, fromMenu: false));
        Console.WriteLine("PASS terminal link hover: Ctrl, clicks, right click, asked addresses and command text");
    }
}
