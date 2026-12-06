using System.Windows.Media;

namespace ID6ModeTray;

internal enum ModeKind
{
    Office,
    Gaming,
    TurboSilent,
    TurboExtreme,
    Custom,
    Unknown
}

/// <summary>
/// Mode identity colors from docs/design/ui-spec.md. Light values are used
/// on light surfaces and dark values on dark surfaces; every pair keeps at
/// least 4.5:1 contrast against its OnAccent color and card background.
/// </summary>
internal static class ModePalette
{
    public static ModeKind KindOf(ModeDefinition mode) => mode.OperatingMode switch
    {
        0 => ModeKind.Office,
        1 => ModeKind.Gaming,
        2 when mode.Silent == 1 => ModeKind.TurboSilent,
        2 => ModeKind.TurboExtreme,
        3 => ModeKind.Custom,
        _ => ModeKind.Unknown
    };

    public static Color Accent(ModeKind kind, bool dark) => (kind, dark) switch
    {
        (ModeKind.Office, false) => Rgb(0x00, 0x7A, 0x87),
        (ModeKind.Office, true) => Rgb(0x4C, 0xC9, 0xD6),
        (ModeKind.Gaming, false) => Rgb(0x6A, 0x4C, 0xC7),
        (ModeKind.Gaming, true) => Rgb(0xB8, 0xA4, 0xFF),
        (ModeKind.TurboSilent, false) => Rgb(0x9A, 0x5B, 0x00),
        (ModeKind.TurboSilent, true) => Rgb(0xFF, 0xB8, 0x4D),
        (ModeKind.TurboExtreme, false) => Rgb(0xC4, 0x2B, 0x1C),
        (ModeKind.TurboExtreme, true) => Rgb(0xFF, 0x8F, 0x80),
        (ModeKind.Custom, false) => Rgb(0x00, 0x5F, 0xB8),
        (ModeKind.Custom, true) => Rgb(0x60, 0xCD, 0xFF),
        (_, false) => Rgb(0x70, 0x70, 0x70),
        (_, true) => Rgb(0x9E, 0x9E, 0x9E)
    };

    public static Color OnAccent(bool dark) => dark ? Colors.Black : Colors.White;

    public static Color Warning(bool dark) => dark ? Rgb(0xFC, 0xE1, 0x00) : Rgb(0x9D, 0x5D, 0x00);

    public static Color Critical(bool dark) => dark ? Rgb(0xFF, 0x99, 0xA4) : Rgb(0xC4, 0x2B, 0x1C);

    public static string Glyph(ModeKind kind) => kind switch
    {
        ModeKind.Office => "",
        ModeKind.Gaming => "",
        ModeKind.TurboSilent => "",
        ModeKind.TurboExtreme => "",
        ModeKind.Custom => "",
        _ => ""
    };

    public static string Subtitle(ModeKind kind) => kind switch
    {
        ModeKind.Office => "安静 · 省电",
        ModeKind.Gaming => "均衡性能",
        ModeKind.TurboSilent => "高性能 · 低噪",
        ModeKind.TurboExtreme => "最大性能",
        _ => string.Empty
    };

    /// <summary>Brand teal-to-blue gradient from assets/id6-mode-icon.svg.</summary>
    public static Brush BrandGradient { get; } = CreateBrandGradient();

    private static Brush CreateBrandGradient()
    {
        var brush = new LinearGradientBrush(Rgb(0x23, 0xE1, 0xB9), Rgb(0x24, 0x78, 0xFF), new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
        brush.Freeze();
        return brush;
    }

    public static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
}
