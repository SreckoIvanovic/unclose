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
        Skin.TitleBar(this);
        Skin.Scale(All);
    }
}
