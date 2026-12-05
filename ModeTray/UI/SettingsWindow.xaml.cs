using System.Windows;

namespace ID6ModeTray;

internal partial class SettingsWindow : Window
{
    public SettingsWindow(PopupViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += (_, _) => ScaleSlider.Focus();
    }

    private void OnDone(object sender, RoutedEventArgs e) => Close();
}
