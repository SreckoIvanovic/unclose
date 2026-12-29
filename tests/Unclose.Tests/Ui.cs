using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Unclose.Core;
using Unclose.UI;

namespace Unclose.Tests;

/// <summary>Runs something on a thread with the resources of the app, but without showing any window.</summary>
internal static class Ui
{
    private static readonly Lazy<Dispatcher> Thread = new(() =>
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Unclose;component/UI/Theme.xaml") });
            Skin.Use(Themes.Enamel);
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.Result;
    });

    public static T Run<T>(Func<T> work) => Thread.Value.Invoke(work);
    public static void Run(Action work) => Thread.Value.Invoke(work);

    /// <summary>Lays out something and draws it as it would be on the screen.</summary>
    public static RenderTargetBitmap Draw(FrameworkElement part, double scale = 2, Brush? behind = null, Size? room = null)
    {
        part.Measure(room ?? new Size(double.PositiveInfinity, double.PositiveInfinity));
        part.Arrange(new Rect(room ?? part.DesiredSize));
        part.UpdateLayout();
        Settle();
        var size = room ?? part.DesiredSize;
        var picture = new RenderTargetBitmap((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        if (behind != null)
        {
            var back = new DrawingVisual();
            using (var dc = back.RenderOpen()) dc.DrawRectangle(behind, null, new Rect(size));
            picture.Render(back);
        }
        picture.Render(part);
        return picture;
    }

    /// <summary>Lets everything that is still waiting to be drawn or bound have its turn.</summary>
    public static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    /// <summary>Keeps a picture when somebody wants to look at it: set UNCLOSE_PICTURES to a folder.</summary>
    public static void Keep(BitmapSource picture, string name)
    {
        if (Environment.GetEnvironmentVariable("UNCLOSE_PICTURES") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        png.Save(file);
    }
}
