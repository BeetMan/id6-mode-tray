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
    private bool allowClose;

    public ModePopupWindow(PopupViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;
        Deactivated += (_, _) => HideIfIdleMenu();
        SizeChanged += (_, _) =>
        {
            if (IsVisible)
            {
                RepositionNearCursor();
            }
        };
    }

    public PopupViewModel ViewModel { get; }

    public void ShowNearTray()
    {
        var cursor = Forms.Cursor.Position;
        var screen = Forms.Screen.FromPoint(cursor);
        if (!IsLoaded)
        {
            // First show: place off-screen so the window gets a DPI and a size before positioning.
            Left = -32000;
            Top = -32000;
        }

        Show();
        var scale = DeviceScale();
        MaxHeight = Math.Max(200, screen.WorkingArea.Height / scale.Y - 2 * MarginPixels / scale.Y - 16);
        UpdateLayout();
        RepositionNearCursor();
        Activate();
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
        var cursor = Forms.Cursor.Position;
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
        Left = location.X / scale.X;
        Top = location.Y / scale.Y;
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
        if (SettingsButton.ContextMenu?.IsOpen == true)
        {
            return;
        }

        Hide();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        var menu = SettingsButton.ContextMenu!;
        menu.DataContext = DataContext;
        menu.PlacementTarget = SettingsButton;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
        menu.IsOpen = true;
    }
}
