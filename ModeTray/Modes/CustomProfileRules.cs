using System.Globalization;
using System.Text.Json;

namespace ID6ModeTray;

/// <summary>
/// The custom-profile fields Mode Tray may edit (v1). Each maps to exactly one field the vendor
/// custom-mode page sends with <c>SET_OPERATING_MODE_DETAIL</c>. PL4, TCC, overclocking, voltage,
/// fan curves, rename and restore are deliberately absent.
/// </summary>
internal enum CustomProfileField
{
    Pl1,
    Pl2,
    GpuTgp,
    GpuDynamicBoostSwitch,
    GpuDynamicBoost,
    FanSwitchSpeedEnabled,
    FanSwitchSpeed
}

internal sealed record CustomProfileFieldInfo(
    CustomProfileField Field,
    string WireName,
    string StatusKey,
    string Label,
    string Unit,
    bool IsSwitch = false,
    string? MinimumKey = null,
    string? MaximumKey = null,
    ValueRange? FixedRange = null,
    CustomProfileField? RequiresSwitch = null);

internal readonly record struct ValueRange(int Minimum, int Maximum, int Step = 1)
{
    public bool IsValid => Minimum <= Maximum && Step > 0;

    /// <summary>Clamp into [Minimum, Maximum] and snap to the step grid that starts at Minimum.</summary>
    public int Clamp(int value)
    {
        if (!IsValid)
        {
            throw new InvalidOperationException($"Invalid range {Minimum}..{Maximum} step {Step}.");
        }

        var clamped = Math.Clamp(value, Minimum, Maximum);
        var steps = (int)Math.Round((clamped - Minimum) / (double)Step, MidpointRounding.AwayFromZero);
        var snapped = Minimum + steps * Step;
        while (snapped > Maximum)
        {
            snapped -= Step;
        }

        return snapped;
    }
}

internal static class CustomProfileFields
{
    public const string SetAction = "SET_OPERATING_MODE_DETAIL";

    /// <summary>FanSwitchSpeed bounds are a XAML literal in the vendor UI, not part of Fan/Status.</summary>
    public static readonly ValueRange FanSwitchSpeedRange = new(100, 12700, 100);

    private static readonly ValueRange SwitchRange = new(0, 1, 1);

    public static readonly IReadOnlyList<CustomProfileFieldInfo> All =
    [
        new(CustomProfileField.Pl1, "PL1", "CPU_PL1", "CPU PL1", "W",
            MinimumKey: "CPU_PL1Minimum", MaximumKey: "CPU_PL1Maximum"),
        new(CustomProfileField.Pl2, "PL2", "CPU_PL2", "CPU PL2", "W",
            MinimumKey: "CPU_PL2Minimum", MaximumKey: "CPU_PL2Maximum"),
        new(CustomProfileField.GpuTgp, "GpuConfigurableTGPTarget", "GPU_ConfigurableTGPTarget", "GPU TGP", "W",
            MinimumKey: "GPU_ConfigurableTGPMinimum", MaximumKey: "GPU_ConfigurableTGPMaximum"),
        new(CustomProfileField.GpuDynamicBoostSwitch, "GpuDynamicBoostSwitch", "GPU_DynamicBoostSwitch",
            "Dynamic Boost", "", IsSwitch: true, FixedRange: SwitchRange),
        new(CustomProfileField.GpuDynamicBoost, "GpuDynamicBoost", "GPU_DynamicBoost", "Dynamic Boost", "W",
            MinimumKey: "GPU_DynamicBoostMinimum", MaximumKey: "GPU_DynamicBoostMaximum",
            RequiresSwitch: CustomProfileField.GpuDynamicBoostSwitch),
        new(CustomProfileField.FanSwitchSpeedEnabled, "FanSwitchSpeedEnabled", "FAN_FanSwitchSpeedEnabled",
            "风扇灵敏度", "", IsSwitch: true, FixedRange: SwitchRange),
        new(CustomProfileField.FanSwitchSpeed, "FanSwitchSpeed", "FAN_FanSwitchSpeed", "风扇灵敏度", "ms/0.5%",
            FixedRange: FanSwitchSpeedRange, RequiresSwitch: CustomProfileField.FanSwitchSpeedEnabled)
    ];

