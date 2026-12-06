using System.Text.Json;

namespace ID6ModeTray;

/// <summary>
/// Per-user Mode Tray preferences, stored in
/// %LOCALAPPDATA%\ID6ModeTray\settings.json so they survive updates and
/// work when the app folder is not writable.
/// </summary>
internal sealed class AppSettings
{
    public const double MinPopupScale = 0.8;
    public const double MaxPopupScale = 1.3;
    public const double DefaultPopupScale = 1.0;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public double PopupScale { get; set; } = DefaultPopupScale;

    /// <summary>Last position of the custom-profile editor window (DIP), or null before first use.</summary>
    public double? EditorLeft { get; set; }

    public double? EditorTop { get; set; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ID6ModeTray",
        "settings.json");

    /// <summary>Clamps to 80%-130% and rounds to whole percent; invalid input falls back to 100%.</summary>
    public static double ClampScale(double value) =>
        double.IsFinite(value)
            ? Math.Round(Math.Clamp(value, MinPopupScale, MaxPopupScale), 2)
            : DefaultPopupScale;

    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (!File.Exists(path))
            {
                return new AppSettings();
            }

            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings();
            settings.PopupScale = ClampScale(settings.PopupScale);
            return settings;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Settings load failed, using defaults: {ex.Message}");
            return new AppSettings();
        }
    }

    public bool Save(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(temporary, path, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Settings save failed: {ex.Message}");
            return false;
        }
    }
}
