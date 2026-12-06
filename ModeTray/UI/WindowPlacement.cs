using System.Windows;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace ID6ModeTray;

internal static class WindowPlacement
{
    /// <summary>
    /// Places a shown window in the bottom-right of the cursor's screen,
    /// moving it beside (or above) <paramref name="avoid"/> when they would overlap.
    /// </summary>
    public static void PlaceAvoiding(Window window, Window? avoid, int marginDip = 18)
    {
        var screen = Forms.Screen.FromPoint(Forms.Cursor.Position);
        var (scaleX, scaleY) = DeviceScale(window);
        System.Drawing.Rectangle? blocked = avoid is { IsVisible: true }
            ? new System.Drawing.Rectangle(
                (int)Math.Round(avoid.Left * scaleX),
                (int)Math.Round(avoid.Top * scaleY),
                (int)Math.Ceiling(avoid.ActualWidth * scaleX),
                (int)Math.Ceiling(avoid.ActualHeight * scaleY))
            : null;
        var location = PopupPlacement.ToastPosition(
            screen.WorkingArea,
            new System.Drawing.Size(
                (int)Math.Ceiling(window.ActualWidth * scaleX),
                (int)Math.Ceiling(window.ActualHeight * scaleY)),
            blocked,
            (int)Math.Round(marginDip * scaleX));
        window.Left = location.X / scaleX;
        window.Top = location.Y / scaleY;
    }

    /// <summary>
    /// Moves a shown window fully inside the working area of the screen it overlaps (or the
    /// cursor's screen when it overlaps none), e.g. after restoring a saved position or growing.
    /// </summary>
    public static void EnsureVisible(Window window, int marginDip = 8)
    {
        var (scaleX, scaleY) = DeviceScale(window);
        var bounds = new System.Drawing.Rectangle(
            (int)Math.Round(window.Left * scaleX),
            (int)Math.Round(window.Top * scaleY),
            (int)Math.Ceiling(window.ActualWidth * scaleX),
            (int)Math.Ceiling(window.ActualHeight * scaleY));
        var screen = Forms.Screen.AllScreens.FirstOrDefault(candidate => candidate.WorkingArea.IntersectsWith(bounds))
                     ?? Forms.Screen.FromPoint(Forms.Cursor.Position);
        var area = screen.WorkingArea;
        var margin = (int)Math.Round(marginDip * scaleX);
        var x = Math.Clamp(bounds.X, area.Left + margin, Math.Max(area.Left + margin, area.Right - bounds.Width - margin));
        var y = Math.Clamp(bounds.Y, area.Top + margin, Math.Max(area.Top + margin, area.Bottom - bounds.Height - margin));
        window.Left = x / scaleX;
        window.Top = y / scaleY;
    }

    public static (double X, double Y) DeviceScale(Visual visual)
    {
        var matrix = PresentationSource.FromVisual(visual)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        return (matrix.M11 <= 0 ? 1 : matrix.M11, matrix.M22 <= 0 ? 1 : matrix.M22);
    }
}
