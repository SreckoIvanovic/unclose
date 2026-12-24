using System.Reflection;
using System.Runtime.InteropServices;
using Unclose.Native;

namespace Unclose.Services;

/// <summary>Asks Word, Excel and PowerPoint which document is in a window. The only certain way when several are open.</summary>
public static class OfficeSource
{
    public enum Answer { Document, NoDocument, Unknown }

    private static string? DocumentClass(string windowClass) => windowClass switch
    {
        "OpusApp" => "_WwG",
        "XLMAIN" => "EXCEL7",
        "PPTFrameClass" => "mdiClass",
        _ => null,
    };

    public static bool IsOffice(string windowClass) => DocumentClass(windowClass) != null;

    /// <summary>Waits for the other program, so never call it on a thread that has something else to do.</summary>
    public static (Answer Answer, string? Path) Read(IntPtr window)
    {
        string? wanted = DocumentClass(Win32.ClassName(window));
        if (wanted == null || Win32.IsHungAppWindow(window)) return (Answer.Unknown, null);

        var pane = IntPtr.Zero;
        Win32.EnumChildWindows(window, (h, _) =>
        {
            if (Win32.ClassName(h) != wanted) return true;
            pane = h;
            return false;
        }, IntPtr.Zero);
        if (pane == IntPtr.Zero) return (Answer.NoDocument, null);

        var dispatch = new Guid("00020400-0000-0000-C000-000000000046");
        object? view = null, document = null;
        try
        {
            if (Win32.AccessibleObjectFromWindow(pane, Win32.OBJID_NATIVEOM, ref dispatch, out view) != 0 || view == null) return (Answer.Unknown, null);
            document = Get(view, wanted switch { "_WwG" => "Document", "EXCEL7" => "Parent", _ => "Presentation" });
            if (document == null || Get(document, "FullName") is not string full) return (Answer.Unknown, null);
            // A document that was never saved has a name but no place: "Document1". There is nothing to open again,
            // and whatever was in this window before it is no longer the right answer.
            return full.Contains('\\') || full.Contains("://") ? (Answer.Document, full) : (Answer.NoDocument, null);
        }
        catch (Exception ex) when (ex is COMException or TargetInvocationException or MissingMethodException or InvalidCastException)
        {
            return (Answer.Unknown, null); // busy, or a dialog is open; asked again on the next change
        }
        finally
        {
            // Office stays in memory for as long as somebody holds one of its objects
            if (document != null) Marshal.FinalReleaseComObject(document);
            if (view != null) Marshal.FinalReleaseComObject(view);
        }
    }

    // Not "dynamic": its binder keeps the object's type information, which also belongs to Office, until some later garbage collection
    private static object? Get(object o, string property) => o.GetType().InvokeMember(property, BindingFlags.GetProperty, null, o, null);
}
