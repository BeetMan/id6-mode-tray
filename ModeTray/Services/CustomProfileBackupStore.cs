using System.Globalization;
using System.Text.Json;

namespace ID6ModeTray;

/// <summary>
/// The values of one custom profile, saved just before "恢复默认" so the restore can be undone.
/// Values are in displayed units (PL4 as shown, TCC as °C), the same units the editor writes.
/// </summary>
internal sealed record CustomProfileBackup(
    int ProfileIndex,
    DateTime CreatedAt,
    Dictionary<string, int> Values,
    int[] CpuCurve,
    int[] GpuCurve,
    bool FanControlRespective)
{
    public int? Value(CustomProfileField field) => Values.TryGetValue(field.ToString(), out var value) ? value : null;

    public static CustomProfileBackup Capture(int profileIndex, FanStatusSnapshot status, FanTableSnapshot table, DateTime now)
    {
        var values = new Dictionary<string, int>();
        foreach (var info in CustomProfileFields.All)
        {
            if (CustomProfileRules.CurrentValue(status, info.Field) is { } value)
            {
                values[info.Field.ToString()] = value;
            }
        }

        return new CustomProfileBackup(
            profileIndex,
            now,
            values,
            table.Duties(FanCurveSide.Cpu).Take(FanCurveRules.EditablePoints(table, FanCurveSide.Cpu)).ToArray(),
            table.Duties(FanCurveSide.Gpu).Take(FanCurveRules.EditablePoints(table, FanCurveSide.Gpu)).ToArray(),
            table.FanControlRespective);
    }
}

/// <summary>Restore-defaults backups in %LOCALAPPDATA%\ID6ModeTray\backups, newest kept per profile.</summary>
internal sealed class CustomProfileBackupStore(string directory)
{
    private const int KeepPerProfile = 10;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ID6ModeTray",
        "backups");

    public string Directory { get; } = directory;

    public string Save(CustomProfileBackup backup)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var path = Path.Combine(
            Directory,
            $"Profile{backup.ProfileIndex + 1}-{backup.CreatedAt.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(backup, JsonOptions));
        foreach (var old in Files(backup.ProfileIndex).Skip(KeepPerProfile))
        {
            File.Delete(old);
        }

        return path;
    }

    /// <summary>The newest readable backup of a profile, or null.</summary>
    public CustomProfileBackup? Latest(int profileIndex)
    {
        foreach (var path in Files(profileIndex))
        {
            try
            {
                var backup = JsonSerializer.Deserialize<CustomProfileBackup>(File.ReadAllText(path));
                if (backup is not null && backup.ProfileIndex == profileIndex)
                {
                    return backup;
                }
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Backup {path} unreadable: {ex.Message}");
            }
        }

        return null;
    }

    // File names sort by timestamp, so descending order is newest first.
    private IEnumerable<string> Files(int profileIndex) =>
        System.IO.Directory.Exists(Directory)
            ? System.IO.Directory.EnumerateFiles(Directory, $"Profile{profileIndex + 1}-*.json")
                .OrderByDescending(path => Path.GetFileName(path), StringComparer.Ordinal)
                .ToList()
            : [];
}
