using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ID6ModeTray;

internal partial class ToastWindow : Window
{
    private readonly DispatcherTimer hideTimer = new() { Interval = TimeSpan.FromMilliseconds(2600) };

    public ToastWindow()
    {
        InitializeComponent();
        hideTimer.Tick += (_, _) =>
        {
            hideTimer.Stop();
            Hide();
        };
    }

    public void ShowMessage(string title, string message, bool isError, Color accent)
    {
        TitleText.Text = title;
        MessageText.Text = message;
        IconGlyph.Text = isError ? "" : "";
        var brush = ModePalette.Brush(accent);
        IconGlyph.Foreground = brush;
        IconBack.Fill = brush;
        hideTimer.Stop();
        hideTimer.Interval = TimeSpan.FromMilliseconds(isError ? 5000 : 2600);

        if (!IsLoaded)
        {
            Left = -32000;
            Top = -32000;
        }

        Show();
        UpdateLayout();
        PlaceBottomRight();
        hideTimer.Start();
    }

    private void PlaceBottomRight()
    {
        var screen = Forms.Screen.FromPoint(Forms.Cursor.Position);
        var matrix = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        var scaleX = matrix.M11 <= 0 ? 1 : matrix.M11;
        var scaleY = matrix.M22 <= 0 ? 1 : matrix.M22;
        var location = PopupPlacement.BottomRight(
            screen.WorkingArea,
            new System.Drawing.Size((int)Math.Ceiling(ActualWidth * scaleX), (int)Math.Ceiling(ActualHeight * scaleY)),
            (int)Math.Round(18 * scaleX));
        Left = location.X / scaleX;
        Top = location.Y / scaleY;
    }
}
