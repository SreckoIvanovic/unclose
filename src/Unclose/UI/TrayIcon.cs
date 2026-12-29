using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Unclose.Native;

namespace Unclose.UI;

public sealed record TrayState(string Shortcut, bool Paused, bool AnythingToReopen, int Together);
public sealed record TrayActions(Action ReopenLast, Action ReopenTogether, Action ShowList, Action TogglePause, Action Settings, Action Watch, Action Forget, Action Quit);

/// <summary>The icon next to the clock, with a menu that looks like the rest of the app.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly System.Windows.Forms.NotifyIcon _icon;
    private readonly HwndSource _owner;
    private readonly Func<TrayState> _state;
    private readonly TrayActions _actions;

    public TrayIcon(HwndSource owner, Func<TrayState> state, TrayActions actions)
    {
        (_owner, _state, _actions) = (owner, state, actions);
        using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/Unclose.ico")).Stream;
        _icon = new System.Windows.Forms.NotifyIcon { Icon = new System.Drawing.Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize), Visible = true };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == System.Windows.Forms.MouseButtons.Left) _actions.ShowList();
            else if (e.Button == System.Windows.Forms.MouseButtons.Right) ShowMenu();
        };
        Refresh();
    }

    public void Refresh()
    {
        var s = _state();
        _icon.Text = s.Paused ? "Unclose (paused)" : $"Unclose - {s.Shortcut} reopens";
    }

    private void ShowMenu()
    {
        var s = _state();
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        void Add(string text, Action action, string? keys = null, bool enabled = true, bool check = false)
        {
            var item = new MenuItem { Header = text, InputGestureText = keys ?? "", IsEnabled = enabled, IsChecked = check };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add("Reopen last closed", _actions.ReopenLast, s.Shortcut, s.AnythingToReopen);
        if (s.Together > 1) Add($"Reopen the last {s.Together}, closed together", _actions.ReopenTogether);
        Add("Recently closed", _actions.ShowList, "hold", s.AnythingToReopen);
        menu.Items.Add(new Separator());
        Add("Pause", _actions.TogglePause, check: s.Paused);
        Add("Settings", _actions.Settings);
        Add("What Unclose sees", _actions.Watch);
        Add("Forget everything", _actions.Forget, enabled: s.AnythingToReopen);
        menu.Items.Add(new Separator());
        Add("Quit", _actions.Quit);

        // Without a window of ours in front, the menu would stay open after a click elsewhere
        Win32.SetForegroundWindow(_owner.Handle);
        menu.IsOpen = true;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
