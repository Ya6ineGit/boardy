using System.Windows;
using System.Windows.Threading;

namespace Boardy;

public partial class App : Application
{
    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                System.Diagnostics.Debug.WriteLine($"Unhandled domain exception: {ex}");
        };
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"Boardy encountered an unexpected error:\n\n{e.Exception.Message}\n\nYour current board remains open.",
            "Boardy Studio",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
        e.Handled = true;
    }
}
