using System.Globalization;
using System.Text.Json;

namespace ID6ModeTray;

internal enum FanCurveSide
{
    Cpu,
    Gpu
}

internal readonly record struct FanLevel(int Id, int UpT, int DownT, int Duty);

/// <summary>One <c>Fan/Table</c> payload: the fan table linked to the active profile.</summary>
internal sealed class FanTableSnapshot
{
    public const int LevelCount = 16;

    public required string Name { get; init; }

    public bool FanControlRespective { get; init; }

    public int CpuMaxLevel { get; init; }

    public int GpuMaxLevel { get; init; }

    public required IReadOnlyList<FanLevel> Cpu { get; init; }

    public required IReadOnlyList<FanLevel> Gpu { get; init; }

    public IReadOnlyList<FanLevel> Levels(FanCurveSide side) => side == FanCurveSide.Cpu ? Cpu : Gpu;

    public int MaxLevel(FanCurveSide side) => side == FanCurveSide.Cpu ? CpuMaxLevel : GpuMaxLevel;

    public int[] Duties(FanCurveSide side) => Levels(side).Select(level => level.Duty).ToArray();

    public static FanTableSnapshot Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var name = root.GetProperty("Name").GetString();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidDataException("Fan/Table has no Name.");
        }

        return new FanTableSnapshot
        {
            Name = name,
            FanControlRespective = root.TryGetProperty("FanControlRespective", out var respective) &&
                                   respective.ValueKind == JsonValueKind.True,
            CpuMaxLevel = ReadInt(root, "CpuTemp_DefaultMaxLevel"),
            GpuMaxLevel = ReadInt(root, "GpuTemp_DefaultMaxLevel"),
            Cpu = ReadLevels(root, "CPU"),
            Gpu = ReadLevels(root, "GPU")
        };
    }

    private static int ReadInt(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : 0;

    private static IReadOnlyList<FanLevel> ReadLevels(JsonElement root, string name)
    {
        var levels = root.GetProperty(name).EnumerateArray()
            .Select(level => new FanLevel(
                ReadInt(level, "ID"),
                ReadInt(level, "UpT"),
                ReadInt(level, "DownT"),
                ReadInt(level, "Duty")))
            .ToList();
        if (levels.Count != LevelCount)
        {
            throw new InvalidDataException($"Fan/Table {name} has {levels.Count} levels, expected {LevelCount}.");
        }

        return levels;
    }
}

/// <summary>
/// Fan-curve rules taken from the vendor custom-mode page: the chart edits the first
/// <see cref="EditablePoints"/> duties (10 for the usual max level 11), and the remaining levels
/// are sent back as well. The vendor UI pads them with the last edited value, which silently
/// lowers the top level (research risk R1); here they keep their table value and are only raised
/// when needed to stay monotonic.
/// </summary>
internal static class FanCurveRules
{
    public const int MinimumDuty = 0;
    public const int MaximumDuty = 100;

    /// <summary>How many points the vendor chart shows: one per (80 / (maxLevel − 1)) °C step from 10 to 90.</summary>
    public static int EditablePoints(FanTableSnapshot table, FanCurveSide side)
    {
        var maxLevel = table.MaxLevel(side);
        if (maxLevel < 2)
        {
            return 0;
        }

        var step = 80 / (maxLevel - 1);
        return step <= 0 ? 0 : Math.Min((int)Math.Ceiling(80.0 / step), FanTableSnapshot.LevelCount);
    }

    /// <summary>Label for an editable point: the level's rising threshold, as the table defines it.</summary>
    public static string PointLabel(FanTableSnapshot table, FanCurveSide side, int index)
    {
        var upT = table.Levels(side)[index].UpT;
        return index == 0 || upT is 0 or 255 ? (index == 0 ? "起始" : "—") : $"{upT}°C";
    }

