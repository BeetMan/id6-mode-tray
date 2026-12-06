using System.Globalization;
using System.Text.Json;

namespace ID6ModeTray;

/// <summary>
/// One <c>Fan/Status</c> payload from GCUBridge. The service sends almost every value as a
/// string (<c>"CPU_PL1":"100"</c>), a few as booleans, and <c>OperatingMode</c> can be
/// <c>null</c> right after a profile switch.
/// </summary>
internal sealed class FanStatusSnapshot
{
    private readonly IReadOnlyDictionary<string, string?> values;

    private FanStatusSnapshot(IReadOnlyDictionary<string, string?> values) => this.values = values;

    public static FanStatusSnapshot Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Fan/Status is not a JSON object.");
        }

        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            values[property.Name] = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => property.Value.GetRawText()
            };
        }

        return new FanStatusSnapshot(values);
    }

    public static FanStatusSnapshot FromValues(IReadOnlyDictionary<string, string?> values) =>
        new(new Dictionary<string, string?>(values, StringComparer.Ordinal));

    public string? Get(string key) => values.GetValueOrDefault(key);

    public int? GetInt(string key) =>
        int.TryParse(Get(key)?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    public int? OperatingMode => GetInt("OperatingMode");

    public int? CustomProfileIndex => GetInt("CustomProfileIndex");

    public string? ProfileName => Get("ProfileName");

    public bool IsOverClockingOn => GetInt("OverClockingSwitch") == 1;
}

/// <summary>A <c>Fan/Status</c> reply plus the last <c>Tray/Status</c> mode seen on the same connection.</summary>
internal readonly record struct FanStatusReading(FanStatusSnapshot Status, int? TrayOperatingMode);
