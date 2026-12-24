using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Unclose.Core;
using Unclose.Native;

namespace Unclose.Services;

/// <summary>Icons as File Explorer shows them. Loaded aside, because a slow network drive must not hold up the screen.</summary>
public static class Icons
{
    private static readonly Lazy<StaThread> Loader = new(() => new StaThread("Icons"));

    public static Task<ImageSource?> For(ClosedItem item, int pixels = 64) => Loader.Value.Run(() => Load(SourceOf(item), pixels) ?? Load(item.ExePath, pixels));

    private static string? SourceOf(ClosedItem i) => i switch
    {
        { Folders.Count: > 0 } => ExplorerSource.ShellPath(i.Folders[Math.Clamp(i.ActiveFolder, 0, i.Folders.Count - 1)]),
        { Document: { } d } when File.Exists(d) => d,
        { AppId: { } id } => @"shell:AppsFolder\" + id,
        _ => i.ExePath,
    };

    private static ImageSource? Load(string? path, int pixels)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var iid = typeof(IShellItemImageFactory).GUID;
        if (Win32.SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var o) != 0 || o is not IShellItemImageFactory factory) return null;
        try
        {
            const int iconOnly = 4;
            if (factory.GetImage(new SIZE { Width = pixels, Height = pixels }, iconOnly, out var bitmap) != 0) return null;
            try { return WithTransparency(bitmap); }
            finally { Win32.DeleteObject(bitmap); }
        }
        catch (Exception ex) when (ex is COMException or ArgumentException) { return null; }
        finally { Marshal.ReleaseComObject(o); }
    }

    private static BitmapSource WithTransparency(IntPtr bitmap)
    {
        var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        // The shell's bitmaps carry transparency, but are not marked as such
        var pixels = new byte[source.PixelWidth * source.PixelHeight * 4];
        source.CopyPixels(pixels, source.PixelWidth * 4, 0);
        var result = BitmapSource.Create(source.PixelWidth, source.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, pixels, source.PixelWidth * 4);
        result.Freeze();
        return result;
    }
}
