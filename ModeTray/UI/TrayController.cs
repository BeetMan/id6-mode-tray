using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ID6ModeTray;

/// <summary>
/// Owns the tray icon, the WPF popup and toast, the state refresh timer and
/// the hardware operations started from the UI.
/// </summary>
internal sealed class TrayController : IDisposable
{
    private readonly Application application;
    private readonly ModeCatalog modeCatalog;
    private readonly ThemeService theme;
    private readonly Forms.NotifyIcon notifyIcon;
    private readonly PopupViewModel viewModel;
    private readonly ModePopupWindow popup;
    private readonly ToastWindow toast;
    private readonly DispatcherTimer refreshTimer;
    private readonly DispatcherTimer saveSettingsTimer;
    private readonly AppSettings settings;
    private SettingsWindow? settingsWindow;
    private CustomProfileEditorWindow? editorWindow;
    private CustomProfileEditorViewModel? editorViewModel;
    private System.Drawing.Icon? currentIcon;
    private ModeKind? currentIconKind;
    private ModeStateError? lastStateError;
    private bool operationInProgress;
    private bool disposed;

    public TrayController(Application application)
    {
        this.application = application;
        modeCatalog = new ModeCatalog();
        theme = new ThemeService();
        settings = AppSettings.Load();
        viewModel = new PopupViewModel(
            modeCatalog.Modes,
            theme.AppsDark,
            SwitchMode,
            SetTurboOc,
            SetFanBoost,
            Refresh,
            OpenControlCenter,
            SetStartup,
            Exit,
            OpenSettings,
            OpenCustomEditor)
        {
            StartupEnabled = SafeStartupEnabled(),
            PopupScale = settings.PopupScale
        };
        popup = new ModePopupWindow(viewModel);
        popup.ApplyScale(viewModel.PopupScale);
        popup.IsVisibleChanged += (_, _) =>
        {
            if (!popup.IsVisible)
            {
                settingsWindow?.Close();
            }
        };

        // Debounce writes while the size slider is being dragged.
        saveSettingsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        saveSettingsTimer.Tick += (_, _) => SaveSettings();
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(PopupViewModel.PopupScale))
            {
                popup.ApplyScale(viewModel.PopupScale);
                saveSettingsTimer.Stop();
                saveSettingsTimer.Start();
            }
        };
        toast = new ToastWindow();
        theme.Changed += (_, _) => application.Dispatcher.BeginInvoke(() =>
        {
            viewModel.SetDark(theme.AppsDark);
            editorViewModel?.SetDark(theme.AppsDark);
            UpdateTrayIcon(force: true);
        });

        notifyIcon = new Forms.NotifyIcon
        {
            Text = "ID6 Mode Tray",
            Visible = true
        };
        UpdateTrayIcon(force: true);
        notifyIcon.MouseClick += (_, args) =>
        {
            if (args.Button is Forms.MouseButtons.Left or Forms.MouseButtons.Right)
            {
                TogglePopup();
            }
        };

        refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
        refreshTimer.Tick += (_, _) => RefreshState();
        refreshTimer.Start();
        RefreshState();
        DiagnosticLog.Write("Tray controller initialized (WPF).");
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        refreshTimer.Stop();
        SaveSettings();
        settingsWindow?.Close();
        editorWindow?.Close();
        theme.Dispose();
        notifyIcon.Visible = false;
        notifyIcon.Dispose();
        currentIcon?.Dispose();
        popup.CloseForExit();
        toast.Close();
    }

    private void TogglePopup()
    {
        if (popup.IsVisible)
        {
            popup.Hide();
            return;
        }

        if (popup.WasJustHidden(TimeSpan.FromMilliseconds(400)))
        {
            return;
        }

        Refresh();
        viewModel.StartupEnabled = SafeStartupEnabled();
        popup.ShowNearTray();
    }

    private void OpenSettings()
    {
        if (settingsWindow is not null)
        {
            settingsWindow.Activate();
            return;
        }

        viewModel.StartupEnabled = SafeStartupEnabled();
        popup.KeepOpen = true;
        var window = new SettingsWindow(viewModel) { Owner = popup, Left = -32000, Top = -32000 };
        window.Closed += (_, _) =>
        {
            settingsWindow = null;
            popup.KeepOpen = false;
            SaveSettings();
            if (popup.IsVisible)
            {
                popup.Activate();
            }
        };
        settingsWindow = window;
        window.Show();
        window.UpdateLayout();
        WindowPlacement.PlaceAvoiding(window, popup);
        window.Activate();
    }

    private void OpenCustomEditor()
    {
        popup.Hide();
        if (editorWindow is not null)
        {
            editorWindow.WindowState = WindowState.Normal;
            editorWindow.Activate();
            return;
        }

        var active = viewModel.ActiveMode is { Kind: ModeKind.Custom } custom ? custom.Mode.ProfileIndex : (int?)null;
        CustomProfileEditorWindow? window = null;
        var editorModel = new CustomProfileEditorViewModel(
            CustomProfileEditor.CreateDefault(),
            modeCatalog.Modes,
            active,
            theme.AppsDark,
            request => window is not null && ConfirmDialog.Ask(window, request, theme.AppsDark),
            RefreshState);
        // Off-screen until laid out, then placed: the last position if there is one, otherwise
        // bottom-right of the current screen near the tray (like the settings window).
        window = new CustomProfileEditorWindow(editorModel) { Left = -32000, Top = -32000 };
        var placed = false;
        window.SizeChanged += (_, _) =>
        {
            if (placed && window.WindowState == WindowState.Normal)
            {
                WindowPlacement.EnsureVisible(window);
            }
        };
        window.Closing += (_, _) =>
        {
            var bounds = window.WindowState == WindowState.Normal
                ? new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight)
                : window.RestoreBounds;
            settings.EditorLeft = bounds.Left;
            settings.EditorTop = bounds.Top;
            settings.Save();
        };
        window.Closed += (_, _) =>
        {
            editorWindow = null;
            editorViewModel = null;
            RefreshState();
        };
        editorWindow = window;
        editorViewModel = editorModel;
        DiagnosticLog.Write("Custom profile editor opened.");
        window.Show();
        window.UpdateLayout();
        if (settings.EditorLeft is { } left && settings.EditorTop is { } top &&
            double.IsFinite(left) && double.IsFinite(top))
        {
            window.Left = left;
            window.Top = top;
            WindowPlacement.EnsureVisible(window);
        }
        else
        {
            WindowPlacement.PlaceAvoiding(window, null);
        }

        placed = true;
        window.Activate();
    }

    private void SaveSettings()
    {
        saveSettingsTimer.Stop();
        if (Math.Abs(settings.PopupScale - viewModel.PopupScale) < 0.001)
        {
            return;
        }

        settings.PopupScale = viewModel.PopupScale;
        if (settings.Save())
        {
            DiagnosticLog.Write($"Popup scale saved: {viewModel.PopupScalePercent}");
        }
    }

    private void Refresh()
    {
        if (modeCatalog.Refresh())
        {
            viewModel.SetModes(modeCatalog.Modes);
        }

        RefreshState();
    }

    private void SwitchMode(ModeDefinition mode) =>
        _ = RunOperationAsync(
            () => ModeSwitcher.Switch(mode),
            $"正在切换到 {mode.Label}…",
            mode,
            "模式已切换",
            mode.Label,
            "切换失败");

    private void SetTurboOc(bool enabled) =>
        _ = RunOperationAsync(
            () => ModeSwitcher.SetTurboOc(enabled),
            enabled ? "正在开启 GPU 超频…" : "正在关闭 GPU 超频…",
            null,
            enabled ? "GPU 超频已开启" : "GPU 超频已关闭",
            enabled ? "核心频率偏移 +150 MHz" : "核心频率偏移已恢复为 0",
            "GPU 超频切换失败");

    private void SetFanBoost(bool enabled) =>
        _ = RunOperationAsync(
            () => ModeSwitcher.SetFanBoost(enabled),
            enabled ? "正在开启一键强冷…" : "正在关闭一键强冷…",
            null,
            enabled ? "一键强冷已开启" : "一键强冷已关闭",
            enabled ? "风扇已进入强冷状态" : "风扇已恢复当前模式控制",
            "一键强冷切换失败");

    private async Task RunOperationAsync(
        Action operation,
        string busyText,
        ModeDefinition? target,
        string successTitle,
        string successMessage,
        string failureTitle)
    {
        if (operationInProgress)
        {
            return;
        }

        operationInProgress = true;
        viewModel.BeginOperation(busyText, target);
        try
        {
            await Task.Run(operation);
            DiagnosticLog.Write($"Tray operation succeeded: {successTitle} - {successMessage}");
            viewModel.EndOperation();
            RefreshState();
            var accent = ModePalette.Accent(viewModel.ActiveMode?.Kind ?? ModeKind.Unknown, theme.AppsDark);
            toast.ShowMessage(successTitle, successMessage, false, accent, popup);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Tray operation failed: {failureTitle} - {ex}");
            viewModel.EndOperation();
            RefreshState();
            toast.ShowMessage(failureTitle, ex.Message, true, ModePalette.Critical(theme.AppsDark), popup);
        }
        finally
        {
            operationInProgress = false;
        }
    }

    private void RefreshState()
    {
        var read = ModeState.Read();
        viewModel.UpdateState(read);
        if (!Equals(lastStateError, read.Error))
        {
            if (read.Error is not null)
            {
                DiagnosticLog.Write($"Mode state read failed ({read.Error.Kind}): {read.Error.Detail}");
            }
            else if (lastStateError is not null)
            {
                DiagnosticLog.Write("Mode state recovered.");
            }

            lastStateError = read.Error;
        }

        UpdateTrayIcon(force: false);
    }

    private void UpdateTrayIcon(bool force)
    {
        var active = viewModel.ActiveMode;
        var kind = active?.Kind ?? ModeKind.Unknown;
        var text = active is null ? "ID6 Mode Tray" : $"ID6 - {active.Mode.Label}";
        notifyIcon.Text = text.Length > 63 ? text[..63] : text;
        if (!force && kind == currentIconKind)
        {
            return;
        }

        // The tray icon always uses the deeper light-theme tones so the white mark stays readable.
        System.Drawing.Color? fill = kind == ModeKind.Unknown
            ? null
            : ToDrawing(ModePalette.Accent(kind, dark: false));
        var previous = currentIcon;
        currentIcon = IconFactory.CreateTrayIcon(fill);
        notifyIcon.Icon = currentIcon;
        currentIconKind = kind;
        previous?.Dispose();
    }

    private static System.Drawing.Color ToDrawing(System.Windows.Media.Color color) =>
        System.Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);

    private void SetStartup(bool enabled)
    {
        try
        {
            StartupManager.IsEnabled = enabled;
            DiagnosticLog.Write($"Startup registration set to {enabled}.");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Startup registration failed: {ex}");
            toast.ShowMessage("无法修改开机自启动", ex.Message, true, ModePalette.Critical(theme.AppsDark), popup);
        }

        viewModel.StartupEnabled = SafeStartupEnabled();
    }

    private static bool SafeStartupEnabled()
    {
        try
        {
            return StartupManager.IsEnabled;
        }
        catch
        {
            return false;
        }
    }

    private void OpenControlCenter()
    {
        popup.Hide();
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = @"shell:AppsFolder\CCU.WinUI_wrbgcf7aesyd8!App",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Open Control Center failed: {ex}");
            toast.ShowMessage("无法打开智控中心", "请确认应用已正确安装。", true, ModePalette.Critical(theme.AppsDark));
        }
    }

    private void Exit()
    {
        DiagnosticLog.Write("Tray exit requested.");
        Dispose();
        application.Shutdown();
    }
}
