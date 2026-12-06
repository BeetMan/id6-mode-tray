using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;

namespace ID6ModeTray;

internal sealed record CustomProfileOption(int Index, string Label);

/// <summary>
/// One editable value in the custom-profile editor. Sliders bind <see cref="Value"/> as a local
/// draft and call <see cref="Commit"/> on release; switches toggle through <see cref="ToggleCommand"/>
/// and snap back to the confirmed state when a write fails.
/// </summary>
internal sealed class CustomFieldViewModel : ObservableObject
{
    private readonly CustomProfileEditorViewModel owner;
    private int? confirmed;
    private double draft;
    private ValueRange range = new(0, 1);
    private bool isAvailable;

    public CustomFieldViewModel(
        CustomProfileEditorViewModel owner,
        CustomProfileField field,
        string label,
        string hint)
    {
        this.owner = owner;
        Field = field;
        Info = CustomProfileFields.Get(field);
        Label = label;
        Hint = hint;
        ToggleCommand = new RelayCommand(_ => owner.Submit(Field, IsOn ? 0 : 1), _ => IsEnabled);
    }

    public CustomProfileField Field { get; }

    public CustomProfileFieldInfo Info { get; }

    public string Label { get; }

    public string Hint { get; }

    public RelayCommand ToggleCommand { get; }

    public int? Confirmed => confirmed;

    public double Minimum => range.Minimum;

    public double Maximum => range.Maximum;

    public double Step => range.Step;

    public double LargeStep => range.Step * 5;

    public string MinimumText => Format(range.Minimum);

    public string MaximumText => Format(range.Maximum);

    public string RangeText =>
        $"{range.Minimum.ToString(CultureInfo.InvariantCulture)} – {Format(range.Maximum)}";

    /// <summary>Slider draft. Not written until <see cref="Commit"/>.</summary>
    public double Value
    {
        get => draft;
        set
        {
            if (Set(ref draft, value))
            {
                Raise(nameof(DisplayValue));
                Raise(nameof(WarningText));
                Raise(nameof(HasWarning));
            }
        }
    }

    public string DisplayValue => confirmed is null && !isAvailable ? "—" : Format((int)Math.Round(draft));

    /// <summary>Vendor-style overclocking warning when the draft exceeds the safe threshold.</summary>
    public string? WarningText =>
        OverclockWarnings.ThresholdFor(Field) is { } threshold && draft > threshold
            ? $"超过 {threshold} {Info.Unit} 可能导致画面异常、死机或蓝屏"
            : null;

    public bool HasWarning => WarningText is not null;

    public bool IsOn => confirmed == 1;

    public bool IsVisible => isAvailable;

    /// <summary>Editable now: profile confirmed active, not busy, and its switch (if any) is on.</summary>
    public bool IsEnabled =>
        isAvailable &&
        owner.IsEditable &&
        !owner.IsBusy &&
        (Info.RequiresSwitch is not { } required || owner.Field(required).IsOn);

    public Brush Accent => owner.Accent;

    public Brush OnAccent => owner.OnAccent;

    public string AutomationName => $"{Label}，{DisplayValue}";

    /// <summary>Send the slider draft if it differs from the confirmed value.</summary>
    public void Commit()
    {
        if (!IsEnabled)
        {
            return;
        }

        var value = (int)Math.Round(draft);
        if (value != confirmed)
        {
            owner.Submit(Field, value);
        }
    }

    internal void Update(CustomProfileSnapshot? snapshot)
    {
        isAvailable = snapshot is not null && snapshot.IsAvailable(Field);
        if (snapshot?.Range(Field) is { } newRange)
        {
            range = newRange;
        }

        confirmed = snapshot?.Value(Field);
        draft = confirmed is { } value ? range.Clamp(value) : range.Minimum;
        RaiseAll();
        ToggleCommand.NotifyCanExecuteChanged();
    }

    internal void RefreshEnabled()
    {
        Raise(nameof(IsEnabled));
        Raise(nameof(Accent));
        Raise(nameof(OnAccent));
        ToggleCommand.NotifyCanExecuteChanged();
    }

    private string Format(int value) =>
        Info.Unit.Length == 0
            ? value.ToString(CultureInfo.InvariantCulture)
            : $"{value.ToString(CultureInfo.InvariantCulture)} {Info.Unit}";
}

