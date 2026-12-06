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
            }
        }
    }

    public string DisplayValue => confirmed is null && !isAvailable ? "—" : Format((int)Math.Round(draft));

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

/// <summary>
/// View model for the custom-profile editor window. All hardware work goes through
/// <see cref="CustomProfileEditor"/> on a background thread; the profile shown is only edited
/// once Fan/Status confirms it is the active custom profile.
/// </summary>
internal sealed class CustomProfileEditorViewModel : ObservableObject
{
    private readonly CustomProfileEditor editor;
    private readonly Func<string, bool> confirmSwitch;
    private readonly Action? profileActivated;
    private readonly Dictionary<CustomProfileField, CustomFieldViewModel> fields = [];
    private CustomProfileOption? selectedProfile;
    private CustomProfileSnapshot? snapshot;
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
        Func<string, bool> confirmSwitch,
        Action? profileActivated = null)
    {
        this.editor = editor;
        this.dark = dark;
        this.confirmSwitch = confirmSwitch;
        this.profileActivated = profileActivated;
        foreach (var mode in customModes.Where(mode => mode.OperatingMode == CustomProfileRules.CustomOperatingMode)
                     .OrderBy(mode => mode.ProfileIndex))
        {
            Profiles.Add(new CustomProfileOption(mode.ProfileIndex, mode.Label));
        }

        Pl1 = Add(CustomProfileField.Pl1, "PL1", "长时功耗墙");
        Pl2 = Add(CustomProfileField.Pl2, "PL2", "短时功耗墙，不低于 PL1");
        Tgp = Add(CustomProfileField.GpuTgp, "显卡功耗 (TGP)", "显卡目标功耗");
        DynamicBoostSwitch = Add(CustomProfileField.GpuDynamicBoostSwitch, "Dynamic Boost", "CPU 空闲时把功耗分给显卡");
        DynamicBoost = Add(CustomProfileField.GpuDynamicBoost, "加成功率", "显卡额外可用功耗");
        FanSwitch = Add(CustomProfileField.FanSwitchSpeedEnabled, "风扇灵敏度", "自定义风扇转速变化的快慢");
        FanSpeed = Add(CustomProfileField.FanSwitchSpeed, "变化间隔", "每 0.5% 转速用时，越小越灵敏");

        RefreshCommand = new RelayCommand(_ => Track(LoadAsync()), _ => !IsBusy && SelectedProfile is not null);
        ActivateCommand = new RelayCommand(_ => Track(ActivateAsync()), _ => CanActivate);

        selectedProfile = Profiles.FirstOrDefault(profile => profile.Index == initialIndex) ?? Profiles.FirstOrDefault();
        if (selectedProfile is null)
        {
            statusMessage = "没有找到已启用的自定义 Profile。";
            statusIsWarning = true;
        }
    }

    public ObservableCollection<CustomProfileOption> Profiles { get; } = [];

    public CustomFieldViewModel Pl1 { get; }

    public CustomFieldViewModel Pl2 { get; }

    public CustomFieldViewModel Tgp { get; }

    public CustomFieldViewModel DynamicBoostSwitch { get; }

    public CustomFieldViewModel DynamicBoost { get; }

    public CustomFieldViewModel FanSwitch { get; }

    public CustomFieldViewModel FanSpeed { get; }

    public RelayCommand RefreshCommand { get; }

    public RelayCommand ActivateCommand { get; }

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

    // Fan/Status always describes the active profile, so values are only shown once the
    // selected profile is confirmed active; otherwise they would belong to another profile.
    public bool ShowCpu => IsEditable && (Pl1.IsVisible || Pl2.IsVisible);

    public bool ShowGpu => IsEditable && (Tgp.IsVisible || DynamicBoostSwitch.IsVisible);

    public bool ShowFan => IsEditable && FanSwitch.IsVisible;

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

        return RunAsync("正在读取…", () => editor.Read(profile.Index), result =>
        {
            ApplySnapshot(result);
            // When locked, the gate card already explains why; keep the status line quiet.
            StatusMessage = result.Gate.IsReady ? "松开滑块或切换开关后立即写入，由智控中心服务保存。" : "";
            StatusIsWarning = false;
        });
    }

    public async Task ActivateAsync()
    {
        if (!CanActivate || SelectedProfile is not { } profile)
        {
            return;
        }

        if (!confirmSwitch($"{CustomProfileEditor.SwitchWarning}\n\n要切换到 {profile.Label} 吗？"))
        {
            return;
        }

        await RunAsync($"正在切换到 {profile.Label}…", () => editor.ActivateAndRead(profile.Index), result =>
        {
            ApplySnapshot(result);
            StatusMessage = result.Gate.IsReady ? $"已切换到 {profile.Label}，可以编辑。" : result.Gate.Message;
            StatusIsWarning = !result.Gate.IsReady;
        });
        profileActivated?.Invoke();
    }

    /// <summary>Write one field (called by sliders on release and by switches).</summary>
    internal void Submit(CustomProfileField field, int value)
    {
        if (!IsEditable || IsBusy || SelectedProfile is not { } profile)
        {
            return;
        }

        var info = CustomProfileFields.Get(field);
        Track(RunAsync($"正在写入 {Field(field).Label}…", () => editor.Apply(profile.Index, field, value), result =>
        {
            ApplySnapshot(result.After);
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
                    ApplySnapshot(await Task.Run(() => editor.Read(SelectedProfile.Index)));
                }
                catch (Exception readError)
                {
                    DiagnosticLog.Write($"Custom profile editor re-read failed: {readError.Message}");
                }
            }
            else
            {
                // Snap sliders and switches back to the last confirmed values.
                UpdateFields();
            }
        }
    }

    private void ApplySnapshot(CustomProfileSnapshot value)
    {
        snapshot = value;
        UpdateFields();
    }

    private void UpdateFields()
    {
        foreach (var field in fields.Values)
        {
            field.Update(snapshot);
        }

        RefreshDerived();
    }

    private void RefreshDerived()
    {
        foreach (var field in fields.Values)
        {
            field.RefreshEnabled();
        }

        Raise(nameof(IsEditable));
        Raise(nameof(CanActivate));
        Raise(nameof(GateMessage));
        Raise(nameof(GateIsWarning));
        Raise(nameof(GateBrush));
        Raise(nameof(GateGlyph));
        Raise(nameof(StatusBrush));
        Raise(nameof(Accent));
        Raise(nameof(OnAccent));
        Raise(nameof(ShowCpu));
        Raise(nameof(ShowGpu));
        Raise(nameof(ShowFan));
        RefreshCommand.NotifyCanExecuteChanged();
        ActivateCommand.NotifyCanExecuteChanged();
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
