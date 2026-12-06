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

internal sealed record FanCurveApplyResult(
    FanTableSnapshot Table,
    IReadOnlyList<int> SentCurve,
    bool Sent,
    IReadOnlyList<int> MismatchedLevels)
{
    public bool Verified => MismatchedLevels.Count == 0;
}

internal sealed record CustomProfileRestoreResult(CustomProfileSnapshot After, FanTableSnapshot? Table, string? BackupPath);

internal sealed record CustomProfileUndoResult(CustomProfileSnapshot After, FanTableSnapshot? Table, IReadOnlyList<string> Problems)
{
    public bool Complete => Problems.Count == 0;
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

    public const string RestoreWarning =
        "会把当前配置的功耗、显卡、超频和风扇设置（包括风扇曲线）全部恢复为出厂值。恢复前会自动备份，之后可以点「撤销恢复」改回。";

    private const int VerifyAttempts = 5;
    private static readonly TimeSpan RestoreSettleTime = TimeSpan.FromSeconds(3);
    private const int ActivationReadAttempts = 20;
    private static readonly TimeSpan ActivationReadInterval = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan VerifyInterval = TimeSpan.FromMilliseconds(200);

    private readonly Func<ICustomProfileChannel> openChannel;
    private readonly Func<ModeState?> readMainOption;
    private readonly Action<int> activateProfile;
    private readonly Func<IDisposable> enterLock;
    private readonly Action<TimeSpan> delay;
    private readonly CustomProfileBackupStore? backups;

    public CustomProfileEditor(
        Func<ICustomProfileChannel> openChannel,
        Func<ModeState?> readMainOption,
        Action<int> activateProfile,
        Func<IDisposable> enterLock,
        Action<TimeSpan>? delay = null,
        CustomProfileBackupStore? backups = null)
    {
        this.openChannel = openChannel;
        this.readMainOption = readMainOption;
        this.activateProfile = activateProfile;
        this.enterLock = enterLock;
        this.delay = delay ?? Thread.Sleep;
        this.backups = backups;
    }

    public static CustomProfileEditor CreateDefault() => new(
        () => new GcuBridgeChannel(),
        ModeState.TryRead,
        index => ModeSwitcher.Switch(new ModeDefinition(
            $"Profile {index + 1}",
            "OPERATING_CUSTOM_MODE",
            CustomProfileRules.CustomOperatingMode,
            index)),
        () => ControlOperationLock.Enter(),
        backups: new CustomProfileBackupStore(CustomProfileBackupStore.DefaultDirectory));

    /// <summary>The newest restore-defaults backup of a profile, if backups are enabled.</summary>
    public CustomProfileBackup? LatestBackup(int targetIndex) => backups?.Latest(targetIndex);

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