/// <summary>One point of a fan curve: a vertical slider for the duty at one temperature level.</summary>
internal sealed class FanPointViewModel : ObservableObject
{
    private double value;

    public FanPointViewModel(FanCurveViewModel curve, int index, string label)
    {
        Curve = curve;
        Index = index;
        Label = label;
    }

    public FanCurveViewModel Curve { get; }

    public int Index { get; }

    public string Label { get; }

    public double Value
    {
        get => value;
        set
        {
            if (Math.Abs(this.value - value) > 0.001)
            {
                Curve.MovePoint(Index, (int)Math.Round(value));
            }
        }
    }

    public string Display => $"{(int)Math.Round(value)}%";

    public bool IsEnabled => Curve.IsEnabled;

    public string AutomationName => $"{Curve.Title} {Label}，{Display}";

    internal void SetValue(int duty)
    {
        if (Math.Abs(value - duty) > 0.001)
        {
            value = duty;
            Raise(nameof(Value));
            Raise(nameof(Display));
            Raise(nameof(AutomationName));
        }
    }

    internal void RefreshEnabled() => Raise(nameof(IsEnabled));
}

/// <summary>
/// One fan curve (CPU or GPU). Dragging a point pushes its neighbours so the curve never drops as
/// temperature rises; the whole curve is written when the slider is released.
/// </summary>
internal sealed class FanCurveViewModel : ObservableObject
{
    private readonly CustomProfileEditorViewModel owner;
    private int[] confirmed = [];
    private int[] drafts = [];
    private bool hasTable;
    private bool respective;

    public FanCurveViewModel(CustomProfileEditorViewModel owner, FanCurveSide side)
    {
        this.owner = owner;
        Side = side;
    }

    public FanCurveSide Side { get; }

    public ObservableCollection<FanPointViewModel> Points { get; } = [];

    public string Title => Side == FanCurveSide.Gpu
        ? "GPU 风扇曲线"
        : respective ? "CPU 风扇曲线" : "风扇曲线（CPU 与 GPU 共用）";

    public bool IsVisible => owner.IsEditable && hasTable && Points.Count > 0 && (Side == FanCurveSide.Cpu || respective);

    public bool IsEnabled => owner.IsEditable && !owner.IsBusy;

    public IReadOnlyList<int> Drafts => drafts;

    public Brush Accent => owner.Accent;

    internal void MovePoint(int index, int duty)
    {
        drafts = FanCurveRules.SetPoint(drafts, index, duty);
        for (var i = 0; i < Points.Count; i++)
        {
            Points[i].SetValue(drafts[i]);
        }
    }

    /// <summary>Write the curve if any point differs from the table.</summary>
    public void Commit()
    {
        if (IsEnabled && !drafts.SequenceEqual(confirmed))
        {
            owner.SubmitFanCurve(Side, drafts);
        }
    }

    internal void Update(FanTableSnapshot? table)
    {
        hasTable = table is not null;
        respective = table?.FanControlRespective ?? false;
        var count = table is null ? 0 : FanCurveRules.EditablePoints(table, Side);
        confirmed = table is null ? [] : table.Duties(Side).Take(count).ToArray();
        drafts = confirmed.ToArray();
        if (Points.Count != count || (table is not null && Points.Select(point => point.Label)
                .Where((label, i) => label != FanCurveRules.PointLabel(table, Side, i)).Any()))
        {
            Points.Clear();
            for (var i = 0; i < count; i++)
            {
                Points.Add(new FanPointViewModel(this, i, FanCurveRules.PointLabel(table!, Side, i)));
            }
        }

        for (var i = 0; i < count; i++)
        {
            Points[i].SetValue(drafts[i]);
        }

        RaiseAll();
        RefreshEnabled();
    }

    internal void RefreshEnabled()
    {
        foreach (var point in Points)
        {
            point.RefreshEnabled();
        }

        Raise(nameof(IsEnabled));
        Raise(nameof(IsVisible));
        Raise(nameof(Accent));
    }
}

