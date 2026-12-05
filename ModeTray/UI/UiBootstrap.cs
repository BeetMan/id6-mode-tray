using System.Windows;

namespace ID6ModeTray;

internal static class UiBootstrap
{
    private static readonly Uri ControlsUri =
        new("pack://application:,,,/ID6ModeTray;component/UI/Theme/Controls.xaml", UriKind.Absolute);

    /// <summary>
    /// Creates the WPF application with the Fluent theme following the system
    /// light/dark setting, plus the app's component styles.
    /// </summary>
    public static Application CreateApplication()
    {
        var application = Application.Current ?? new Application();
        application.ShutdownMode = ShutdownMode.OnExplicitShutdown;
#pragma warning disable WPF0001 // ThemeMode is still marked experimental in .NET 10.
        application.ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
        if (!application.Resources.MergedDictionaries.Any(dictionary => dictionary.Source == ControlsUri))
        {
            application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = ControlsUri });
        }

        return application;
    }
}
