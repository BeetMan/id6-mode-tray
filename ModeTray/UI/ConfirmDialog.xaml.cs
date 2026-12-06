using System.Windows;

namespace ID6ModeTray;

/// <summary>A confirmation the editor asks before an action with side effects.</summary>
internal sealed record ConfirmRequest(string Title, string Message, string PrimaryText);

/// <summary>
/// Fluent-styled replacement for <see cref="MessageBox"/>, which keeps the classic Win32 look.
/// Cancel is the default button, so Enter or Esc never confirms a risky action by accident.
/// </summary>
internal partial class ConfirmDialog : Window
{
    public ConfirmDialog(ConfirmRequest request, bool dark)
    {
        InitializeComponent();
        Title = "ID6 Mode Tray";
        TitleText.Text = request.Title;
        MessageText.Text = request.Message;
        PrimaryButton.Content = request.PrimaryText;
        IconGlyph.Foreground = ModePalette.Brush(ModePalette.Warning(dark));
        Loaded += (_, _) => CancelButton.Focus();
    }

    public static bool Ask(Window owner, ConfirmRequest request, bool dark)
    {
        var dialog = new ConfirmDialog(request, dark) { Owner = owner };
        return dialog.ShowDialog() == true;
    }

    private void OnPrimary(object sender, RoutedEventArgs e) => DialogResult = true;
}
