using System.Globalization;
using System.Text.Json;
using Microsoft.Win32;

namespace ID6ModeTray;

/// <summary>
/// The custom-profile fields Mode Tray may edit. Each maps to exactly one field the vendor
/// custom-mode page sends with <c>SET_OPERATING_MODE_DETAIL</c>. Voltage, the CPU
/// "performance and overclocking menu" switch and rename are deliberately absent.
/// </summary>
internal enum CustomProfileField
{
    Pl1,
    Pl2,
    Pl4,
    TccSwitch,
    Tcc,
    GpuTgp,
    GpuDynamicBoostSwitch,
    GpuDynamicBoost,
    HwOcSwitch,
    GpuCoreOffset,
    GpuMemoryOffset,
    FanSwitchSpeedEnabled,
    FanSwitchSpeed
}

/// <summary>
/// How one field maps between the value shown to the user and the wire/status value. Most fields are
/// identical on both sides; PL4 is halved when <c>CPU_PL4_Double_Flag=1</c> and TCC is shown as a
/// temperature (<c>TjMax − offset</c>), exactly as the vendor UI does.
/// </summary>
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
    CustomProfileField? RequiresSwitch = null,
    bool WireAsNumber = false,
    Func<FanStatusSnapshot, int?>? ReadValue = null,
    Func<FanStatusSnapshot, ValueRange?>? ReadRange = null,
    Func<FanStatusSnapshot, int, int>? ToWire = null,
    Func<FanStatusSnapshot, bool>? Supported = null);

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

    /// <summary>Intel TCC slider range in the vendor UI (°C), independent of Fan/Status.</summary>
    public static readonly ValueRange TccTemperatureRange = new(75, 95);

    private static readonly ValueRange SwitchRange = new(0, 1, 1);

    public static readonly IReadOnlyList<CustomProfileFieldInfo> All =
    [
        new(CustomProfileField.Pl1, "PL1", "CPU_PL1", "CPU PL1", "W",
            MinimumKey: "CPU_PL1Minimum", MaximumKey: "CPU_PL1Maximum"),
        new(CustomProfileField.Pl2, "PL2", "CPU_PL2", "CPU PL2", "W",
            MinimumKey: "CPU_PL2Minimum", MaximumKey: "CPU_PL2Maximum"),
        new(CustomProfileField.Pl4, "PL4", "CPU_PL4", "CPU PL4", "W",
            ReadValue: status => status.GetInt("CPU_PL4") * Pl4Factor(status),
            ReadRange: status =>
            {
                var factor = Pl4Factor(status);
                var minimum = status.GetInt("CPU_PL4Minimum");
                var maximum = status.GetInt("CPU_PL4Maximum");
                return minimum is null || maximum is null || minimum > maximum
                    ? null
                    : new ValueRange(minimum.Value * factor, maximum.Value * factor, factor);
            },
            ToWire: (status, value) => value / Pl4Factor(status)),
        new(CustomProfileField.TccSwitch, "CpuTccOffsetSwitch", "CPU_TccOffsetSwitch", "温度墙", "",
            IsSwitch: true, FixedRange: SwitchRange, Supported: SupportsIntelTcc),
        new(CustomProfileField.Tcc, "CpuTccOffset", "CPU_TccOffset", "温度墙", "°C",
            FixedRange: TccTemperatureRange, RequiresSwitch: CustomProfileField.TccSwitch, WireAsNumber: true,
            ReadValue: status => status.GetInt("TjMax") - status.GetInt("CPU_TccOffset"),
            ToWire: (status, value) => status.GetInt("TjMax")!.Value - value,
            Supported: SupportsIntelTcc),
        new(CustomProfileField.GpuTgp, "GpuConfigurableTGPTarget", "GPU_ConfigurableTGPTarget", "GPU TGP", "W",
            MinimumKey: "GPU_ConfigurableTGPMinimum", MaximumKey: "GPU_ConfigurableTGPMaximum"),
        new(CustomProfileField.GpuDynamicBoostSwitch, "GpuDynamicBoostSwitch", "GPU_DynamicBoostSwitch",
            "Dynamic Boost", "", IsSwitch: true, FixedRange: SwitchRange),
        new(CustomProfileField.GpuDynamicBoost, "GpuDynamicBoost", "GPU_DynamicBoost", "Dynamic Boost", "W",
            MinimumKey: "GPU_DynamicBoostMinimum", MaximumKey: "GPU_DynamicBoostMaximum",
            RequiresSwitch: CustomProfileField.GpuDynamicBoostSwitch),
        new(CustomProfileField.HwOcSwitch, "OverClockingSwitch", "OverClockingSwitch", "显卡超频", "",
            IsSwitch: true, FixedRange: SwitchRange, Supported: SupportsGpuOc),
        new(CustomProfileField.GpuCoreOffset, "GpuCoreClockOffsetOC", "GPU_CoreClockOffsetOC", "核心频率偏移", "MHz",
            MinimumKey: "GPU_CoreClockOffsetMinimum", MaximumKey: "GPU_CoreClockOffsetMaximum",
            RequiresSwitch: CustomProfileField.HwOcSwitch, Supported: SupportsGpuOc),
        new(CustomProfileField.GpuMemoryOffset, "GpuMemoryClockOffsetOC", "GPU_MemoryClockOffsetOC", "显存频率偏移", "MHz",
            MinimumKey: "GPU_MemoryClockOffsetMinimum", MaximumKey: "GPU_MemoryClockOffsetMaximum",
            RequiresSwitch: CustomProfileField.HwOcSwitch, Supported: SupportsGpuOc),
        new(CustomProfileField.FanSwitchSpeedEnabled, "FanSwitchSpeedEnabled", "FAN_FanSwitchSpeedEnabled",
            "风扇灵敏度", "", IsSwitch: true, FixedRange: SwitchRange),
        new(CustomProfileField.FanSwitchSpeed, "FanSwitchSpeed", "FAN_FanSwitchSpeed", "风扇灵敏度", "ms/0.5%",
            FixedRange: FanSwitchSpeedRange, RequiresSwitch: CustomProfileField.FanSwitchSpeedEnabled)
    ];

    public static CustomProfileFieldInfo Get(CustomProfileField field) => All.Single(info => info.Field == field);

    /// <summary>The vendor UI shows PL4 doubled (and sends half) when <c>CPU_PL4_Double_Flag=1</c>.</summary>
    internal static int Pl4Factor(FanStatusSnapshot status) => status.GetInt("CPU_PL4_Double_Flag") == 1 ? 2 : 1;

    /// <summary>Intel TCC needs a TjMax to convert between temperature and offset.</summary>
    private static bool SupportsIntelTcc(FanStatusSnapshot status) =>
        status.Get("IsAMDPlatform") != "true" && status.GetInt("TjMax") is > 0 && status.GetInt("CPU_TccOffset") is not null;

    /// <summary>GPU clock offsets exist when the service reports OC support and a non-empty range.</summary>
    private static bool SupportsGpuOc(FanStatusSnapshot status) =>
        status.Get("OcSupport") == "true" &&
        (status.GetInt("GPU_CoreClockOffsetMaximum") > 0 || status.GetInt("GPU_MemoryClockOffsetMaximum") > 0);
}

