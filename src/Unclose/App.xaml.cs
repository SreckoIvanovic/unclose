using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using Unclose.Core;
using Unclose.Services;
using Unclose.UI;

namespace Unclose;

public partial class App : Application
{
    private const int NotesToKeep = 200;

    private Mutex? _single;
    private WindowWatcher? _watcher;
    private WatchWindow? _watchWindow;
    private readonly ObservableCollection<WatchNote> _notes = [];
    private readonly ClosedList _list = new();
    private Settings _settings = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        int dir = Array.IndexOf(e.Args, "--data-dir");
        if (dir >= 0 && dir + 1 < e.Args.Length) AppFolder.Dir = Path.GetFullPath(e.Args[dir + 1]);

        _single = new Mutex(true, "Unclose.SingleInstance", out bool first);
        if (!first) { Shutdown(); return; }

        DispatcherUnhandledException += (_, x) => { Log.Error("Window", x.Exception); x.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, x) => { if (x.ExceptionObject is Exception ex) Log.Error("Fatal", ex); };
        TaskScheduler.UnobservedTaskException += (_, x) => { Log.Error("Task", x.Exception); x.SetObserved(); };

        _settings = Settings.Load(AppFolder.Settings);
        _watcher = new WindowWatcher { Options = new WatchOptions(_settings.Excluded, false, false) };
        _watcher.Closed += item => Dispatcher.BeginInvoke(() => { _list.Add(item); JsonFile.Write(AppFolder.ClosedList, _list.Items); });
        _watcher.Noted += note => Dispatcher.BeginInvoke(() =>
        {
            _notes.Insert(0, note);
            if (_notes.Count > NotesToKeep) _notes.RemoveAt(NotesToKeep);
        });
        _watcher.Start();

        if (e.Args.Contains("--watch")) ShowWatchWindow();
        Log.Write("Started");
    }

    private void ShowWatchWindow()
    {
        if (_watchWindow == null)
        {
            _watchWindow = new WatchWindow(_notes);
            _watchWindow.Closed += (_, _) => _watchWindow = null;
            _watchWindow.Show();
        }
        _watchWindow.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _watcher?.Dispose();
        base.OnExit(e);
    }
}
