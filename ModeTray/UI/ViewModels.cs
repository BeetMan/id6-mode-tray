using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Media;

namespace ID6ModeTray;

internal abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        Raise(name);
        return true;
    }

    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected void RaiseAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}

internal sealed class RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;

    public void Execute(object? parameter)
    {
        if (CanExecute(parameter))
        {
            execute(parameter);
        }
    }

    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

internal sealed class ModeItemViewModel : ObservableObject
{
    private bool isActive;
    private bool isPending;
    private bool dark;

    public ModeItemViewModel(ModeDefinition mode, bool dark)
    {
        Mode = mode;
        Kind = ModePalette.KindOf(mode);
        this.dark = dark;
        (Title, Subtitle) = Describe(mode, Kind);
    }

    public ModeDefinition Mode { get; }

    public ModeKind Kind { get; }

    public string Title { get; }

    public string Subtitle { get; }

    public string Glyph => ModePalette.Glyph(Kind);

    public Brush Accent => ModePalette.Brush(ModePalette.Accent(Kind, dark));

    public Brush OnAccent => ModePalette.Brush(ModePalette.OnAccent(dark));

    public string AutomationName => IsActive ? $"{Title}，{Subtitle}，当前模式" : $"{Title}，{Subtitle}";

    public bool IsActive
    {
        get => isActive;
        set
        {
            if (Set(ref isActive, value))
            {
                Raise(nameof(AutomationName));
            }
        }
    }

    /// <summary>True while a switch to this mode is in flight.</summary>
    public bool IsPending
    {
        get => isPending;
        set => Set(ref isPending, value);
    }

    public void SetDark(bool value)
    {
        dark = value;
        Raise(nameof(Accent));
        Raise(nameof(OnAccent));
    }

    internal static (string Title, string Subtitle) Describe(ModeDefinition mode, ModeKind kind)
    {
        if (kind != ModeKind.Custom)
        {
            return (mode.Label, ModePalette.Subtitle(kind));
        }

        var slot = $"Profile {mode.ProfileIndex + 1}";
        var separator = mode.Label.IndexOf(" - ", StringComparison.Ordinal);
        if (separator >= 0 && separator + 3 < mode.Label.Length)
        {
            return (mode.Label[(separator + 3)..], slot);
        }

        return (mode.Label, mode.Label == slot ? "自定义 Profile" : slot);
    }
}

internal sealed class PopupViewModel : ObservableObject
{
    private readonly Action<ModeDefinition> switchMode;
    private readonly Action<bool> setTurboOc;
    private readonly Action<bool> setFanBoost;
    private bool dark;
    private bool isBusy;
    private ModeState? state;
    private ModeStateError? error;
    private string? busyText;
    private bool startupEnabled;
    private double popupScale = AppSettings.DefaultPopupScale;

    public PopupViewModel(
        IReadOnlyList<ModeDefinition> modes,
        bool dark,
        Action<ModeDefinition> switchMode,
        Action<bool> setTurboOc,
        Action<bool> setFanBoost,
        Action refresh,
        Action openControlCenter,
        Action<bool> setStartup,
        Action exit,
        Action? openSettings = null,
        Action? openCustomEditor = null)
    {
        this.dark = dark;
        this.switchMode = switchMode;
        this.setTurboOc = setTurboOc;
        this.setFanBoost = setFanBoost;
        SwitchModeCommand = new RelayCommand(
            parameter =>
            {
                if (parameter is ModeItemViewModel item && !item.IsActive)
                {
                    this.switchMode(item.Mode);
                }
            },
            _ => !IsBusy);
        ToggleTurboOcCommand = new RelayCommand(_ => this.setTurboOc(!TurboOcOn), _ => TurboOcAvailable);
        ToggleFanBoostCommand = new RelayCommand(_ => this.setFanBoost(!FanBoostOn), _ => !IsBusy);
        RefreshCommand = new RelayCommand(_ => refresh(), _ => !IsBusy);
        OpenControlCenterCommand = new RelayCommand(_ => openControlCenter());
        ToggleStartupCommand = new RelayCommand(_ =>
        {
            setStartup(!StartupEnabled);
        });
        ExitCommand = new RelayCommand(_ => exit());
        OpenSettingsCommand = new RelayCommand(_ => openSettings?.Invoke());
        OpenCustomEditorCommand = new RelayCommand(_ => openCustomEditor?.Invoke(), _ => !IsBusy);
        ResetPopupScaleCommand = new RelayCommand(_ => PopupScale = AppSettings.DefaultPopupScale);
        SetModes(modes);
    }

    public ObservableCollection<ModeItemViewModel> StandardModes { get; } = [];

    public ObservableCollection<ModeItemViewModel> CustomModes { get; } = [];

    public RelayCommand SwitchModeCommand { get; }

    public RelayCommand ToggleTurboOcCommand { get; }

    public RelayCommand ToggleFanBoostCommand { get; }

    public RelayCommand RefreshCommand { get; }

    public RelayCommand OpenControlCenterCommand { get; }

    public RelayCommand ToggleStartupCommand { get; }

    public RelayCommand ExitCommand { get; }

    public RelayCommand OpenSettingsCommand { get; }

    public RelayCommand OpenCustomEditorCommand { get; }

    public RelayCommand ResetPopupScaleCommand { get; }

    public double MinPopupScale => AppSettings.MinPopupScale;

    public double MaxPopupScale => AppSettings.MaxPopupScale;