/// <summary>
/// View model for the custom-profile editor window. All hardware work goes through
/// <see cref="CustomProfileEditor"/> on a background thread; the profile shown is only edited
/// once Fan/Status confirms it is the active custom profile.
/// </summary>
internal sealed class CustomProfileEditorViewModel : ObservableObject
{
    public const string OverclockWarning =
        "打开显卡超频后可以调整核心和显存频率偏移。超频可能导致画面异常、程序崩溃、死机或蓝屏，" +
        "打开后显卡功耗 (TGP) 和 Dynamic Boost 会由智控中心接管而无法调整。";

    private readonly CustomProfileEditor editor;
    private readonly Func<ConfirmRequest, bool> confirm;
    private readonly Action? profileActivated;
    private readonly Dictionary<CustomProfileField, CustomFieldViewModel> fields = [];
    private CustomProfileOption? selectedProfile;
    private CustomProfileSnapshot? snapshot;
    private FanTableSnapshot? fanTable;
    private CustomProfileBackup? latestBackup;
    private bool isBusy;
    private bool dark;
    private string statusMessage = "正在读取…";
    private bool statusIsWarning;
    private Task pending = Task.CompletedTask;

    public CustomProfileEditorViewModel(
        CustomProfileEditor editor,
        IEnumerable<ModeDefinition> customModes,
        int? initialIndex,
        bool dark,
        Func<ConfirmRequest, bool> confirm,
        Action? profileActivated = null)
    {
        this.editor = editor;
        this.dark = dark;
        this.confirm = confirm;
        this.profileActivated = profileActivated;
        foreach (var mode in customModes.Where(mode => mode.OperatingMode == CustomProfileRules.CustomOperatingMode)
                     .OrderBy(mode => mode.ProfileIndex))
        {
            Profiles.Add(new CustomProfileOption(mode.ProfileIndex, mode.Label));
        }

        Pl1 = Add(CustomProfileField.Pl1, "PL1", "长时功耗墙");
        Pl2 = Add(CustomProfileField.Pl2, "PL2", "短时功耗墙，不低于 PL1");
        Pl4 = Add(CustomProfileField.Pl4, "PL4", "瞬时功耗峰值，不低于 PL2");
        TccSwitch = Add(CustomProfileField.TccSwitch, "温度墙", "限制 CPU 最高温度");
        Tcc = Add(CustomProfileField.Tcc, "温度上限", "CPU 到达此温度后降频");
        Tgp = Add(CustomProfileField.GpuTgp, "显卡功耗 (TGP)", "显卡目标功耗");
        DynamicBoostSwitch = Add(CustomProfileField.GpuDynamicBoostSwitch, "Dynamic Boost", "CPU 空闲时把功耗分给显卡");
        DynamicBoost = Add(CustomProfileField.GpuDynamicBoost, "加成功率", "显卡额外可用功耗");
        HwOcSwitch = Add(CustomProfileField.HwOcSwitch, "显卡超频", "打开后可调整核心和显存频率");
        GpuCore = Add(CustomProfileField.GpuCoreOffset, "核心频率偏移", "在默认频率上增加");
        GpuMemory = Add(CustomProfileField.GpuMemoryOffset, "显存频率偏移", "在默认频率上增减");
        FanSwitch = Add(CustomProfileField.FanSwitchSpeedEnabled, "风扇灵敏度", "自定义风扇转速变化的快慢");
        FanSpeed = Add(CustomProfileField.FanSwitchSpeed, "变化间隔", "每 0.5% 转速用时，越小越灵敏");
        CpuCurve = new FanCurveViewModel(this, FanCurveSide.Cpu);
        GpuCurve = new FanCurveViewModel(this, FanCurveSide.Gpu);

        RefreshCommand = new RelayCommand(_ => Track(LoadAsync()), _ => !IsBusy && SelectedProfile is not null);
        ActivateCommand = new RelayCommand(_ => Track(ActivateAsync()), _ => CanActivate);
        RestoreCommand = new RelayCommand(_ => Track(RestoreAsync()), _ => IsEditable && !IsBusy && fanTable is not null);
        UndoRestoreCommand = new RelayCommand(_ => Track(UndoRestoreAsync()), _ => IsEditable && !IsBusy && latestBackup is not null);
        ToggleRespectiveCommand = new RelayCommand(
            _ => Track(SetRespectiveAsync(!FanRespective)),
            _ => IsEditable && !IsBusy && fanTable is not null);

        selectedProfile = Profiles.FirstOrDefault(profile => profile.Index == initialIndex) ?? Profiles.FirstOrDefault();
        if (selectedProfile is null)
        {
            statusMessage = "没有找到已启用的自定义配置。";
            statusIsWarning = true;
        }
    }

