using System.Windows;
using System.Windows.Input;

namespace Boardy.Views;

public partial class FullscreenVideoWindow : Window
{
    public FullscreenVideoWindow(string videoPath)
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Player.Source = new Uri(videoPath, UriKind.Absolute);
            Player.Play();
        };
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        else if (e.Key == Key.Space) Player.Pause();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