        var wireValue = CustomProfileRules.ToWire(before.Status, field, normalized.Value);
        channel.Publish(CustomProfileRules.BuildPayload(field, wireValue));
        DiagnosticLog.Write(
            $"Custom profile {targetIndex + 1}: {CustomProfileFields.Get(field).WireName}={wireValue}" +
            (wireValue != normalized.Value ? $" (shown {normalized.Value})" : "") +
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

    /// <summary>Read-only: the fan table of the active profile, or null when the profile is not active.</summary>
    public FanTableSnapshot? ReadFanTable(int targetIndex)
    {
        using var controlLock = enterLock();
        using var channel = openChannel();
        var snapshot = ReadSnapshot(channel, targetIndex);
        return snapshot.Gate.IsReady ? RequestFanTable(channel, snapshot) : null;
    }

    /// <summary>
    /// Write one side's fan curve. <paramref name="editedPoints"/> are the chart points; the other
    /// levels keep their table values (never lowered), then the table is read back and compared.
    /// </summary>
    public FanCurveApplyResult ApplyFanCurve(int targetIndex, FanCurveSide side, IReadOnlyList<int> editedPoints)
    {
        using var controlLock = enterLock();
        using var channel = openChannel();
        var snapshot = RequireReady(channel, targetIndex, $"fan curve {side}");
        var table = RequestFanTable(channel, snapshot);
        var curve = FanCurveRules.BuildFullCurve(table, side, editedPoints);
        if (curve.SequenceEqual(table.Duties(side)))
        {
            return new FanCurveApplyResult(table, curve, Sent: false, []);
        }

        channel.Publish(FanCurveRules.BuildCurvePayload(table.Name, side, curve));
        DiagnosticLog.Write($"Custom profile {targetIndex + 1}: fan curve {table.Name} {side} = {string.Join(',', curve)}");

        var after = table;
        IReadOnlyList<int> mismatched = [];
        for (var attempt = 1; attempt <= VerifyAttempts; attempt++)
        {
            delay(VerifyInterval);
            after = RequestFanTable(channel, snapshot);
            mismatched = FanCurveRules.Verify(after, side, curve);
            if (mismatched.Count == 0)
            {
                break;
            }
        }

        if (mismatched.Count > 0)
        {
            DiagnosticLog.Write($"Fan curve verify mismatch at levels {string.Join(',', mismatched)}: {string.Join(',', after.Duties(side))}");
        }

        return new FanCurveApplyResult(after, curve, Sent: true, mismatched);
    }

    /// <summary>Switch between one shared curve and separate CPU/GPU curves, then read the table back.</summary>
    public FanTableSnapshot SetFanControlRespective(int targetIndex, bool respective)
    {
        using var controlLock = enterLock();
        using var channel = openChannel();
        var snapshot = RequireReady(channel, targetIndex, "fan respective");
        var table = RequestFanTable(channel, snapshot);
        if (table.FanControlRespective == respective)
        {
            return table;
        }

        channel.Publish(FanCurveRules.BuildRespectivePayload(table.Name, respective));
        DiagnosticLog.Write($"Custom profile {targetIndex + 1}: fan respective {table.Name} = {respective}");
        for (var attempt = 1; attempt <= VerifyAttempts; attempt++)
        {
            delay(VerifyInterval);
            table = RequestFanTable(channel, snapshot);
            if (table.FanControlRespective == respective)
            {
                return table;
            }
        }

        throw new InvalidOperationException("已发送，但复读风扇表时分开控制开关没有变化。");
    }

    /// <summary>
    /// The vendor "恢复" button: reset the active profile and its fan table to factory values
    /// (show <see cref="RestoreWarning"/> first), wait for the service, then read both back.
    /// </summary>
    public CustomProfileRestoreResult Restore(int targetIndex)
    {
        using var controlLock = enterLock();
        using var channel = openChannel();
        var snapshot = RequireReady(channel, targetIndex, "restore");
        var table = RequestFanTable(channel, snapshot);

        // Save the current values first; a restore cannot be undone without them, so no backup, no restore.
        string? backupPath = null;
        if (backups is not null)
        {
            backupPath = backups.Save(CustomProfileBackup.Capture(targetIndex, snapshot.Status, table, DateTime.Now));
            DiagnosticLog.Write($"Custom profile {targetIndex + 1}: backup saved to {backupPath}");
        }

        foreach (var payload in FanCurveRules.BuildRestorePayloads(table.Name))
        {
            channel.Publish(payload);
        }

        DiagnosticLog.Write($"Custom profile {targetIndex + 1}: restored defaults ({table.Name})");
        delay(RestoreSettleTime);
        var after = ReadSnapshot(channel, targetIndex);
        return new CustomProfileRestoreResult(after, after.Gate.IsReady ? RequestFanTable(channel, after) : null, backupPath);
    }

    /// <summary>
    /// Write a backup's values back, field by field through <see cref="Apply"/> (so every write is
    /// gated, clamped and verified), in an order that respects the switches: a gated value is only
    /// written when its switch is on in the backup, GPU power only with overclocking off, offsets only
    /// with it on, and PL1/PL2/PL4 in two passes so their ordering rule cannot block the target.
    /// </summary>
    public CustomProfileUndoResult ApplyBackup(int targetIndex, CustomProfileBackup backup)
    {
        if (backup.ProfileIndex != targetIndex)
        {
            throw new InvalidOperationException($"这份备份属于 Profile {backup.ProfileIndex + 1}，不是 Profile {targetIndex + 1}。");
        }

        var problems = new List<string>();
        CustomProfileSnapshot? last = null;

        void Set(CustomProfileField field)
        {
            if (backup.Value(field) is not { } value)
            {
                return;
            }

            try
            {
                var result = Apply(targetIndex, field, value);
                last = result.After;
                if (!result.Verified || result.Value.Value != value)
                {
                    problems.Add($"{CustomProfileFields.Get(field).Label}：期望 {value}，实际 {result.After.Value(field)?.ToString() ?? "无"}");
                }
            }
            catch (CustomProfileGateException)
            {
                throw;
            }
            catch (Exception ex)
            {
                problems.Add($"{CustomProfileFields.Get(field).Label}：{ex.Message}");
            }
        }

        bool On(CustomProfileField field) => backup.Value(field) == 1;

        if (backup.Value(CustomProfileField.HwOcSwitch) is not null)
        {
            Set(CustomProfileField.HwOcSwitch);
        }

        if (On(CustomProfileField.HwOcSwitch))
        {
            Set(CustomProfileField.GpuCoreOffset);
            Set(CustomProfileField.GpuMemoryOffset);
        }
        else
        {
            Set(CustomProfileField.GpuTgp);
            Set(CustomProfileField.GpuDynamicBoostSwitch);
            if (On(CustomProfileField.GpuDynamicBoostSwitch))
            {
                Set(CustomProfileField.GpuDynamicBoost);
            }
        }

        Set(CustomProfileField.TccSwitch);
        if (On(CustomProfileField.TccSwitch))
        {
            Set(CustomProfileField.Tcc);
        }

        // First pass may be clamped by the other limits' old values; the second pass settles them.
        var powerProblems = problems.Count;
        foreach (var pass in new[] { 1, 2 })
        {
            if (pass == 2)
            {
                problems.RemoveRange(powerProblems, problems.Count - powerProblems);
            }

            Set(CustomProfileField.Pl4);
            Set(CustomProfileField.Pl2);
            Set(CustomProfileField.Pl1);
        }

        Set(CustomProfileField.FanSwitchSpeedEnabled);
        if (On(CustomProfileField.FanSwitchSpeedEnabled))
        {
            Set(CustomProfileField.FanSwitchSpeed);
        }

        FanTableSnapshot? table = null;
        try
        {
            table = SetFanControlRespective(targetIndex, backup.FanControlRespective);
            foreach (var (side, curve) in new[] { (FanCurveSide.Cpu, backup.CpuCurve), (FanCurveSide.Gpu, backup.GpuCurve) })
            {
                if (curve.Length == 0 || (side == FanCurveSide.Gpu && !backup.FanControlRespective))
                {
                    continue;
                }

                var result = ApplyFanCurve(targetIndex, side, curve);
                table = result.Table;
                if (!result.Verified)
                {
                    problems.Add($"{(side == FanCurveSide.Cpu ? "CPU" : "GPU")} 风扇曲线复读不一致");
                }
            }
        }
        catch (CustomProfileGateException)
        {
            throw;
        }
        catch (Exception ex)
        {
            problems.Add($"风扇曲线：{ex.Message}");
        }

        DiagnosticLog.Write(
            $"Custom profile {targetIndex + 1}: backup from {backup.CreatedAt:s} re-applied" +
            (problems.Count == 0 ? "" : $" with problems: {string.Join("; ", problems)}"));
        last = Read(targetIndex);
        return new CustomProfileUndoResult(last, table, problems);
    }

    private CustomProfileSnapshot RequireReady(ICustomProfileChannel channel, int targetIndex, string operation)
    {
        var snapshot = ReadSnapshot(channel, targetIndex);
        if (!snapshot.Gate.IsReady)
        {
            DiagnosticLog.Write($"Custom profile {operation} refused: {snapshot.Gate.Status}");
            throw new CustomProfileGateException(snapshot.Gate);
        }

        return snapshot;
    }

    /// <summary>GET_FAN_SPEED_CURVE_SETTING, refusing a table that is not the active profile's.</summary>
    private static FanTableSnapshot RequestFanTable(ICustomProfileChannel channel, CustomProfileSnapshot snapshot)
    {
        var table = channel.RequestFanTable();
        var expected = snapshot.Status.Get("FAN_TableName");
        if (!string.IsNullOrEmpty(expected) && table.Name != expected)
        {
            throw new InvalidOperationException($"风扇表 {table.Name} 不属于当前 Profile（应为 {expected}），已停止。");
        }

        return table;
    }

    private CustomProfileSnapshot ReadSnapshot(ICustomProfileChannel channel, int targetIndex)
    {
        var reading = channel.RequestStatus();
        ModeState? mainOption = reading.Status.OperatingMode is null ? readMainOption() : null;
        var gate = CustomProfileRules.CheckGate(reading.Status, targetIndex, reading.TrayOperatingMode, mainOption);
        return new CustomProfileSnapshot(targetIndex, reading.Status, gate);
    }
}
