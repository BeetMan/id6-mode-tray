using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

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

    /// <param name="avoid">A window the toast must not cover, such as the open popup.</param>
    public void ShowMessage(string title, string message, bool isError, Color accent, Window? avoid = null)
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
        WindowPlacement.PlaceAvoiding(this, avoid);
        hideTimer.Start();
    }
}
