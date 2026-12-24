using System.Windows;
using System.Windows.Controls;
using RhythmGame.Services;
using RhythmGame.Storage;

namespace RhythmGame.Views;

public partial class SettingsPage : UserControl
{
    private readonly Settings _settings = SettingsStore.Current;
    private bool _initialized;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        VolumeSlider.Value = _settings.VolumePercent;
        OffsetSlider.Value = _settings.AudioOffsetMs;
        FpsCheckBox.IsChecked = _settings.ShowFps;
        UpdateValueLabels();
        _initialized = true;
    }

    private void Setting_Changed(object sender, RoutedEventArgs e)
    {
        if (!_initialized)
            return;

        _settings.VolumePercent = (int)VolumeSlider.Value;
        _settings.AudioOffsetMs = (int)OffsetSlider.Value;
        _settings.ShowFps = FpsCheckBox.IsChecked == true;
        MenuMusic.ApplyVolume(); // громкость меняется и в фоновой музыке меню
        UpdateValueLabels();
        SettingsStore.Save();
    }

    private void UpdateValueLabels()
    {
        VolumeValue.Text = $"{(int)VolumeSlider.Value}%";
        OffsetValue.Text = $"{(int)OffsetSlider.Value} мс";
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.NavigateTo(new MenuPage());
    }
}
