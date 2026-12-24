using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RhythmGame.Services;

namespace RhythmGame.Views;

public partial class MenuPage : UserControl
{
    private DateTime _lastFrame = DateTime.Now;
    private double _time;
    private bool _loopAttached;

    public MenuPage()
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

        // Видеофон стартует с начала и зацикливается
        MenuVideo.Position = TimeSpan.Zero;
        MenuVideo.Play();

        // Фоновая музыка меню (продолжает играть и в выборе трека)
        MenuMusic.Play();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_loopAttached)
        {
            CompositionTarget.Rendering -= OnRendering;
            _loopAttached = false;
        }
        MenuVideo.Stop();
    }

    private void MenuVideo_Loop(object? sender, RoutedEventArgs e)
    {
        MenuVideo.Position = TimeSpan.Zero;
        MenuVideo.Play();
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        double dt = Math.Min((now - _lastFrame).TotalSeconds, 0.1);
        _lastFrame = now;
        _time += dt;

        // Пульсация заголовка и подзаголовка
        double pulse = 1 + 0.035 * Math.Sin(_time * 2.6);
        TitleScale.ScaleX = pulse;
        TitleScale.ScaleY = pulse;
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.NavigateTo(new SongSelectPage());
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.NavigateTo(new SettingsPage());
    }

    private void Records_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.NavigateTo(new RecordsPage());
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        System.Windows.Application.Current.Shutdown();
    }
}
