using System.Windows;

namespace Unclose.UI;

/// <summary>Shown once. Closing it and bringing it back is the whole lesson.</summary>
public partial class WelcomeWindow : Window
{
    public WelcomeWindow(string shortcut, bool cameBack, Func<bool, Task<bool>>? setAutoStart = null)
    {
        InitializeComponent();
        Skin.TitleBar(this);
        Skin.Scale(All, 460, 460);
        if (!cameBack)
        {
            Heading.Text = $"Close this window,\nthen press {shortcut}.";
            Body.Text = "That is all there is to learn.";
            return;
        }
        Heading.Text = "And it is back.";
        Body.Text = $"The same works for programs, documents and folders with all their tabs. Hold {shortcut} to pick from the last ten. "
            + "Browsers and code editors keep the shortcut for their own tabs.";
        After.Visibility = Visibility.Visible;
        SettingsWindow.OnSwitch(AutoStartSwitch, async on => { if (setAutoStart != null) AutoStartSwitch.IsChecked = await setAutoStart(on); });
        DoneButton.Click += (_, _) => Close();
    }
}
