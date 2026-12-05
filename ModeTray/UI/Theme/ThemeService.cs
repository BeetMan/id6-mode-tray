using Microsoft.Win32;

namespace ID6ModeTray;

/// <summary>
/// Tracks the Windows app and taskbar light/dark settings. The Fluent theme
/// follows the system on its own (ThemeMode.System); this only drives the
/// mode colors and tray icon, which are chosen in code.
/// </summary>
internal sealed class ThemeService : IDisposable
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public ThemeService()
    {
        Refresh();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public event EventHandler? Changed;

    public bool AppsDark { get; private set; }

    public bool TaskbarDark { get; private set; }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;

    internal static bool ReadDark(string valueName, bool fallback)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue(valueName) is int value ? value == 0 : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
        {
            if (Refresh())
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private bool Refresh()
    {
        var apps = ReadDark("AppsUseLightTheme", fallback: false);
        var taskbar = ReadDark("SystemUsesLightTheme", fallback: true);
        var changed = apps != AppsDark || taskbar != TaskbarDark;
        AppsDark = apps;
        TaskbarDark = taskbar;
        return changed;
    }
}
