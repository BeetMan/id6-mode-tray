using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace ID6ModeTray;

internal partial class ModePopupWindow : Window
{
    private const int MarginPixels = 8;
    private const double BaseWidth = 372;
    private const double OffScreen = -16000;
    private bool entering;
    private bool allowClose;
    private System.Drawing.Point? anchor;

    public ModePopupWindow(PopupViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;
        Deactivated += (_, _) => HideIfIdleMenu();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                LastHiddenAt = DateTime.UtcNow;
            }
        };
        SizeChanged += (_, _) =>
        {
            // During the entrance the slide owns Left/Top; it re-docks when it settles.
            if (IsVisible && !entering)
            {
                RepositionNearCursor();
            }
        };
    }

    public PopupViewModel ViewModel { get; }

    public DateTime LastHiddenAt { get; private set; } = DateTime.MinValue;

    /// <summary>While the settings window is open the popup stays visible for live size preview.</summary>
    public bool KeepOpen { get; set; }

    /// <summary>Scales the whole panel (popup size setting) and keeps it docked near the tray.</summary>
    public void ApplyScale(double scale)
    {
        RootScale.ScaleX = scale;
        RootScale.ScaleY = scale;
        Width = Math.Round(BaseWidth * scale);
        if (IsVisible)
        {
            UpdateLayout();
            RepositionNearCursor();
        }
    }

    /// <summary>
    /// Clicking the tray icon while the popup is open first deactivates (and
    /// hides) the popup, then delivers the click. Treat that click as "close",
    /// not as a request to open the popup again.
    /// </summary>
    public bool WasJustHidden(TimeSpan window) => DateTime.UtcNow - LastHiddenAt < window;

    public void ShowNearTray()
    {
        var cursor = Forms.Cursor.Position;
        var screen = Forms.Screen.FromPoint(cursor);
        anchor = cursor;
        var animate = PopupAnimation.Enabled;
        if (animate || !IsLoaded)
        {
            // Show off-screen first. A hidden layered window keeps its last frame at full
            // opacity, and Windows may present that stale frame for an instant on Show;
            // off-screen it cannot flash. The first show also needs a DPI and size first.
            Left = OffScreen;
            Top = OffScreen;
        }

        if (animate)
        {
            Opacity = 0;
        }

        Show();
        var scale = DeviceScale();
        MaxHeight = Math.Max(200, screen.WorkingArea.Height / scale.Y - 2 * MarginPixels / scale.Y - 16);
        UpdateLayout();
        Activate();
        if (animate)
        {
            var (left, top) = DockedPosition();
            entering = true;
            PopupAnimation.PlayEntrance(
                this,
                PopupPlacement.TaskbarEdgeOf(screen.Bounds, screen.WorkingArea),
                left,
                top,
                () =>
                {
                    entering = false;
                    RepositionNearCursor();
                });
        }
        else
        {
            RepositionNearCursor();
            Opacity = 1;
        }

        FocusActiveMode();
    }

    public void CloseForExit()
    {
        allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!allowClose)
        {
            e.Cancel = true;
            Hide();
        }

        base.OnClosing(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
        }
    }

    private void RepositionNearCursor()
    {
        var (left, top) = DockedPosition();
        Left = left;
        Top = top;
    }

    /// <summary>Resting position next to the tray for the current size, in DIPs.</summary>
    private (double Left, double Top) DockedPosition()
    {
        // Anchor to where the tray was clicked, not the live cursor, so live resizing
        // from the settings window does not chase the mouse.
        var cursor = anchor ?? Forms.Cursor.Position;
        var screen = Forms.Screen.FromPoint(cursor);
        var scale = DeviceScale();
        var pixelSize = new System.Drawing.Size(
            (int)Math.Ceiling(ActualWidth * scale.X),
            (int)Math.Ceiling(ActualHeight * scale.Y));
        var location = PopupPlacement.Calculate(
            screen.Bounds,
            screen.WorkingArea,
            pixelSize,
            cursor,
            (int)Math.Round(MarginPixels * scale.X));
        return (location.X / scale.X, location.Y / scale.Y);
    }

    private (double X, double Y) DeviceScale()
    {
        var source = PresentationSource.FromVisual(this);
        var matrix = source?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        return (matrix.M11 <= 0 ? 1 : matrix.M11, matrix.M22 <= 0 ? 1 : matrix.M22);
    }

    private void FocusActiveMode()
    {
        Dispatcher.BeginInvoke(() =>
        {
            var target = FindModeButtons(this).FirstOrDefault(button => button.DataContext is ModeItemViewModel { IsActive: true })
                ?? FindModeButtons(this).FirstOrDefault();
            if (target is not null && target.IsEnabled)
            {
                target.Focus();
                Keyboard.Focus(target);
            }
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    private static IEnumerable<Button> FindModeButtons(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Button { DataContext: ModeItemViewModel } button)
            {
                yield return button;
            }

            foreach (var nested in FindModeButtons(child))
            {
                yield return nested;
            }
        }
    }

    private void HideIfIdleMenu()
    {
        if (KeepOpen)
        {
            return;
        }

        Hide();
    }
}
