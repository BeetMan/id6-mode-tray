using System.Drawing;
using System.Windows.Forms;

namespace ID6ModeTray;

internal enum TaskbarEdge
{
    Bottom,
    Top,
    Left,
    Right
}

internal static class PopupPlacement
{
    /// <summary>Which screen edge the taskbar is on, from the gap between bounds and working area.</summary>
    internal static TaskbarEdge TaskbarEdgeOf(Rectangle monitorBounds, Rectangle workingArea)
    {
        if (workingArea.Top > monitorBounds.Top)
        {
            return TaskbarEdge.Top;
        }

        if (workingArea.Bottom < monitorBounds.Bottom)
        {
            return TaskbarEdge.Bottom;
        }

        if (workingArea.Left > monitorBounds.Left)
        {
            return TaskbarEdge.Left;
        }

        if (workingArea.Right < monitorBounds.Right)
        {
            return TaskbarEdge.Right;
        }

        return TaskbarEdge.Bottom;
    }

    internal static Point Calculate(
        Rectangle monitorBounds,
        Rectangle workingArea,
        Size popupSize,
        Point cursor,
        int margin = 8)
    {
        int x;
        int y;
        if (workingArea.Top > monitorBounds.Top)
        {
            x = cursor.X - popupSize.Width + margin * 3;
            y = workingArea.Top + margin;
        }
        else if (workingArea.Bottom < monitorBounds.Bottom)
        {
            x = cursor.X - popupSize.Width + margin * 3;
            y = workingArea.Bottom - popupSize.Height - margin;
        }
        else if (workingArea.Left > monitorBounds.Left)
        {
            x = workingArea.Left + margin;
            y = cursor.Y - popupSize.Height + margin * 3;
        }
        else if (workingArea.Right < monitorBounds.Right)
        {
            x = workingArea.Right - popupSize.Width - margin;
            y = cursor.Y - popupSize.Height + margin * 3;
        }
        else
        {
            x = cursor.X - popupSize.Width + margin * 3;
            y = workingArea.Bottom - popupSize.Height - margin;
        }

        return Clamp(workingArea, popupSize, x, y, margin);
    }

    internal static Point BottomRight(Rectangle workingArea, Size size, int margin = 18) =>
        Clamp(
            workingArea,
            size,
            workingArea.Right - size.Width - margin,
            workingArea.Bottom - size.Height - margin,
            margin);

    /// <summary>
    /// Bottom-right placement for a toast that must not cover <paramref name="avoid"/>
    /// (the open popup). Falls back to the left of it, then above it.
    /// </summary>
    internal static Point ToastPosition(Rectangle workingArea, Size size, Rectangle? avoid, int margin = 18)
    {
        var preferred = BottomRight(workingArea, size, margin);
        if (avoid is not { } blocked ||
            !new Rectangle(preferred, size).IntersectsWith(Rectangle.Inflate(blocked, margin / 2, margin / 2)))
        {
            return preferred;
        }

        var gap = Math.Max(1, margin / 2);
        var left = new Point(blocked.Left - size.Width - gap, blocked.Bottom - size.Height);
        if (left.X >= workingArea.Left + gap)
        {
            return Clamp(workingArea, size, left.X, left.Y, gap);
        }

        var above = new Point(blocked.Right - size.Width, blocked.Top - size.Height - gap);
        if (above.Y >= workingArea.Top + gap)
        {
            return Clamp(workingArea, size, above.X, above.Y, gap);
        }

        return preferred;
    }

    internal static int FitHeight(int desiredHeight, int workingAreaHeight, int margin) =>
        Math.Max(1, Math.Min(desiredHeight, workingAreaHeight - margin));

    internal static int FitWidth(int desiredWidth, int workingAreaWidth, int margin) =>
        Math.Max(1, Math.Min(desiredWidth, workingAreaWidth - margin));

    private static Point Clamp(
        Rectangle workingArea,
        Size size,
        int x,
        int y,
        int margin)
    {
        margin = EffectiveMargin(workingArea, size, margin);
        var minimumX = workingArea.Left + margin;
        var minimumY = workingArea.Top + margin;
        var maximumX = workingArea.Right - size.Width - margin;
        var maximumY = workingArea.Bottom - size.Height - margin;
        return new Point(
            ClampValue(x, minimumX, maximumX),
            ClampValue(y, minimumY, maximumY));
    }

    private static int EffectiveMargin(Rectangle workingArea, Size size, int margin)
    {
        var horizontal = Math.Max(0, (workingArea.Width - size.Width) / 2);
        var vertical = Math.Max(0, (workingArea.Height - size.Height) / 2);
        return Math.Min(margin, Math.Min(horizontal, vertical));
    }

    private static int ClampValue(int value, int minimum, int maximum) =>
        maximum < minimum ? minimum : Math.Max(minimum, Math.Min(value, maximum));
}
