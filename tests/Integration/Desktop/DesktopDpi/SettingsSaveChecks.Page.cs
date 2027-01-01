using AL.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static partial class SettingsSaveChecks
{
    // One window with Settings, driven as a person would.
    internal sealed class Page : IDisposable
    {
        internal TerminalWindow Window { get; }

        internal Page(TerminalWindow window)
        {
            Window = window;
            window.Width = 1100;
            window.Height = 760;
            window.Show();
            WorkspaceToolHostChecks.AllowReturn(window);
            Flush();
        }

        internal bool SettingsOpen => Find<Control>("WorkspaceToolHost").IsVisible;

        internal void Flush() => VisualConsistencyChecks.Flush(Window);

        internal void Open(string page)
        {
            var open = (Task)typeof(TerminalWindow).GetMethod("OpenSettingsAsync", Members)!.Invoke(Window, null)!;
            SubstituteSessionHost.Wait(open);
            Flush();
            Window.GetVisualDescendants().OfType<SettingsView>().Single().NavigateTo(new(page));
            Flush();
        }

        internal T Find<T>(string name) where T : Control =>
            Window.GetVisualDescendants().OfType<T>().SingleOrDefault(control => control.Name == name)
            ?? throw new InvalidOperationException($"No {typeof(T).Name} named {name}.");

        internal void Click(string name)
        {
            Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
        }

        internal void Toggle(string name)
        {
            var box = Find<CheckBox>(name);
            box.IsChecked = box.IsChecked != true;
            box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
        }

        internal void Select(string name, int index)
        {
            Find<ComboBox>(name).SelectedIndex = index;
            Flush();
        }

        /// <summary>Types a value and moves on to the next field.</summary>
        internal void LeaveWith(string name, string text)
        {
            var box = Find<TextBox>(name);
            box.BringIntoView();
            box.Focus();
            box.Text = text;
            Find<Button>("SettingsPageappearance").Focus();
            Flush();
        }

        /// <summary>Types a value and presses Enter.</summary>
        internal void Type(string name, string text)
        {
            var box = Find<TextBox>(name);
            box.BringIntoView();
            box.Focus();
            box.Text = text;
            Press(Key.Enter, PhysicalKey.Enter);
        }

        internal void Press(Key key, PhysicalKey physical)
        {
            Window.KeyPress(key, RawInputModifiers.None, physical, "");
            Window.KeyRelease(key, RawInputModifiers.None, physical, "");
            Flush();
        }

        internal void PointAt(string name)
        {
            var control = Find<Button>(name);
            var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;
            Window.MouseMove(point);
            Window.MouseDown(point, MouseButton.Left);
            Window.MouseUp(point, MouseButton.Left);
            Flush();
        }

        public void Dispose()
        {
            Window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