    /// <summary>
    /// Set point <paramref name="index"/> to <paramref name="duty"/> and push neighbours so the
    /// curve never goes down as temperature rises.
    /// </summary>
    public static int[] SetPoint(IReadOnlyList<int> duties, int index, int duty)
    {
        var result = duties.ToArray();
        var value = Math.Clamp(duty, MinimumDuty, MaximumDuty);
        result[index] = value;
        for (var i = index + 1; i < result.Length; i++)
        {
            result[i] = Math.Max(result[i], value);
        }

        for (var i = index - 1; i >= 0; i--)
        {
            result[i] = Math.Min(result[i], value);
        }

        return result;
    }

    /// <summary>All 16 duties to send: edited points first, untouched levels kept (never lowered).</summary>
    public static int[] BuildFullCurve(FanTableSnapshot table, FanCurveSide side, IReadOnlyList<int> edited)
    {
        var original = table.Duties(side);
        var editable = EditablePoints(table, side);
        if (edited.Count != editable)
        {
            throw new ArgumentException($"Expected {editable} points, got {edited.Count}.", nameof(edited));
        }

        var full = new int[FanTableSnapshot.LevelCount];
        var floor = MinimumDuty;
        for (var i = 0; i < full.Length; i++)
        {
            var value = i < editable
                ? Math.Clamp(edited[i], MinimumDuty, MaximumDuty)
                : Math.Clamp(original[i], MinimumDuty, MaximumDuty);
            floor = Math.Max(floor, value);
            full[i] = floor;
        }

        return full;
    }

    public static byte[] GetTablePayload() => Json(writer => writer.WriteString("Action", "GET_FAN_SPEED_CURVE_SETTING"));

    /// <summary><c>{"Action":"SET_FAN_SPEED_CURVE_SETTING","Name":..,"Type":"CPU"|"GPU","T0":"..",..,"T15":".."}</c></summary>
    public static byte[] BuildCurvePayload(string tableName, FanCurveSide side, IReadOnlyList<int> fullCurve)
    {
        if (fullCurve.Count != FanTableSnapshot.LevelCount)
        {
            throw new ArgumentException("A fan curve has 16 levels.", nameof(fullCurve));
        }

        return Json(writer =>
        {
            writer.WriteString("Action", "SET_FAN_SPEED_CURVE_SETTING");
            writer.WriteString("Name", tableName);
            writer.WriteString("Type", side == FanCurveSide.Cpu ? "CPU" : "GPU");
            for (var i = 0; i < fullCurve.Count; i++)
            {
                writer.WriteString($"T{i}", fullCurve[i].ToString(CultureInfo.InvariantCulture));
            }
        });
    }

    /// <summary><c>{"Action":"SET_FAN_CONTROL_RESPECTIVE","Name":..,"FanControlRespective":true|false}</c></summary>
    public static byte[] BuildRespectivePayload(string tableName, bool respective) => Json(writer =>
    {
        writer.WriteString("Action", "SET_FAN_CONTROL_RESPECTIVE");
        writer.WriteString("Name", tableName);
        writer.WriteBoolean("FanControlRespective", respective);
    });

    /// <summary>The vendor "恢复" button: reset the active profile, then its fan table.</summary>
    public static IReadOnlyList<byte[]> BuildRestorePayloads(string tableName) =>
    [
        Json(writer => writer.WriteString("Action", "RESTORE_OPERATING_MODE_DETAIL")),
        Json(writer =>
        {
            writer.WriteString("Action", "RESTORE_FAN_SPEED_CURVE_SETTING");
            writer.WriteString("Name", tableName);
        })
    ];

    /// <summary>Levels whose duty after the write differs from what was sent.</summary>
    public static IReadOnlyList<int> Verify(FanTableSnapshot after, FanCurveSide side, IReadOnlyList<int> fullCurve)
    {
        var duties = after.Duties(side);
        return Enumerable.Range(0, FanTableSnapshot.LevelCount).Where(i => duties[i] != fullCurve[i]).ToList();
    }

    private static byte[] Json(Action<Utf8JsonWriter> write)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }
}
