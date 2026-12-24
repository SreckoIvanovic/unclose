using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Unclose.Core;
using Unclose.Native;
using Unclose.Services;

namespace Unclose.UI;

/// <summary>The last ten closed things, for picking one.</summary>
public partial class ListWindow : Window
{
    private const int RowsToShow = 10;

    public sealed class Row(ClosedItem item, DateTime now) : INotifyPropertyChanged
    {
        public ClosedItem Item { get; } = item;
        public string Name { get; } = ItemText.Name(item);
        public string Detail { get; } = ItemText.Detail(item);
        public string Ago { get; } = ItemText.Ago(now - item.ClosedAt);
        public string Spoken => $"{Name}, {Detail}, {Ago}";
        public ImageSource? Icon { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged;

        public async void LoadIcon()
        {
            Icon = await Icons.For(Item);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
        }
    }

    private readonly ObservableCollection<Row> _rows = [];
    private readonly Action<ClosedItem> _reopen, _forget;
    private bool _closing;

    public ListWindow(IEnumerable<ClosedItem> items, Action<ClosedItem> reopen, Action<ClosedItem> forget)
    {
        InitializeComponent();
        _reopen = reopen;
        _forget = forget;
        foreach (var item in items.Take(RowsToShow)) _rows.Add(new Row(item, DateTime.UtcNow));
        Rows.ItemsSource = _rows;
        ShowState();
        foreach (var row in _rows) row.LoadIcon();

        PreviewKeyDown += OnKey;
        Rows.PreviewMouseMove += (_, e) => { if (RowUnder(e) is { } row) Rows.SelectedItem = row; };
        Rows.PreviewMouseLeftButtonUp += (_, e) => { if (RowUnder(e) is { } row) Pick(row); };
        Deactivated += (_, _) => Dismiss();
        Loaded += (_, _) => { Select(0); Win32.SetForegroundWindow(new WindowInteropHelper(this).Handle); Activate(); };
        SourceInitialized += (_, _) => Center();
        SizeChanged += (_, _) => Center();
        Closing += (_, _) => _closing = true;
    }

    /// <summary>The shortcut pressed again while the list is open: one further down.</summary>
    public void SelectNext() => Select(_rows.Count == 0 ? -1 : (Rows.SelectedIndex + 1) % _rows.Count);

    public void Dismiss() { if (!_closing) Close(); }

    private void Select(int index)
    {
        if (index < 0 || index >= _rows.Count) { Focus(); return; }
        Rows.SelectedIndex = index;
        Rows.UpdateLayout();
        (Rows.ItemContainerGenerator.ContainerFromIndex(index) as ListBoxItem)?.Focus();
    }

    private void ShowState()
    {
        bool any = _rows.Count > 0;
        Empty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        Rows.Visibility = Hint.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: Dismiss(); break;
            case Key.Enter when Rows.SelectedItem is Row row: Pick(row); break;
            case Key.Delete when Rows.SelectedItem is Row row:
                int at = Rows.SelectedIndex;
                _rows.Remove(row);
                _forget(row.Item);
                ShowState();
                Select(Math.Min(at, _rows.Count - 1));
                break;
            default: return;
        }
        e.Handled = true;
    }

    private void Pick(Row row)
    {
        Dismiss();
        _reopen(row.Item);
    }

    private static Row? RowUnder(MouseEventArgs e) => (e.OriginalSource as FrameworkElement)?.DataContext as Row;

    private void Center()
    {
        var h = new WindowInteropHelper(this).Handle;
        Win32.GetCursorPos(out var mouse);
        var mi = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (h == IntPtr.Zero || !Win32.GetMonitorInfo(Win32.MonitorFromPoint(mouse, 2), ref mi) || !Win32.GetWindowRect(h, out var r)) return;
        var a = mi.rcWork;
        Win32.SetWindowPos(h, IntPtr.Zero, a.Left + (a.Right - a.Left - (r.Right - r.Left)) / 2, a.Top + (a.Bottom - a.Top - (r.Bottom - r.Top)) / 3, 0, 0,
            Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
    }
}
