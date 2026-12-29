using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Unclose.Core;
using Unclose.Services;

namespace Unclose.UI;

/// <summary>Shows the settings. Every change goes to the caller at once, there is no Save button.</summary>
public partial class SettingsWindow : Window
{
    private readonly Action<Action<Settings>> _change;
    private readonly Func<string, bool> _tryShortcut;
    private readonly Action<bool> _typingShortcut;
    private readonly DispatcherTimer _typed = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private string _shortcut;

    /// <param name="change">Applies and saves one change.</param>
    /// <param name="tryShortcut">Switches to a shortcut, false when another program has it.</param>
    /// <param name="autoStart">Starting with Windows, which only Windows knows about: asks, or switches it, and says how it is now.</param>
    /// <param name="typingShortcut">Says when keys are being typed into the shortcut box.</param>
    public SettingsWindow(Settings settings, Action<Action<Settings>> change, Func<string, bool> tryShortcut, Action<bool> typingShortcut, Func<bool?, Task<bool>> autoStart)
    {
        InitializeComponent();
        (_change, _tryShortcut, _typingShortcut, _shortcut) = (change, tryShortcut, typingShortcut, settings.Shortcut);

        ShortcutBox.Text = _shortcut;
        ShowHint(null);
        foreach (int n in Settings.RememberChoices)
        {
            var choice = new RadioButton { Content = n.ToString(), Style = (Style)FindResource("Choice"), IsChecked = settings.Remember == n };
            choice.Checked += (_, _) => _change(s => s.Remember = n);
            RememberChoices.Children.Add(choice);
        }
        foreach (var theme in Themes.All)
        {
            var sample = new RadioButton { Content = new ThemeSample(theme), Tag = theme.Name, Style = (Style)FindResource("Sample"), IsChecked = settings.Theme == theme.Name };
            AutomationProperties.SetName(sample, "Theme: " + theme.Name);
            AutomationProperties.SetHelpText(sample, theme.Description);
            sample.Checked += (_, _) => _change(s => s.Theme = theme.Name);
            ThemeChoices.Children.Add(sample);
        }
        ShowTheme();
        Skin.Changed += ShowTheme;
        Closed += (_, _) => Skin.Changed -= ShowTheme;
        if (!Skin.Fits(840))
        {
            // The text is too large for two columns, so the themes go below
            (ThemeGroup.Width, ThemeGroup.Margin) = (double.NaN, new Thickness(0, 0, 0, 12));
            Grid.SetColumn(ThemeGroup, 0);
            Grid.SetRow(ThemeGroup, 1);
        }
        Skin.Scale(All, 510);
        (MaxHeight, MaxWidth) = (Skin.Room.Height, Skin.Room.Width);

        KeepSwitch.IsChecked = settings.KeepAfterRestart;
        CardSwitch.IsChecked = settings.ShowCard;
        ExcludedBox.Text = string.Join(Environment.NewLine, settings.Excluded);
        OwnBox.Text = string.Join(Environment.NewLine, settings.OwnShortcut);
        VersionText.Text = "Unclose " + Assembly.GetExecutingAssembly().GetName().Version?.ToString(3);

        OnSwitch(KeepSwitch, on => _change(s => s.KeepAfterRestart = on));
        OnSwitch(CardSwitch, on => _change(s => s.ShowCard = on));
        LoadAutoStart(autoStart);
        _typed.Tick += (_, _) => SaveLists();
        ExcludedBox.TextChanged += (_, _) => { _typed.Stop(); _typed.Start(); };
        OwnBox.TextChanged += (_, _) => { _typed.Stop(); _typed.Start(); };
        Closing += (_, _) => { if (_typed.IsEnabled) SaveLists(); _typingShortcut(false); };

        ShortcutBox.GotKeyboardFocus += (_, _) => { _typingShortcut(true); ShortcutBox.Text = "Press the new keys"; };
        ShortcutBox.LostKeyboardFocus += (_, _) => { _typingShortcut(false); ShortcutBox.Text = _shortcut; };
        ShortcutBox.PreviewKeyDown += OnShortcutKey;
        Skin.TitleBar(this);
    }

    private void ShowTheme()
    {
        // A contrast theme of Windows comes before ours, so then there is nothing to choose
        ThemeName.Text = Skin.Current.Name;
        ThemeText.Text = Skin.HighContrast ? "Unclose uses the colors of the contrast theme in Windows." : Skin.Current.Description;
        ThemeChoices.Visibility = Skin.HighContrast ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void LoadAutoStart(Func<bool?, Task<bool>> autoStart)
    {
        AutoStartSwitch.IsEnabled = false;
        AutoStartSwitch.IsChecked = await autoStart(null);
        AutoStartSwitch.IsEnabled = true;
        OnSwitch(AutoStartSwitch, async on =>
        {
            if (!on) { if (await autoStart(false)) AutoStartSwitch.IsChecked = true; return; }
            bool refused = !await autoStart(true);
            AutoStartHint.Visibility = refused ? Visibility.Visible : Visibility.Collapsed;
            if (!refused) return;
            AutoStartSwitch.IsChecked = false;
            Announce(AutoStartHint);
        });
    }

    /// <summary>Has a screen reader read a text that just changed.</summary>
    private static void Announce(TextBlock text) => UIElementAutomationPeer.CreatePeerForElement(text)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

    /// <summary>Not Click: a screen reader turns a switch without clicking it.</summary>
    internal static void OnSwitch(ToggleButton button, Action<bool> turned)
    {
        button.Checked += (_, _) => turned(true);
        button.Unchecked += (_, _) => turned(false);
    }

    private void SaveLists()
    {
        _typed.Stop();
        var (excluded, own) = (Lines(ExcludedBox), Lines(OwnBox));
        _change(s => { s.Excluded = excluded; s.OwnShortcut = own; });

        static List<string> Lines(TextBox box) =>
            box.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void OnShortcutKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        if (key == Key.Tab && mods is ModifierKeys.None or ModifierKeys.Shift && key == Key.Tab) return; // moves on to the next setting
        e.Handled = true;
        if (key == Key.Escape) { Keyboard.ClearFocus(); return; }

        var wanted = new Shortcut(mods.HasFlag(ModifierKeys.Control), mods.HasFlag(ModifierKeys.Alt), mods.HasFlag(ModifierKeys.Shift),
            mods.HasFlag(ModifierKeys.Windows), KeyInterop.VirtualKeyFromKey(key));
        if (Shortcut.KeyName(wanted.Key) == null) return; // only Ctrl, Shift and the like so far
        if (Shortcut.Parse(wanted.ToString()) == null) { ShowHint("Use Ctrl, Alt or Win together with another key"); return; }

        _typingShortcut(false);
        if (_tryShortcut(wanted.ToString())) { _shortcut = wanted.ToString(); ShowHint(null); }
        else { _tryShortcut(_shortcut); ShowHint($"Another app is using {wanted}. Pick a different shortcut"); }
        Keyboard.ClearFocus();
        ShortcutBox.Text = _shortcut;
    }

    private void ShowHint(string? problem)
    {
        ShortcutHint.Text = problem ?? "Press to reopen, hold to pick from a list";
        if (problem != null) Announce(ShortcutHint);
    }
}
