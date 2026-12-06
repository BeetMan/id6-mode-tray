using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ID6ModeTray;

internal static class ControlCenterProfileNames
{
    private const string PackageFamilyName = "CCU.WinUI_wrbgcf7aesyd8";
    private static IReadOnlyDictionary<int, string> cachedAliases =
        new Dictionary<int, string>();

    internal static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Packages",
        PackageFamilyName,
        "Settings",
        "settings.dat");

    /// <summary>
    /// Last aliases read successfully. Control Center holds settings.dat open exclusively while it
    /// runs, so after a tray restart this file is the only way to show the names it set.
    /// </summary>
    internal static string CachePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ID6ModeTray",
        "profile-names.json");

    public static IReadOnlyDictionary<int, string> Load() => Load(SettingsPath, CachePath);

    /// <param name="cachePath">Where to persist the aliases; null keeps the cache in memory only (tests).</param>
    internal static IReadOnlyDictionary<int, string> Load(string path, string? cachePath = null)
    {
        var aliases = new Dictionary<int, string>();
        IReadOnlyDictionary<int, string> Succeed()
        {
            Remember(aliases, cachePath);
            return aliases;
        }

        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var memory = new MemoryStream();
            stream.CopyTo(memory);

            var hiveText = Encoding.Unicode.GetString(memory.ToArray());
            const string customMarker = "\"Mode\": \"Custom\"";
            var markerIndex = hiveText.IndexOf(customMarker, StringComparison.Ordinal);
            if (markerIndex < 0)
            {
                return Succeed();
            }

            var arrayStart = hiveText.LastIndexOf('[', markerIndex);
            var arrayEnd = hiveText.IndexOf(']', markerIndex);
            if (arrayStart < 0 || arrayEnd <= arrayStart)
            {
                return Succeed();
            }

            var profiles = JsonNode.Parse(hiveText[arrayStart..(arrayEnd + 1)])?.AsArray();
            if (profiles is null)
            {
                return Succeed();
            }

            foreach (var profile in profiles)
            {
                if (!string.Equals(
                        profile?["Mode"]?.GetValue<string>(),
                        "Custom",
                        StringComparison.OrdinalIgnoreCase) ||
                    !int.TryParse(profile?["Index"]?.GetValue<string>(), out var index))
                {
                    continue;
                }

                var alias = profile?["AliasName"]?.GetValue<string>()?.Trim();
                if (!string.IsNullOrWhiteSpace(alias))
                {
                    aliases[index] = alias;
                }
            }

            DiagnosticLog.Write(
                $"Loaded {aliases.Count} custom profile aliases from Control Center settings.");
            Remember(aliases, cachePath);
        }
        catch (Exception ex)
        {
            if (cachedAliases.Count == 0 && cachePath is not null)
            {
                cachedAliases = ReadCache(cachePath);
            }

            DiagnosticLog.Write(
                $"Control Center profile alias discovery failed; using {cachedAliases.Count} cached aliases: {ex.Message}");
            return cachedAliases;
        }

        return aliases;
    }

    private static void Remember(Dictionary<int, string> aliases, string? cachePath)
    {
        var changed = !aliases.OrderBy(pair => pair.Key).SequenceEqual(cachedAliases.OrderBy(pair => pair.Key));
        cachedAliases = aliases;
        if (cachePath is null || (!changed && File.Exists(cachePath)))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
            var temporary = cachePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(aliases));
            File.Move(temporary, cachePath, overwrite: true);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Profile alias cache save failed: {ex.Message}");
        }
    }

    internal static IReadOnlyDictionary<int, string> ReadCache(string cachePath)
    {
        try
        {
            return File.Exists(cachePath)
                ? JsonSerializer.Deserialize<Dictionary<int, string>>(File.ReadAllText(cachePath)) ?? []
                : new Dictionary<int, string>();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Profile alias cache unreadable: {ex.Message}");
            return new Dictionary<int, string>();
        }
    }

    /// <summary>Test hook: forget the in-memory cache, as after a tray restart.</summary>
    internal static void ResetMemoryCache() => cachedAliases = new Dictionary<int, string>();
}
