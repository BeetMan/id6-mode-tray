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

    public static (double X, double Y) DeviceScale(Visual visual)
    {
        var matrix = PresentationSource.FromVisual(visual)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        return (matrix.M11 <= 0 ? 1 : matrix.M11, matrix.M22 <= 0 ? 1 : matrix.M22);
    }
}
