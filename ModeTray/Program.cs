namespace ID6ModeTray;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            DiagnosticLog.Write($"Unhandled process exception: {eventArgs.ExceptionObject}");

        if (args.Length > 0)
        {
            Environment.ExitCode = CommandLineInterface.Run(args, CliOutput.WriteLine);
            return;
        }

        using var mutex = new Mutex(true, @"Local\ID6ModeTray", out var createdNew);
        if (!createdNew)
        {
            DiagnosticLog.Write("Tray startup skipped because another instance owns the mutex.");
            System.Windows.MessageBox.Show("模式切换器已经在运行。", "ID6 Mode Tray");
            return;
        }

        try
        {
            DiagnosticLog.Write($"Tray startup begin: {Environment.ProcessPath}");
            var application = UiBootstrap.CreateApplication();
            application.DispatcherUnhandledException += (_, eventArgs) =>
            {
                DiagnosticLog.Write($"Unhandled UI exception: {eventArgs.Exception}");
                eventArgs.Handled = true;
            };
            using var controller = new TrayController(application);
            application.Run();
            DiagnosticLog.Write("Tray message loop exited normally.");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Tray startup failed: {ex}");
            System.Windows.MessageBox.Show(
                $"托盘程序启动失败。\n\n{ex.Message}\n\n详细信息已写入 ID6ModeTray.log。",
                "ID6 Mode Tray",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
    }
}