    public static CustomProfileFieldInfo Get(CustomProfileField field) => All.Single(info => info.Field == field);
}

internal enum CustomProfileGateStatus
{
    Ready,
    NotCustomMode,
    WrongProfile,
    Unknown
}

internal sealed record CustomProfileGate(CustomProfileGateStatus Status, string Message)
{
    public bool IsReady => Status == CustomProfileGateStatus.Ready;
}

internal sealed record NormalizedValue(int Value, int Requested, string? Adjustment)
{
    public bool WasAdjusted => Adjustment is not null;
}

internal sealed record ProfileMismatch(CustomProfileField Field, string Expected, string? Actual, bool Unexpected)
{
    public string Describe()
    {
        var info = CustomProfileFields.Get(Field);
        return Unexpected
            ? $"{info.Label}（{info.WireName}）意外变化：{Expected} → {Actual ?? "无"}"
            : $"{info.Label}（{info.WireName}）期望 {Expected}，实际 {Actual ?? "无"}";
    }
}

internal static class CustomProfileRules
{
    public const int CustomOperatingMode = 3;

    public static string ExpectedProfileName(int profileIndex) => $"Mode4_Profile{profileIndex + 1}";

    /// <summary>
    /// Decide whether edits would land in custom profile <paramref name="targetIndex"/>.
    /// <c>SET_OPERATING_MODE_DETAIL</c> carries no profile index and always edits the active
    /// mode, so anything other than a confirmed match is refused.
    /// </summary>
    public static CustomProfileGate CheckGate(
        FanStatusSnapshot status,
        int targetIndex,
        int? trayOperatingMode,
        ModeState? mainOption)
    {
        var statusMode = status.OperatingMode;
        if (statusMode is not null)
        {
            if (statusMode != CustomOperatingMode)
            {
                return NotCustom();
            }
        }
        else
        {
            // Fan/Status reports OperatingMode=null right after a switch; fall back to the
            // other sources, and refuse when they disagree or are all missing.
            var fallbacks = new[] { trayOperatingMode, mainOption?.OperatingMode }
                .Where(mode => mode is not null)
                .ToList();
            if (fallbacks.Count == 0)
            {
                return new CustomProfileGate(
                    CustomProfileGateStatus.Unknown,
                    "无法确认当前模式（Fan/Status 未报告模式），请稍后重试。");
            }

            if (fallbacks.Any(mode => mode != CustomOperatingMode))
            {
                return NotCustom();
            }
        }

        var activeIndex = status.CustomProfileIndex;
        if (activeIndex is null)
        {
            return new CustomProfileGate(
                CustomProfileGateStatus.Unknown,
                "无法确认当前自定义 Profile，请稍后重试。");
        }

        if (statusMode is null &&
            mainOption is not null &&
            mainOption.Value.CustomProfileIndex != activeIndex)
        {
            return new CustomProfileGate(
                CustomProfileGateStatus.Unknown,
                "智控中心正在切换 Profile，请稍后重试。");
        }

        var profileName = status.ProfileName;
        if (activeIndex != targetIndex ||
            (!string.IsNullOrEmpty(profileName) && profileName != ExpectedProfileName(targetIndex)))
        {
            return new CustomProfileGate(
                CustomProfileGateStatus.WrongProfile,
                $"当前生效的是 Profile {activeIndex + 1}，不是 Profile {targetIndex + 1}。");
        }

        return new CustomProfileGate(CustomProfileGateStatus.Ready, $"Profile {targetIndex + 1} 已生效，可以编辑。");

        static CustomProfileGate NotCustom() => new(
            CustomProfileGateStatus.NotCustomMode,
            "当前不是自定义模式，修改会写进其他模式，已拒绝。");
    }

    /// <summary>Range for a field from this exact Fan/Status, or null when the service does not offer it.</summary>
    public static ValueRange? GetRange(FanStatusSnapshot status, CustomProfileField field)
    {
        var info = CustomProfileFields.Get(field);
        if (info.FixedRange is { } fixedRange)
        {
            return fixedRange;
        }

        var minimum = status.GetInt(info.MinimumKey!);
        var maximum = status.GetInt(info.MaximumKey!);
        if (minimum is null || maximum is null || minimum > maximum)
        {
            return null;
        }

        return new ValueRange(minimum.Value, maximum.Value);
    }

