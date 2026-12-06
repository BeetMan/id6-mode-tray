using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace ID6ModeTray;

internal partial class CustomProfileEditorWindow : Window
{
    public CustomProfileEditorWindow(CustomProfileEditorViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += (_, _) =>
        {
            ProfilePicker.Focus();
            viewModel.RefreshCommand.Execute(null);
        };
    }

    private void OnSliderDragCompleted(object sender, DragCompletedEventArgs e) => Commit(sender);

    // A click on the track moves the thumb without a drag; commit after WPF has applied the move.
    private void OnSliderMouseUp(object sender, MouseButtonEventArgs e) =>
        Dispatcher.BeginInvoke(() => Commit(sender));

    private void OnSliderKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End)
        {
            Commit(sender);
        }
    }

    private static void Commit(object sender)
    {
        switch (sender)
        {
            case Slider { DataContext: CustomFieldViewModel field }:
                field.Commit();
                break;
            case Slider { DataContext: FanPointViewModel point }:
                point.Curve.Commit();
                break;
        }
    }

    private void OnDone(object sender, RoutedEventArgs e) => Close();
}
