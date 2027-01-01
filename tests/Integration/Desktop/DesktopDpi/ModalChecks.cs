using AL.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class ModalChecks
{
    internal static void Run()
    {
        foreach (var theme in TerminalTheme.All)
        {
            var surface = Color.Parse(theme.Surface);
            var field = AlDialogHost.InputColor(surface);
            if (field.R + field.G + field.B <= surface.R + surface.G + surface.B)
                throw new InvalidOperationException($"Input surface did not lighten in {theme.Name}.");
        }
        var original = new TextBox { Text = "Workspace" };
        var first = new Window { Width = 480, Height = 300 };
        var second = new Window { Width = 320, Height = 220, Content = new TextBox() };
        var host = new AlDialogHost(first, original);
        first.Content = host;
        first.Show();
        second.Show();
        try
        {
            void Flush()
            {
                Dispatcher.UIThread.RunJobs();
                first.UpdateLayout();
            }
            void KeyDown(Key key, PhysicalKey physical)
            {
                first.KeyPress(key, RawInputModifiers.None, physical, "");
                first.KeyRelease(key, RawInputModifiers.None, physical, "");
                Flush();
            }
            first.Activate();
            original.Focus();
            Flush();
            var size = original.Bounds.Size;
            var rename = WorkspaceSnapshotDialog.NameAsync(new WindowDialogs(first, () => TerminalTheme.Carbon), "Rename session", "Session name", "Rename", "Test");
            Flush();
            var input = host.Surface!.GetVisualDescendants().OfType<TextBox>().Single();
            var shade = (ISolidColorBrush)((Grid)host.Children[1]).Background!;
            if (shade.Color != Color.FromArgb(38, 0, 0, 0) || original.IsEffectivelyEnabled ||
                ((Control)second.Content!).IsEffectivelyEnabled == false || original.Bounds.Size != size ||
                input.SelectionEnd - input.SelectionStart != 4 || first.OwnedWindows.Count != 0)
                throw new InvalidOperationException("Rename overlay presentation or isolation failed.");
            if (Environment.GetEnvironmentVariable("AL_MODAL_EVIDENCE") is { Length: > 0 } evidence)
            {
                using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(
                    new PixelSize((int)first.ClientSize.Width, (int)first.ClientSize.Height));
                bitmap.Render(first);
                bitmap.Save(Path.Combine(Directory.CreateDirectory(evidence).FullName, "rename.png"));
            }
            input.Text = " ";
            Flush();
            KeyDown(Key.Enter, PhysicalKey.Enter);
            if (rename.IsCompleted) throw new InvalidOperationException("Invalid name submitted.");
            input.Text = " Backend ";
            Flush();
            KeyDown(Key.Enter, PhysicalKey.Enter);
            if (!rename.IsCompletedSuccessfully || rename.Result != "Backend" || !original.IsFocused)
                throw new InvalidOperationException("Enter did not submit and restore focus.");
            rename = WorkspaceSnapshotDialog.NameAsync(new WindowDialogs(first, () => TerminalTheme.Carbon), "Rename session");
            Flush();
            KeyDown(Key.Escape, PhysicalKey.Escape);
            if (!rename.IsCompletedSuccessfully || rename.Result is not null || !original.IsFocused)
                throw new InvalidOperationException("Escape did not cancel and restore focus.");
            rename = WorkspaceSnapshotDialog.NameAsync(new WindowDialogs(first, () => TerminalTheme.Carbon), "Rename session");
            Flush();
            first.MouseDown(new Point(4, 4), MouseButton.Left);
            first.MouseUp(new Point(4, 4), MouseButton.Left);
            Flush();
            if (!rename.IsCompletedSuccessfully || rename.Result is not null)
                throw new InvalidOperationException("Clicking the backdrop did not dismiss the name prompt.");
            var paste = ConfirmationDialog.ShowAsync(first, TerminalTheme.All.Single(t => t.Name == "Arctic"), "Paste multiple lines?",
                "The shell may execute pasted lines.", "Paste", ConfirmationKind.Neutral);
            Flush();
            if (first.FocusManager?.GetFocusedElement() is not Button { IsCancel: true })
                throw new InvalidOperationException("Paste must start with Cancel focused.");
            KeyDown(Key.Escape, PhysicalKey.Escape);
            if (!paste.IsCompletedSuccessfully || paste.Result || !original.IsFocused)
                throw new InvalidOperationException("Paste cancellation did not restore the previous focus.");
            var terminate = ConfirmationDialog.ShowAsync(first, TerminalTheme.Carbon, "End terminal",
                "The shell process and its children will stop.", "Stop process", ConfirmationKind.Destructive);
            Flush();
            var stop = host.Surface!.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Stop process"));
            if (stop.IsDefault || stop.GetValue(WorkspaceButtonStyle.VariantProperty) != WorkspaceButtonVariant.Danger ||
                first.FocusManager?.GetFocusedElement() is not Button { IsCancel: true })
                throw new InvalidOperationException("A renamed destructive action must remain non-default, with Cancel focused.");
            KeyDown(Key.Enter, PhysicalKey.Enter);
            if (!terminate.IsCompletedSuccessfully || terminate.Result)
                throw new InvalidOperationException("Enter must activate Cancel on a destructive prompt.");
            var markerRename = WorkspaceSnapshotDialog.NameWithMarkerAsync(new WindowDialogs(first, () => TerminalTheme.Carbon), "Rename screen", "Display name", "Rename", "Build", "tests");
            Flush();
            var markerPicker = host.Surface!.GetVisualDescendants().OfType<WorkspaceMarkerPicker>().Single();
            if (markerPicker.SelectedMarkerId != "tests") throw new InvalidOperationException("Marker picker did not restore the saved preset.");
            markerPicker.SelectedIndex = 2;
            host.Surface!.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "WorkspaceSnapshotName").Text = "Package";
            host.Surface!.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Rename"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
            if (!markerRename.IsCompletedSuccessfully || markerRename.Result != ("Package", "package"))
                throw new InvalidOperationException("Accepted screen rename did not return its selected marker.");
            Console.WriteLine("PASS rename overlay, 15% dimming, size, focus, validation, Escape and independent window");
        }
        finally
        {
            first.Close();
            second.Close();
        }
    }
}
