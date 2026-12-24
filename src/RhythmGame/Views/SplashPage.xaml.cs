using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace RhythmGame.Views;

public partial class SplashPage : UserControl
{
    private DateTime _lastFrame = DateTime.Now;
    private double _time;
    private bool _loopAttached;
    private bool _finished;

    public SplashPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _lastFrame = DateTime.Now;
        CompositionTarget.Rendering += OnRendering;
        _loopAttached = true;
        _ = RunAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_loopAttached)
        {
            CompositionTarget.Rendering -= OnRendering;
            _loopAttached = false;
        }
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        double dt = Math.Min((now - _lastFrame).TotalSeconds, 0.1);
        _lastFrame = now;
        _time += dt;

        // Пульсация логотипа
        double pulse = 1 + 0.04 * Math.Sin(_time * 3.2);
        TitleScale.ScaleX = pulse;
        TitleScale.ScaleY = pulse;
    }

    private async Task RunAsync()
    {
        // Анимированная полоса загрузки: заполнение растёт слева направо
        var barAnimation = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1600))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        LoadFillScale.BeginAnimation(ScaleTransform.ScaleXProperty, barAnimation);

        await Task.Delay(1900);
        if (_finished)
            return;
        _finished = true;

        HintText.Text = "готово!";

        // Исчезающая анимация и переход в меню
        var tcs = new TaskCompletionSource();
        var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(450));
        fadeOut.Completed += (_, _) => tcs.SetResult();
        Root.BeginAnimation(OpacityProperty, fadeOut);
        await tcs.Task;

        MainWindow.NavigateTo(new MenuPage());
    }
}