    public ObservableCollection<CustomProfileOption> Profiles { get; } = [];

    public CustomFieldViewModel Pl1 { get; }

    public CustomFieldViewModel Pl2 { get; }

    public CustomFieldViewModel Pl4 { get; }

    public CustomFieldViewModel TccSwitch { get; }

    public CustomFieldViewModel Tcc { get; }

    public CustomFieldViewModel Tgp { get; }

    public CustomFieldViewModel DynamicBoostSwitch { get; }

    public CustomFieldViewModel DynamicBoost { get; }

    public CustomFieldViewModel HwOcSwitch { get; }

    public CustomFieldViewModel GpuCore { get; }

    public CustomFieldViewModel GpuMemory { get; }

    public CustomFieldViewModel FanSwitch { get; }

    public CustomFieldViewModel FanSpeed { get; }

    public FanCurveViewModel CpuCurve { get; }

    public FanCurveViewModel GpuCurve { get; }

    public RelayCommand RefreshCommand { get; }

    public RelayCommand ActivateCommand { get; }

    public RelayCommand RestoreCommand { get; }

    public RelayCommand ToggleRespectiveCommand { get; }

    public RelayCommand UndoRestoreCommand { get; }

    public bool CanUndoRestore => IsEditable && latestBackup is not null;

    public string UndoRestoreToolTip => latestBackup is null
        ? ""
        : $"改回 {latestBackup.CreatedAt:M月d日 HH:mm} 恢复默认前的设置";

    /// <summary>The last started operation, for tests and for the window to await on close.</summary>
    public Task Pending => pending;

