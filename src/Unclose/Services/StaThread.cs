using System.Windows.Threading;

namespace Unclose.Services;

/// <summary>A background thread with its own message loop. Window events and Explorer's COM objects need one.</summary>
public sealed class StaThread : IDisposable
{
    private readonly Thread _thread;
    public Dispatcher Dispatcher { get; private set; } = null!;

    public StaThread(string name)
    {
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            Dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher));
            Dispatcher.UnhandledException += (_, e) => { Log.Error(name, e.Exception); e.Handled = true; };
            ready.Set();
            Dispatcher.Run();
        }) { IsBackground = true, Name = name };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
    }

    public void Post(Action action) => Dispatcher.BeginInvoke(action);
    public Task<T> Run<T>(Func<T> f) => Dispatcher.InvokeAsync(f).Task;
    public Task<T> Run<T>(Func<Task<T>> f) => Dispatcher.InvokeAsync(f).Task.Unwrap();

    public void Dispose() => Dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
}
