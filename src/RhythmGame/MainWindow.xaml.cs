using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using RhythmGame.Views;

namespace RhythmGame;

public partial class MainWindow : Window
{
    private bool _transitionRunning;

    public MainWindow()
    {
        InitializeComponent();
        Navigate(new SplashPage());
    }

    public void Navigate(UserControl page)
    {
        // Если переход уже идёт или страницы ещё нет — переключаемся сразу
        if (_transitionRunning || PageHost.Content is not UserControl)
        {
            PageHost.BeginAnimation(OpacityProperty, null);
            PageHost.Opacity = 1;
            PageHost.Content = page;
            PageHost.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
            return;
        }

        _transitionRunning = true;
        var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180));
        fadeOut.Completed += (_, _) =>
        {
            PageHost.BeginAnimation(OpacityProperty, null);
            PageHost.Opacity = 0;
            PageHost.Content = page;
            PageHost.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
            _transitionRunning = false;
        };
        PageHost.BeginAnimation(OpacityProperty, fadeOut);
    }

    public static void NavigateTo(UserControl page)
    {
        if (System.Windows.Application.Current.MainWindow is MainWindow window)
            window.Navigate(page);
    }
}