    public CustomProfileOption? SelectedProfile
    {
        get => selectedProfile;
        set
        {
            if (value is null || IsBusy || !Set(ref selectedProfile, value))
            {
                Raise();
                return;
            }

            snapshot = null;
            fanTable = null;
            UpdateFields();
            Track(LoadAsync());
        }
    }

    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (Set(ref isBusy, value))
            {
                Raise(nameof(IsIdle));
                RefreshDerived();
            }
        }
    }

    public bool IsIdle => !IsBusy;

    public bool IsEditable => snapshot?.Gate.IsReady == true;

    public bool CanActivate =>
        !IsBusy &&
        SelectedProfile is not null &&
        snapshot?.Gate.Status is CustomProfileGateStatus.NotCustomMode or CustomProfileGateStatus.WrongProfile;

    public string GateMessage => snapshot?.Gate.Status switch
    {
        null => SelectedProfile is null ? "" : "正在读取当前状态…",
        CustomProfileGateStatus.Ready => snapshot.Gate.Message,
        CustomProfileGateStatus.Unknown => snapshot.Gate.Message,
        _ => $"{snapshot.Gate.Message}切换后才能查看和修改它的参数。"
    };

    public bool GateIsWarning => snapshot is not null && !snapshot.Gate.IsReady;

    public string StatusMessage
    {
        get => statusMessage;
        private set => Set(ref statusMessage, value);
    }

    public bool StatusIsWarning
    {
        get => statusIsWarning;
        private set
        {
            if (Set(ref statusIsWarning, value))
            {
                Raise(nameof(StatusBrush));
            }
        }
    }

    public Brush StatusBrush => StatusIsWarning
        ? ModePalette.Brush(ModePalette.Warning(dark))
        : ModePalette.Brush(ModePalette.Accent(ModeKind.Custom, dark));

    public Brush GateBrush => GateIsWarning
        ? ModePalette.Brush(ModePalette.Warning(dark))
        : ModePalette.Brush(ModePalette.Accent(ModeKind.Custom, dark));

    public string GateGlyph => GateIsWarning ? "" : "";

    public Brush Accent => ModePalette.Brush(ModePalette.Accent(ModeKind.Custom, dark));

    public Brush OnAccent => ModePalette.Brush(ModePalette.OnAccent(dark));

    public Brush WarningBrush => ModePalette.Brush(ModePalette.Warning(dark));

    public bool FanRespective => fanTable?.FanControlRespective == true;

    // Fan/Status always describes the active profile, so values are only shown once the
    // selected profile is confirmed active; otherwise they would belong to another profile.
    public bool ShowCpu => IsEditable && (Pl1.IsVisible || Pl2.IsVisible || Pl4.IsVisible);

    public bool ShowTcc => IsEditable && TccSwitch.IsVisible;

    public bool ShowGpu => IsEditable && (Tgp.IsVisible || DynamicBoostSwitch.IsVisible);

    /// <summary>Shown when hardware overclocking hides TGP/Dynamic Boost, so the GPU card is not just empty.</summary>
    public bool ShowGpuPowerLocked => IsEditable && !ShowGpu && HwOcSwitch.IsOn;

    public bool ShowOverclock => IsEditable && HwOcSwitch.IsVisible;

    public bool ShowOverclockOffsets => ShowOverclock && HwOcSwitch.IsOn;

    public bool ShowGpuPowerSection => ShowGpu || ShowGpuPowerLocked;

    public bool ShowGpuColumn => ShowGpuPowerSection || ShowOverclock;

    public bool ShowFan => IsEditable && FanSwitch.IsVisible;

    public bool ShowFanCurves => IsEditable && fanTable is not null;

    public bool ShowTabs => IsEditable;

    internal CustomFieldViewModel Field(CustomProfileField field) => fields[field];

    public void SetDark(bool value)
    {
        dark = value;
        RefreshDerived();
    }

    public Task LoadAsync()
    {
        if (SelectedProfile is not { } profile)
        {
            return Task.CompletedTask;
        }

        return RunAsync("正在读取…", () => ReadWithTable(profile.Index), result =>
        {
            ApplySnapshot(result.Snapshot, result.Table);
            // When locked, the gate card already explains why; keep the status line quiet.
            StatusMessage = result.Snapshot.Gate.IsReady ? "松开滑块或切换开关后立即写入，由智控中心服务保存。" : "";
            StatusIsWarning = false;
        });
    }

    public async Task ActivateAsync()
    {
        if (!CanActivate || SelectedProfile is not { } profile)
        {
            return;
        }

        if (!confirm(new ConfirmRequest($"切换到 {profile.Label}？", CustomProfileEditor.SwitchWarning, "切换")))
        {
            return;
        }

        await RunAsync($"正在切换到 {profile.Label}…", () =>
        {
            var activated = editor.ActivateAndRead(profile.Index);
            return (Snapshot: activated, Table: activated.Gate.IsReady ? editor.ReadFanTable(profile.Index) : null);
        }, result =>
        {
            ApplySnapshot(result.Snapshot, result.Table);
            StatusMessage = result.Snapshot.Gate.IsReady ? $"已切换到 {profile.Label}，可以编辑。" : result.Snapshot.Gate.Message;
            StatusIsWarning = !result.Snapshot.Gate.IsReady;
        });
        profileActivated?.Invoke();
    }

    public Task RestoreAsync()
    {
        if (!IsEditable || IsBusy || SelectedProfile is not { } profile)
        {
            return Task.CompletedTask;
        }

        if (!confirm(new ConfirmRequest($"恢复 {profile.Label} 的默认设置？", CustomProfileEditor.RestoreWarning, "恢复默认")))
        {
            return Task.CompletedTask;
        }

        return RunAsync("正在恢复默认设置…", () => editor.Restore(profile.Index), result =>
        {
            ApplySnapshot(result.After, result.Table);
            StatusMessage = result.After.Gate.IsReady
                ? $"{profile.Label} 已恢复默认设置。原设置已备份，可以点「撤销恢复」改回。"
                : result.After.Gate.Message;
            StatusIsWarning = !result.After.Gate.IsReady;
        });
    }

    public Task UndoRestoreAsync()
    {
        if (!IsEditable || IsBusy || SelectedProfile is not { } profile || latestBackup is not { } backup)
        {
            return Task.CompletedTask;
        }

        var message = $"会把 {profile.Label} 改回 {backup.CreatedAt:M月d日 HH:mm} 恢复默认前的设置，逐项写入并复读确认。";
        if (backup.Value(CustomProfileField.HwOcSwitch) == 1)
        {
            message += "\n\n备份里显卡超频是打开的，撤销时会重新打开超频并应用当时的频率偏移。";
        }

        if (!confirm(new ConfirmRequest("撤销恢复默认？", message, "撤销恢复")))
        {
            return Task.CompletedTask;
        }

        return RunAsync("正在改回恢复前的设置…", () => editor.ApplyBackup(profile.Index, backup), result =>
        {
            ApplySnapshot(result.After, result.Table);
            if (result.Complete)
            {
                StatusMessage = $"{profile.Label} 已改回 {backup.CreatedAt:M月d日 HH:mm} 的设置，复读一致。";
                StatusIsWarning = false;
            }
            else
            {
                StatusMessage = "已改回大部分设置，但有些项目没有成功：" + string.Join("；", result.Problems);
                StatusIsWarning = true;
            }
        });
    }

    public Task SetRespectiveAsync(bool respective)
    {
        if (!IsEditable || IsBusy || SelectedProfile is not { } profile || fanTable is null)
        {
            return Task.CompletedTask;
        }

        return RunAsync("正在切换风扇控制方式…", () => editor.SetFanControlRespective(profile.Index, respective), table =>
        {
            fanTable = table;
            UpdateFields();
            StatusMessage = table.FanControlRespective ? "CPU 和 GPU 风扇已分开控制。" : "CPU 和 GPU 风扇共用一条曲线。";
            StatusIsWarning = false;
        });
    }

    /// <summary>Write one field (called by sliders on release and by switches).</summary>
    internal void Submit(CustomProfileField field, int value)
    {
        if (!IsEditable || IsBusy || SelectedProfile is not { } profile)
        {
            return;
        }

        if (field == CustomProfileField.HwOcSwitch && value == 1 &&
            !confirm(new ConfirmRequest("打开显卡超频？", OverclockWarning + PendingOffsetsNote(), "打开超频")))
        {
            UpdateFields();
            return;
        }

        var info = CustomProfileFields.Get(field);
        Track(RunAsync($"正在写入 {Field(field).Label}…", () => editor.Apply(profile.Index, field, value), result =>
        {
            ApplySnapshot(result.After, fanTable);
            var label = Field(field).Label;
            var shown = info.IsSwitch ? (result.Value.Value == 1 ? "开" : "关") : FormatValue(info, result.Value.Value);
            var note = result.Value.WasAdjusted ? $"（{result.Value.Adjustment}）" : "";
            if (!result.Sent)
            {
                StatusMessage = $"{label} 已是 {shown}，未发送。{note}";
                StatusIsWarning = result.Value.WasAdjusted;
            }
            else if (result.Verified)
            {
                StatusMessage = $"{label} 已设为 {shown}，复读一致。{note}";
                StatusIsWarning = result.Value.WasAdjusted;
            }
            else
            {
                StatusMessage = $"{label} 已发送 {shown}，但复读不一致：" +
                                string.Join("；", result.Mismatches.Select(mismatch => mismatch.Describe()));
                StatusIsWarning = true;
            }
        }));
    }

    /// <summary>Write one fan curve (called when a curve point is released).</summary>
    internal void SubmitFanCurve(FanCurveSide side, IReadOnlyList<int> points)
    {
        if (!IsEditable || IsBusy || SelectedProfile is not { } profile || fanTable is null)
        {
            return;
        }

        var curve = side == FanCurveSide.Cpu ? CpuCurve : GpuCurve;
        var edited = points.ToArray();
        Track(RunAsync($"正在写入{curve.Title}…", () => editor.ApplyFanCurve(profile.Index, side, edited), result =>
        {
            fanTable = result.Table;
            UpdateFields();
            if (!result.Sent)
            {
                StatusMessage = $"{curve.Title}没有变化，未发送。";
                StatusIsWarning = false;
            }
            else if (result.Verified)
            {
                StatusMessage = $"{curve.Title}已写入，复读一致。";
                StatusIsWarning = false;
            }
            else
            {
                StatusMessage = $"{curve.Title}已发送，但复读不一致（档位 {string.Join("、", result.MismatchedLevels)}）。";
                StatusIsWarning = true;
            }
        }));
    }

    /// <summary>
    /// The offsets stay stored while overclocking is off (their sliders are hidden then), and apply
    /// as soon as it is switched back on, so the confirmation spells them out.
    /// </summary>
    private string PendingOffsetsNote()
    {
        string Offset(CustomFieldViewModel field) =>
            field.Confirmed is { } value ? $"{value:+0;-0;0} MHz" : "—";
        return $"\n\n打开后会立即应用已保存的偏移：核心 {Offset(GpuCore)}，显存 {Offset(GpuMemory)}。";
    }

    private (CustomProfileSnapshot Snapshot, FanTableSnapshot? Table) ReadWithTable(int index)
    {
        var read = editor.Read(index);
        return (read, read.Gate.IsReady ? editor.ReadFanTable(index) : null);
    }

    private async Task RunAsync<T>(string busyText, Func<T> work, Action<T> onSuccess)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = busyText;
        StatusIsWarning = false;
        try
        {
            var result = await Task.Run(work);
            IsBusy = false;
            onSuccess(result);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Custom profile editor: {busyText} failed: {ex}");
            IsBusy = false;
            StatusMessage = ex.Message;
            StatusIsWarning = true;
            if (ex is CustomProfileGateException && SelectedProfile is not null)
            {
                // Someone switched modes underneath us: re-read so the UI locks.
                try
                {
                    var index = SelectedProfile.Index;
                    var reread = await Task.Run(() => ReadWithTable(index));
                    ApplySnapshot(reread.Snapshot, reread.Table);
                }
                catch (Exception readError)
                {
                    DiagnosticLog.Write($"Custom profile editor re-read failed: {readError.Message}");
                }
            }
            else
            {
                // Snap sliders, switches and curves back to the last confirmed values.
                UpdateFields();
            }
        }
    }

    private void ApplySnapshot(CustomProfileSnapshot value, FanTableSnapshot? table)
    {
        snapshot = value;
        fanTable = value.Gate.IsReady ? table : null;
        latestBackup = LoadBackup(value.TargetIndex);
        UpdateFields();
    }

    private CustomProfileBackup? LoadBackup(int index)
    {
        try
        {
            return editor.LatestBackup(index);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Custom profile backup lookup failed: {ex.Message}");
            return null;
        }
    }

    private void UpdateFields()
    {
        foreach (var field in fields.Values)
        {
            field.Update(snapshot);
        }

        CpuCurve.Update(IsEditable ? fanTable : null);
        GpuCurve.Update(IsEditable ? fanTable : null);
        RefreshDerived();
    }

    private void RefreshDerived()
    {
        foreach (var field in fields.Values)
        {
            field.RefreshEnabled();
        }

        CpuCurve.RefreshEnabled();
        GpuCurve.RefreshEnabled();
        Raise(nameof(IsEditable));
        Raise(nameof(CanActivate));
        Raise(nameof(GateMessage));
        Raise(nameof(GateIsWarning));
        Raise(nameof(GateBrush));
        Raise(nameof(GateGlyph));
        Raise(nameof(StatusBrush));
        Raise(nameof(Accent));
        Raise(nameof(OnAccent));
        Raise(nameof(WarningBrush));
        Raise(nameof(FanRespective));
        Raise(nameof(ShowCpu));
        Raise(nameof(ShowTcc));
        Raise(nameof(ShowGpu));
        Raise(nameof(ShowGpuPowerLocked));
        Raise(nameof(ShowOverclock));
        Raise(nameof(ShowOverclockOffsets));
        Raise(nameof(ShowGpuPowerSection));
        Raise(nameof(ShowGpuColumn));
        Raise(nameof(ShowFan));
        Raise(nameof(ShowFanCurves));
        Raise(nameof(ShowTabs));
        RefreshCommand.NotifyCanExecuteChanged();
        ActivateCommand.NotifyCanExecuteChanged();
        RestoreCommand.NotifyCanExecuteChanged();
        ToggleRespectiveCommand.NotifyCanExecuteChanged();
        UndoRestoreCommand.NotifyCanExecuteChanged();
        Raise(nameof(CanUndoRestore));
        Raise(nameof(UndoRestoreToolTip));
    }

    private void Track(Task task) => pending = task;

    private CustomFieldViewModel Add(CustomProfileField field, string label, string hint)
    {
        var viewModel = new CustomFieldViewModel(this, field, label, hint);
        fields[field] = viewModel;
        return viewModel;
    }

    private static string FormatValue(CustomProfileFieldInfo info, int value) =>
        info.Unit.Length == 0 ? value.ToString(CultureInfo.InvariantCulture) : $"{value} {info.Unit}";
}
