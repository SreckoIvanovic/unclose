namespace Unclose.Core;

/// <summary>What can be seen of a window from the outside.</summary>
public readonly record struct WindowFacts(
    string ClassName,
    bool HasTitle,
    bool HasOwner,
    bool IsVisible,
    bool IsCloaked,
    bool IsToolWindow,
    bool NeverTakesFocus,
    bool IsForcedOnTaskbar,
    bool IsChild,
    int Width,
    int Height,
    bool OwnerIsVisible = false);

/// <summary>Tells real windows from dialogs, menus, helper windows and parts of Windows itself.</summary>
public static class WindowFilter
{
    private static readonly HashSet<string> SystemClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
        "XamlExplorerHostIslandWindow", "Windows.UI.Core.CoreWindow", "ForegroundStaging", "MultitaskingViewFrame", "TaskSwitcherWnd",
        "Shell_InputSwitchTopLevelWindow", "SysShadow", "tooltips_class32", "#32768", "ComboLBox", "OperationStatusWindow",
    };

    /// <summary>Null when the window is one people open and close, otherwise the reason it is not.</summary>
    public static string? WhyNot(WindowFacts w)
    {
        if (w.IsChild) return "part of another window";
        if (SystemClasses.Contains(w.ClassName)) return "part of Windows";
        if (!w.IsVisible) return "not visible";
        if (w.IsCloaked) return "hidden by Windows";
        // Many dialogs have their own button on the taskbar. So do the main windows of some older programs, but those belong to a hidden window.
        if (w.OwnerIsVisible) return "dialog";
        if (!w.IsForcedOnTaskbar)
        {
            if (w.HasOwner) return "dialog";
            if (w.IsToolWindow) return "helper window";
            if (w.NeverTakesFocus) return "overlay";
        }
        if (!w.HasTitle) return "no title";
        if (w.Width < 60 || w.Height < 40) return "too small";
        return null;
    }
}
