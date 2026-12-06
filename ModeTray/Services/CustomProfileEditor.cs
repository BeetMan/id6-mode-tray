namespace ID6ModeTray;

/// <summary>State of one custom profile as the editor sees it: the live Fan/Status and the gate verdict.</summary>
internal sealed record CustomProfileSnapshot(int TargetIndex, FanStatusSnapshot Status, CustomProfileGate Gate)
{
    public int? Value(CustomProfileField field) => CustomProfileRules.CurrentValue(Status, field);

    public ValueRange? Range(CustomProfileField field) => CustomProfileRules.GetRange(Status, field);

    public bool IsAvailable(CustomProfileField field) => CustomProfileRules.IsAvailable(Status, field);
}

internal sealed record CustomProfileApplyResult(
    CustomProfileField Field,
    NormalizedValue Value,
    bool Sent,
    CustomProfileSnapshot After,
    IReadOnlyList<ProfileMismatch> Mismatches)
{
    public bool Verified => Mismatches.Count == 0;
}

internal sealed class CustomProfileGateException(CustomProfileGate gate) : InvalidOperationException(gate.Message)
{
    public CustomProfileGate Gate { get; } = gate;
}

/// <summary>
/// Applies v1 custom-profile edits over MQTT only, the way the vendor custom-mode page does:
/// GETSTATUS → check the target profile is active → clamp → one SET_OPERATING_MODE_DETAIL →
/// GETSTATUS and diff. The service persists the change itself; vendor files are never written.
/// </summary>
internal sealed class CustomProfileEditor
{
    public const string SwitchWarning =
        "切换到该 Profile 后会立即应用它的功耗和风扇设置。";

    private const int VerifyAttempts = 5;
    private const int ActivationReadAttempts = 20;
    private static readonly TimeSpan ActivationReadInterval = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan VerifyInterval = TimeSpan.FromMilliseconds(200);

    private readonly Func<ICustomProfileChannel> openChannel;
    private readonly Func<ModeState?> readMainOption;
    private readonly Action<int> activateProfile;
    private readonly Func<IDisposable> enterLock;
    private readonly Action<TimeSpan> delay;

    public CustomProfileEditor(
        Func<ICustomProfileChannel> openChannel,
        Func<ModeState?> readMainOption,
        Action<int> activateProfile,
        Func<IDisposable> enterLock,
        Action<TimeSpan>? delay = null)
    {
        this.openChannel = openChannel;
        this.readMainOption = readMainOption;
        this.activateProfile = activateProfile;
        this.enterLock = enterLock;
        this.delay = delay ?? Thread.Sleep;
    }

    public static CustomProfileEditor CreateDefault() => new(
        () => new GcuBridgeChannel(),
        ModeState.TryRead,
        index => ModeSwitcher.Switch(new ModeDefinition(
            $"Profile {index + 1}",
            "OPERATING_CUSTOM_MODE",
            CustomProfileRules.CustomOperatingMode,
            index)),
        () => ControlOperationLock.Enter());

    /// <summary>Read-only: GETSTATUS and report whether <paramref name="targetIndex"/> can be edited.</summary>
    public CustomProfileSnapshot Read(int targetIndex)
    {
        using var controlLock = enterLock();
        using var channel = openChannel();
        return ReadSnapshot(channel, targetIndex);
    }

    /// <summary>
    /// Make <paramref name="targetIndex"/> the active custom profile (applies it to hardware
    /// immediately — show <see cref="SwitchWarning"/> first), then re-read it.
    /// </summary>
    public CustomProfileSnapshot ActivateAndRead(int targetIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(targetIndex);
        activateProfile(targetIndex);
        DiagnosticLog.Write($"Custom profile editor activated Profile {targetIndex + 1}");

        // MainOption.json flips first; Fan/Status follows about a second later and may report the
        // old profile or OperatingMode=null meanwhile. Keep re-reading until it confirms the switch.
        using var controlLock = enterLock();
        using var channel = openChannel();
        var snapshot = ReadSnapshot(channel, targetIndex);
        for (var attempt = 1; !snapshot.Gate.IsReady && attempt < ActivationReadAttempts; attempt++)
        {
            delay(ActivationReadInterval);
            snapshot = ReadSnapshot(channel, targetIndex);
        }

        DiagnosticLog.Write($"Custom profile editor after switch: {snapshot.Gate.Status}");
        return snapshot;
    }

    /// <summary>Write one field of the active custom profile and verify it.</summary>
    public CustomProfileApplyResult Apply(int targetIndex, CustomProfileField field, int requested)
    {
        using var controlLock = enterLock();
        using var channel = openChannel();

        var before = ReadSnapshot(channel, targetIndex);
        if (!before.Gate.IsReady)
        {
            DiagnosticLog.Write($"Custom profile edit refused ({field}): {before.Gate.Status}");
            throw new CustomProfileGateException(before.Gate);
        }

        var normalized = CustomProfileRules.Normalize(before.Status, field, requested);
        if (CustomProfileRules.CurrentValue(before.Status, field) == normalized.Value)
        {
            return new CustomProfileApplyResult(field, normalized, Sent: false, before, []);
        }

        channel.Publish(CustomProfileRules.BuildPayload(field, normalized.Value));
        DiagnosticLog.Write(
            $"Custom profile {targetIndex + 1}: {CustomProfileFields.Get(field).WireName}={normalized.Value}" +
            (normalized.WasAdjusted ? $" (requested {requested})" : ""));

        CustomProfileSnapshot after = before;
        IReadOnlyList<ProfileMismatch> mismatches = [];
        for (var attempt = 1; attempt <= VerifyAttempts; attempt++)
        {
            delay(VerifyInterval);
            after = ReadSnapshot(channel, targetIndex);
            mismatches = CustomProfileRules.Verify(before.Status, after.Status, field, normalized.Value);
            if (mismatches.Count == 0)
            {
                break;
            }
        }

        if (mismatches.Count > 0)
        {
            DiagnosticLog.Write(
                $"Custom profile verify mismatch: {string.Join("; ", mismatches.Select(m => m.Describe()))}");
        }

        return new CustomProfileApplyResult(field, normalized, Sent: true, after, mismatches);
    }

    private CustomProfileSnapshot ReadSnapshot(ICustomProfileChannel channel, int targetIndex)
    {
        var reading = channel.RequestStatus();
        ModeState? mainOption = reading.Status.OperatingMode is null ? readMainOption() : null;
        var gate = CustomProfileRules.CheckGate(reading.Status, targetIndex, reading.TrayOperatingMode, mainOption);
        return new CustomProfileSnapshot(targetIndex, reading.Status, gate);
    }
}