/// <summary>Thresholds above which the vendor UI shows an overclocking warning.</summary>
internal static class OverclockWarnings
{
    public const int MemoryMHz = 500;

    private static int? coreMHz;

    /// <summary>
    /// 150 MHz by default, 105 MHz when <c>DB2=1</c>, or the Turbo OC adjust values when the OEM
    /// registry enables them — the same rule as the vendor UI.
    /// </summary>
    public static int CoreMHz => coreMHz ??= ReadCoreThreshold();

    public static int? ThresholdFor(CustomProfileField field) => field switch
    {
        CustomProfileField.GpuCoreOffset => CoreMHz,
        CustomProfileField.GpuMemoryOffset => MemoryMHz,
        _ => null
    };

    private static int ReadCoreThreshold()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\OEM\GamingCenter2\ItemSupport");
            var threshold = Convert.ToInt32(key?.GetValue("DB2") ?? 0) == 1 ? 105 : 150;
            var adjust43 = Convert.ToInt32(key?.GetValue("TurboOCAdjust43") ?? 0);
            var adjust46 = Convert.ToInt32(key?.GetValue("TurboOCAdjust46") ?? 0);
            if (Convert.ToInt32(key?.GetValue("IsTurboOCAdjustSupport") ?? 0) == 1 && (adjust43 > 0 || adjust46 > 0))
            {
                threshold = Math.Max(adjust43, adjust46);
            }

