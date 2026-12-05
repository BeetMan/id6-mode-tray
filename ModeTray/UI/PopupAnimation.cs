using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ID6ModeTray;

/// <summary>
/// Windows 11 flyout-style entrance: the panel fades in while sliding a short
/// distance away from the taskbar, with a decelerating curve.
/// </summary>
/// <remarks>
/// The popup is a transparent (layered) window, which WPF renders in software.
/// Animating anything inside it forces a full re-render every frame and
/// stutters on high-DPI screens. Instead this moves the window itself and
/// changes its opacity, neither of which re-renders the content. The
/// animation only starts after the panel has rendered once while invisible,
/// so the first visible frame is already complete.
/// </remarks>
internal static class PopupAnimation
{
    internal const double SlideDistance = 16;
    internal static readonly TimeSpan SlideDuration = TimeSpan.FromMilliseconds(220);
    internal static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(140);

    /// <summary>Off when the user turned off "Animation effects" in Windows settings.</summary>
    public static bool Enabled
    {
        get
        {
            try
            {
                return SystemParameters.ClientAreaAnimation && SystemParameters.MenuAnimation;
            }
            catch
            {
                return true;
            }
        }
    }

    public static bool IsRunning(Window window) => window.HasAnimatedProperties;

    /// <summary>Start offset for the slide: from the taskbar side towards the panel's resting place.</summary>
    internal static Vector StartOffset(TaskbarEdge edge) => edge switch
    {
        TaskbarEdge.Top => new Vector(0, -SlideDistance),
        TaskbarEdge.Left => new Vector(-SlideDistance, 0),
        TaskbarEdge.Right => new Vector(SlideDistance, 0),
        _ => new Vector(0, SlideDistance)
    };

    /// <summary>Frames to render invisibly before the entrance becomes visible.</summary>
    internal const int WarmUpFrames = 2;

    /// <summary>
    /// Plays the entrance for a window that is shown at Opacity 0 (typically
    /// off-screen). After it has rendered invisibly for a couple of frames the
    /// window jumps to the slide start and moves to (finalLeft, finalTop).
    /// <paramref name="completed"/> runs when it settles.
    /// </summary>
    public static void PlayEntrance(Window window, TaskbarEdge edge, double finalLeft, double finalTop, Action? completed = null)
    {
        var offset = StartOffset(edge);
        var easing = new QuinticEase { EasingMode = EasingMode.EaseOut };

        void Start()
        {
            window.Left = finalLeft + offset.X;
            window.Top = finalTop + offset.Y;
            var slideLeft = new DoubleAnimation(finalLeft + offset.X, finalLeft, SlideDuration) { EasingFunction = easing };
            var slideTop = new DoubleAnimation(finalTop + offset.Y, finalTop, SlideDuration) { EasingFunction = easing };
            var fade = new DoubleAnimation(0, 1, FadeDuration);
            slideTop.Completed += (_, _) =>
            {
                // Release the animated values so Left/Top/Opacity can be set normally again.
                window.BeginAnimation(Window.LeftProperty, null);
                window.BeginAnimation(Window.TopProperty, null);
                window.BeginAnimation(UIElement.OpacityProperty, null);
                window.Left = finalLeft;
                window.Top = finalTop;
                window.Opacity = 1;
                completed?.Invoke();
            };

            // Top always runs (from == to for side taskbars) because it carries the completion hook.
            if (offset.X != 0)
            {
                window.BeginAnimation(Window.LeftProperty, slideLeft);
            }

            window.BeginAnimation(Window.TopProperty, slideTop);
            window.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        // Let the invisible window render a couple of frames so its surface is fully
        // transparent and complete before it moves on-screen.
        var framesLeft = WarmUpFrames;
        EventHandler? onRendering = null;
        onRendering = (_, _) =>
        {
            if (--framesLeft > 0)
            {
                return;
            }

            CompositionTarget.Rendering -= onRendering;
            Start();
        };
        CompositionTarget.Rendering += onRendering;
    }
}
