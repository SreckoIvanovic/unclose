using System.Collections.ObjectModel;
using System.Windows;
using Unclose.Services;

namespace Unclose.UI;

public partial class WatchWindow : Window
{
    public WatchWindow(ObservableCollection<WatchNote> notes)
    {
        InitializeComponent();
        Notes.ItemsSource = notes;
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
    }
}