            return threshold;
        }
        catch
        {
            return 150;
        }
    }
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

    private static readonly CustomProfileField[] GpuPowerFields =
    [
        CustomProfileField.GpuTgp,
        CustomProfileField.GpuDynamicBoostSwitch,
        CustomProfileField.GpuDynamicBoost
    ];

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

    /// <summary>Range (in displayed units) from this exact Fan/Status, or null when the service does not offer it.</summary>
    public static ValueRange? GetRange(FanStatusSnapshot status, CustomProfileField field)
    {
        var info = CustomProfileFields.Get(field);
        if (info.ReadRange is { } readRange)
        {
            return readRange(status);
        }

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
    /// is empty, TGP/Dynamic Boost are hidden while hardware overclocking is on, and TCC and GPU
    /// clock offsets need platform support.
    /// </summary>
    public static bool IsAvailable(FanStatusSnapshot status, CustomProfileField field)
    {
        var info = CustomProfileFields.Get(field);
        if (info.Supported is { } supported && !supported(status))
        {
            return false;
        }

        if (GetRange(status, field) is not { } range || CurrentValue(status, field) is null)
        {
            return false;
        }

        if (status.IsOverClockingOn && GpuPowerFields.Contains(field))
        {
            return false;
        }

        return field is not (CustomProfileField.GpuTgp or CustomProfileField.GpuCoreOffset or CustomProfileField.GpuMemoryOffset) ||
               range.Maximum > range.Minimum;
    }

    /// <summary>Current value in displayed units (PL4 doubled when flagged, TCC as °C).</summary>
    public static int? CurrentValue(FanStatusSnapshot status, CustomProfileField field)
    {
        var info = CustomProfileFields.Get(field);
        return info.ReadValue is { } read ? read(status) : status.GetInt(info.StatusKey);
    }

    /// <summary>
    /// Clamp a requested value to the limits in <paramref name="status"/>, snap it to the step and
    /// keep PL1 ≤ PL2 ≤ PL4 against the other limits' current values.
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

        int? Other(CustomProfileField other) => IsAvailable(status, other) ? CurrentValue(status, other) : null;

        switch (field)
        {
            case CustomProfileField.Pl1 when Other(CustomProfileField.Pl2) is { } pl2 && value > pl2:
                value = pl2;
                adjustment = $"PL1 不能高于 PL2（{pl2} W）";
                break;
            case CustomProfileField.Pl2 when Other(CustomProfileField.Pl1) is { } pl1 && value < pl1:
                value = pl1;
                adjustment = $"PL2 不能低于 PL1（{pl1} W）";
                break;
            case CustomProfileField.Pl2 when Other(CustomProfileField.Pl4) is { } pl4 && value > pl4:
                value = pl4;
                adjustment = $"PL2 不能高于 PL4（{pl4} W）";
                break;
            case CustomProfileField.Pl4 when Other(CustomProfileField.Pl2) is { } pl2 && value < pl2:
                // Smallest value on PL4's step grid that is not below PL2.
                var steps = (int)Math.Ceiling((pl2 - range.Minimum) / (double)range.Step);
                value = Math.Min(range.Minimum + Math.Max(0, steps) * range.Step, range.Maximum);
                adjustment = $"PL4 不能低于 PL2（{pl2} W）";
                break;
        }

        return new NormalizedValue(value, requested, adjustment);
    }

    /// <summary>The value written on the wire for a displayed value (PL4 halved, TCC as offset).</summary>
    public static int ToWire(FanStatusSnapshot status, CustomProfileField field, int value)
    {
        var info = CustomProfileFields.Get(field);
        return info.ToWire is { } toWire ? toWire(status, value) : value;
    }

    /// <summary>
    /// <c>{"Action":"SET_OPERATING_MODE_DETAIL","&lt;Field&gt;":&lt;value&gt;}</c>, one field. Values are strings,
    /// except TCC which the vendor UI sends as a number.
    /// </summary>
    public static byte[] BuildPayload(CustomProfileField field, int wireValue)
    {
        var info = CustomProfileFields.Get(field);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("Action", CustomProfileFields.SetAction);
            if (info.WireAsNumber)
            {
                writer.WriteNumber(info.WireName, wireValue);
            }
            else
            {
                writer.WriteString(info.WireName, wireValue.ToString(CultureInfo.InvariantCulture));
            }

            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }

    /// <summary>Fields the service may legitimately change as a side effect of writing <paramref name="field"/>.</summary>
    public static IReadOnlyCollection<CustomProfileField> SideEffectsOf(CustomProfileField field) => field switch
    {
        CustomProfileField.HwOcSwitch =>
        [
            CustomProfileField.GpuCoreOffset,
            CustomProfileField.GpuMemoryOffset,
            .. GpuPowerFields
        ],
        _ => []
    };

    /// <summary>
    /// Compare the status read after a write with what was sent, in displayed units. The written
    /// field must equal the sent value; every other field must be unchanged from
    /// <paramref name="before"/> unless it is a known side effect.
    /// </summary>
    public static IReadOnlyList<ProfileMismatch> Verify(
        FanStatusSnapshot before,
        FanStatusSnapshot after,
        CustomProfileField field,
        int sentValue)
    {
        var mismatches = new List<ProfileMismatch>();
        var sideEffects = SideEffectsOf(field);
        foreach (var info in CustomProfileFields.All)
        {
            var actual = Text(CurrentValue(after, info.Field));
            if (info.Field == field)
            {
                var expected = Text(sentValue)!;
                if (actual != expected)
                {
                    mismatches.Add(new ProfileMismatch(info.Field, expected, actual, Unexpected: false));
                }
            }
            else if (!sideEffects.Contains(info.Field))
            {
                var previous = Text(CurrentValue(before, info.Field));
                if (previous is not null && actual != previous)
                {
                    mismatches.Add(new ProfileMismatch(info.Field, previous, actual, Unexpected: true));
                }
            }
        }

        return mismatches;

        static string? Text(int? value) => value?.ToString(CultureInfo.InvariantCulture);
    }
}