    /// <summary>
    /// Whether the vendor UI would show this field for the given status: TGP is hidden when its range
    /// is empty, and TGP/Dynamic Boost are hidden while overclocking is on.
    /// </summary>
    public static bool IsAvailable(FanStatusSnapshot status, CustomProfileField field)
    {
        if (GetRange(status, field) is not { } range)
        {
            return false;
        }

        if (status.IsOverClockingOn &&
            field is CustomProfileField.GpuTgp or CustomProfileField.GpuDynamicBoostSwitch or CustomProfileField.GpuDynamicBoost)
        {
            return false;
        }

        return field != CustomProfileField.GpuTgp || range.Maximum > range.Minimum;
    }

    public static int? CurrentValue(FanStatusSnapshot status, CustomProfileField field) =>
        status.GetInt(CustomProfileFields.Get(field).StatusKey);

    /// <summary>
    /// Clamp a requested value to the limits in <paramref name="status"/>, snap it to the step and
    /// keep PL1 ≤ PL2 against the other limit's current value.
    /// </summary>
    public static NormalizedValue Normalize(FanStatusSnapshot status, CustomProfileField field, int requested)
    {
        var info = CustomProfileFields.Get(field);
        if (!IsAvailable(status, field) || GetRange(status, field) is not { } range)
        {
            throw new InvalidOperationException($"{info.Label} 在当前状态下不可调整。");
        }

        if (info.RequiresSwitch is { } requiredSwitch && CurrentValue(status, requiredSwitch) != 1)
        {
            throw new InvalidOperationException($"请先打开{CustomProfileFields.Get(requiredSwitch).Label}开关。");
        }

        var value = range.Clamp(requested);
        string? adjustment = value != requested
            ? $"已限制到 {range.Minimum}–{range.Maximum}{(range.Step > 1 ? $"（步进 {range.Step}）" : "")}"
            : null;

        if (field == CustomProfileField.Pl1 && CurrentValue(status, CustomProfileField.Pl2) is { } pl2 && value > pl2)
        {
            value = pl2;
            adjustment = $"PL1 不能高于 PL2（{pl2} W）";
        }
        else if (field == CustomProfileField.Pl2 && CurrentValue(status, CustomProfileField.Pl1) is { } pl1 && value < pl1)
        {
            value = pl1;
            adjustment = $"PL2 不能低于 PL1（{pl1} W）";
        }

        return new NormalizedValue(value, requested, adjustment);
    }

    /// <summary><c>{"Action":"SET_OPERATING_MODE_DETAIL","&lt;Field&gt;":"&lt;value&gt;"}</c>, string value, one field.</summary>
    public static byte[] BuildPayload(CustomProfileField field, int value)
    {
        var info = CustomProfileFields.Get(field);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("Action", CustomProfileFields.SetAction);
            writer.WriteString(info.WireName, value.ToString(CultureInfo.InvariantCulture));
            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Compare the status read after a write with what was sent. The written field must equal the
    /// sent value; every other v1 field must be unchanged from <paramref name="before"/>.
    /// </summary>
    public static IReadOnlyList<ProfileMismatch> Verify(
        FanStatusSnapshot before,
        FanStatusSnapshot after,
        CustomProfileField field,
        int sentValue)
    {
        var mismatches = new List<ProfileMismatch>();
        foreach (var info in CustomProfileFields.All)
        {
            var actual = after.Get(info.StatusKey)?.Trim();
            if (info.Field == field)
            {
                var expected = sentValue.ToString(CultureInfo.InvariantCulture);
                if (actual != expected)
                {
                    mismatches.Add(new ProfileMismatch(info.Field, expected, actual, Unexpected: false));
                }
            }
            else
            {
                var previous = before.Get(info.StatusKey)?.Trim();
                if (previous is not null && actual != previous)
                {
                    mismatches.Add(new ProfileMismatch(info.Field, previous, actual, Unexpected: true));
                }
            }
        }

        return mismatches;
    }
}