    /// <summary>Popup size, 0.8-1.3. Two-way bound to the settings slider.</summary>
    public double PopupScale
    {
        get => popupScale;
        set
        {
            if (Set(ref popupScale, AppSettings.ClampScale(value)))
            {
                Raise(nameof(PopupScalePercent));
            }
        }
    }

    public string PopupScalePercent => $"{Math.Round(PopupScale * 100)}%";

    public Brush SettingsAccent => ModePalette.Brush(ModePalette.Accent(ModeKind.Custom, dark));

    public bool HasCustomModes => CustomModes.Count > 0;

    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (Set(ref isBusy, value))
            {
                Raise(nameof(IsIdle));
                RaiseStateProperties();
                NotifyCommands();
            }
        }
    }

    public bool IsIdle => !IsBusy;

    public ModeItemViewModel? ActiveMode =>
        StandardModes.Concat(CustomModes).FirstOrDefault(item => item.IsActive);

    public string StatusText
    {
        get
        {
            if (busyText is not null)
            {
                return busyText;
            }

            if (ActiveMode is { } active)
            {
                return active.Kind == ModeKind.Custom
                    ? $"当前：{active.Subtitle} · {active.Title}"
                    : $"当前：{active.Title}";
            }

            return error?.UserMessage ?? (state is null ? "正在读取状态…" : "当前：未识别的模式");
        }
    }

    public Brush StatusBrush => error is not null && ActiveMode is null
        ? ModePalette.Brush(ModePalette.Warning(dark))
        : ModePalette.Brush(ModePalette.Accent(ActiveMode?.Kind ?? ModeKind.Unknown, dark));

    public bool TurboActive => state?.OperatingMode == 2;

    public bool TurboOcAvailable => TurboActive && !IsBusy;

    public bool TurboOcOn => TurboActive && state?.TurboGpuOcOffset == 150;

    public string TurboOcHint => !TurboActive ? "仅狂暴模式可用" : TurboOcOn ? "已开启" : "已关闭";

    public Brush TurboOcAccent => ModePalette.Brush(ModePalette.Accent(ModeKind.TurboExtreme, dark));

    public bool FanBoostOn => state?.FanBoostEnabled == 1;

    public string FanBoostHint => FanBoostOn ? "风扇全速运转中" : "风扇跟随当前模式";

    public Brush FanBoostAccent => ModePalette.Brush(ModePalette.Accent(ModeKind.Office, dark));

    public Brush OnAccent => ModePalette.Brush(ModePalette.OnAccent(dark));

    /// <summary>
    /// Header logo fill. Matches the tray icon: the deeper (light-theme) tone of
    /// the current mode color so the white mark stays readable, or the brand
    /// gradient when the mode is unknown.
    /// </summary>
    public Brush LogoFill => ActiveMode is { } active
        ? ModePalette.Brush(ModePalette.Accent(active.Kind, dark: false))
        : ModePalette.BrandGradient;

    public bool StartupEnabled
    {
        get => startupEnabled;
        set => Set(ref startupEnabled, value);
    }

    public void SetModes(IReadOnlyList<ModeDefinition> modes)
    {
        StandardModes.Clear();
        CustomModes.Clear();
        foreach (var mode in modes)
        {
            var item = new ModeItemViewModel(mode, dark);
            (item.Kind == ModeKind.Custom ? CustomModes : StandardModes).Add(item);
        }

        Raise(nameof(HasCustomModes));
        ApplyState();
    }

    public void UpdateState(ModeReadResult read)
    {
        state = read.State;
        error = read.Error;
        ApplyState();
    }

    public void BeginOperation(string text, ModeDefinition? target = null)
    {
        busyText = text;
        foreach (var item in StandardModes.Concat(CustomModes))
        {
            item.IsPending = target is not null && item.Mode == target;
        }

        IsBusy = true;
        Raise(nameof(StatusText));
    }

    public void EndOperation()
    {
        busyText = null;
        foreach (var item in StandardModes.Concat(CustomModes))
        {
            item.IsPending = false;
        }

        IsBusy = false;
        Raise(nameof(StatusText));
    }

    public void SetDark(bool value)
    {
        dark = value;
        foreach (var item in StandardModes.Concat(CustomModes))
        {
            item.SetDark(value);
        }

        RaiseStateProperties();
    }

    private void ApplyState()
    {
        foreach (var item in StandardModes.Concat(CustomModes))
        {
            item.IsActive = state is not null && item.Mode.Matches(state.Value);
        }

        RaiseStateProperties();
        NotifyCommands();
    }

    /// <summary>
    /// Always re-raise state so that toggles clicked by the user snap back to
    /// the real hardware state when an operation fails or is refused.
    /// </summary>
    private void RaiseStateProperties()
    {
        Raise(nameof(ActiveMode));
        Raise(nameof(StatusText));
        Raise(nameof(StatusBrush));
        Raise(nameof(TurboActive));
        Raise(nameof(TurboOcAvailable));
        Raise(nameof(TurboOcOn));
        Raise(nameof(TurboOcHint));
        Raise(nameof(TurboOcAccent));
        Raise(nameof(FanBoostOn));
        Raise(nameof(FanBoostHint));
        Raise(nameof(FanBoostAccent));
        Raise(nameof(OnAccent));
        Raise(nameof(LogoFill));
        Raise(nameof(SettingsAccent));
    }

    private void NotifyCommands()
    {
        SwitchModeCommand.NotifyCanExecuteChanged();
        ToggleTurboOcCommand.NotifyCanExecuteChanged();
        ToggleFanBoostCommand.NotifyCanExecuteChanged();
        RefreshCommand.NotifyCanExecuteChanged();
        OpenCustomEditorCommand.NotifyCanExecuteChanged();
    }
}
