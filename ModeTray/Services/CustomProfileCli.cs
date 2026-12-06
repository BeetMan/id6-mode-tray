using System.Globalization;

namespace ID6ModeTray;

/// <summary>
/// Command-line access to the custom-profile editor, for testing on real hardware before the
/// editor window exists. <c>--custom-status N</c> is read-only (GETSTATUS); <c>--custom-set</c>
/// writes one field of the active custom profile and verifies it. Switching profile stays with
/// <c>--switch custom:N</c>.
/// </summary>
internal static class CustomProfileCli
{
    internal const string Usage =
        "用法：--custom-status <1-5> | --custom-set <1-5> <字段> <值>\n" +
        "字段：pl1 pl2 pl4 tcc-switch tcc tgp db-switch db oc-switch gpu-core gpu-mem fan-switch fan-speed（开关用 on/off）";

    private static readonly IReadOnlyDictionary<string, CustomProfileField> FieldNames =
        new Dictionary<string, CustomProfileField>(StringComparer.OrdinalIgnoreCase)
        {
            ["pl1"] = CustomProfileField.Pl1,
            ["pl2"] = CustomProfileField.Pl2,
            ["pl4"] = CustomProfileField.Pl4,
            ["tcc-switch"] = CustomProfileField.TccSwitch,
            ["tcc"] = CustomProfileField.Tcc,
            ["tgp"] = CustomProfileField.GpuTgp,
            ["db-switch"] = CustomProfileField.GpuDynamicBoostSwitch,
            ["db"] = CustomProfileField.GpuDynamicBoost,
            ["oc-switch"] = CustomProfileField.HwOcSwitch,
            ["gpu-core"] = CustomProfileField.GpuCoreOffset,
            ["gpu-mem"] = CustomProfileField.GpuMemoryOffset,
            ["fan-switch"] = CustomProfileField.FanSwitchSpeedEnabled,
            ["fan-speed"] = CustomProfileField.FanSwitchSpeed
        };

    public static bool Handles(string command) =>
        command.Equals("--custom-status", StringComparison.OrdinalIgnoreCase) ||
        command.Equals("--custom-set", StringComparison.OrdinalIgnoreCase);

    public static int Run(string[] args, Action<string> output, Func<CustomProfileEditor> createEditor)
    {
        var isStatus = args[0].Equals("--custom-status", StringComparison.OrdinalIgnoreCase);
        if (args.Length != (isStatus ? 2 : 4) || ParseSlot(args[1]) is not { } index)
        {
            return UsageError(output, args);
        }

        CustomProfileField field = default;
        var value = 0;
        if (!isStatus)
        {
            if (!FieldNames.TryGetValue(args[2], out field) || ParseValue(field, args[3]) is not { } parsed)
            {
                return UsageError(output, args);
            }

            value = parsed;
        }

        try
        {
            var editor = createEditor();
            if (isStatus)
            {
                WriteStatus(editor.Read(index), output);
                return 0;
            }

            return WriteApply(editor.Apply(index, field, value), output);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Command-line {string.Join(' ', args)} failed: {ex}");
            output($"失败：{ex.Message}");
            return CommandLineInterface.FailureExitCode;
        }
    }

    private static void WriteStatus(CustomProfileSnapshot snapshot, Action<string> output)
    {
        var status = snapshot.Status;
        output($"Profile {snapshot.TargetIndex + 1}：{(snapshot.Gate.IsReady ? "可以编辑" : "不能编辑")}（{snapshot.Gate.Message}）");
        output(
            $"Fan/Status：OperatingMode={status.Get("OperatingMode") ?? "null"} " +
            $"CustomProfileIndex={status.Get("CustomProfileIndex") ?? "null"} " +
            $"ProfileName={status.ProfileName ?? "null"} " +
            $"OverClockingSwitch={status.Get("OverClockingSwitch") ?? "null"} " +
            $"IsAC={status.Get("IsAC") ?? "null"}");
        foreach (var (name, field) in FieldNames)
        {
            var info = CustomProfileFields.Get(field);
            var current = snapshot.Value(field)?.ToString(CultureInfo.InvariantCulture) ?? "无";
            var unit = info.Unit.Length > 0 ? $" {info.Unit}" : "";
            var range = info.IsSwitch
                ? "开关"
                : snapshot.Range(field) is { } r
                    ? $"范围 {r.Minimum}–{r.Maximum}{(r.Step > 1 ? $" 步进 {r.Step}" : "")}"
                    : "无范围";
            var availability = snapshot.IsAvailable(field) ? "" : "（不可调）";
            output($"{name,-11}{info.Label,-14}{current}{unit}\t{range}{availability}");
        }
    }

    private static int WriteApply(CustomProfileApplyResult result, Action<string> output)
    {
        var info = CustomProfileFields.Get(result.Field);
        var unit = info.Unit.Length > 0 ? $" {info.Unit}" : "";
        var note = result.Value.WasAdjusted ? $"（{result.Value.Adjustment}，请求值 {result.Value.Requested}）" : "";
        if (!result.Sent)
        {
            output($"{info.WireName} 已是 {result.Value.Value}{unit}，未发送。{note}");
            return 0;
        }

        if (result.Verified)
        {
            output($"已写入 {info.WireName}={result.Value.Value}{unit}，复读一致。{note}");
            return 0;
        }

        output($"已发送 {info.WireName}={result.Value.Value}{unit}，但复读不一致：{note}");
        foreach (var mismatch in result.Mismatches)
        {
            output($"  {mismatch.Describe()}");
        }

        return CommandLineInterface.FailureExitCode;
    }

    private static int? ParseSlot(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var slot) && slot is >= 1 and <= 5
            ? slot - 1
            : null;

    private static int? ParseValue(CustomProfileField field, string value)
    {
        if (CustomProfileFields.Get(field).IsSwitch)
        {
            return value.ToLowerInvariant() switch
            {
                "on" or "1" => 1,
                "off" or "0" => 0,
                _ => null
            };
        }

        return int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    private static int UsageError(Action<string> output, string[] args)
    {
        DiagnosticLog.Write($"Command-line usage error: {string.Join(' ', args)}");
        output($"无法识别的参数：{string.Join(' ', args)}");
        output(Usage);
        return CommandLineInterface.UsageExitCode;
    }
}
