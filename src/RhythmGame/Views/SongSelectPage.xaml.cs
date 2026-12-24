using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using RhythmGame.Audio;
using RhythmGame.Game;
using RhythmGame.Models;
using RhythmGame.Services;
using RhythmGame.Storage;

namespace RhythmGame.Views;

public partial class SongSelectPage : UserControl
{
    private readonly SongLibrary _library = new();
    private List<SongInfo> _songs = new();

    private int _diffIndex = 1;   // 0 лёгкая, 1 нормальная, 2 экстремальная
    private int _instIndex;       // 0 вокал, 1 лид
    private int _speedIndex;      // 0 1.00×, 1 1.50×, 2 2.00×
    private string? _openChip;    // какой чип сейчас развёрнут

    private static readonly string[] DifficultyNames = { "Л", "Н", "Э" };
    private static readonly string[] InstrumentNames = { "ВОКАЛ", "ЛИД" };
    private static readonly string[] SpeedNames = { "1.00×", "1.50×", "2.00×" };

    public SongSelectPage()
    {
        InitializeComponent();
        // Восстанавливаем выбор из настроек — при выходе из трека
        // сложность, инструмент и скорость остаются теми же.
        // Старые индексы (до удаления «Сложной» и инструментов барабан/бас)
        // переносим на новые списки
        var settings = SettingsStore.Current;
        _diffIndex = settings.SelectedDifficultyIndex switch
        {
            >= 0 and <= 1 => settings.SelectedDifficultyIndex,
            2 or 3 => settings.SelectedDifficultyIndex - 1, // «Сложная»→«Нормальная», «Экстрим»→«Экстрим»
            _ => 1
        };
        _instIndex = settings.SelectedInstrumentIndex switch
        {
            2 or 3 => settings.SelectedInstrumentIndex - 2, // «Вокал»/«Лид» — в начало списка
            >= 0 and <= 1 => settings.SelectedInstrumentIndex,
            _ => 0
        };
        _speedIndex = settings.NoteSpeed switch
        {
            >= 2.0 => 2,
            >= 1.5 => 1,
            _ => 0
        };
        UpdateChips();
        // Музыка меню продолжает играть и здесь (не перезапускается)
        Loaded += (_, _) => MenuMusic.Play();
        Loaded += (_, _) => RefreshSongs();
    }

    private void UpdateChips()
    {
        DifficultyChip.Content = DifficultyNames[_diffIndex];
        InstrumentChip.Content = InstrumentNames[_instIndex];
        SpeedChip.Content = SpeedNames[_speedIndex];
    }

    private double SelectedSpeed => _speedIndex switch
    {
        1 => 1.5,
        2 => 2.0,
        _ => 1.0
    };

    private void SaveModes()
    {
        var settings = SettingsStore.Current;
        settings.SelectedDifficultyIndex = _diffIndex;
        settings.SelectedInstrumentIndex = _instIndex;
        settings.NoteSpeed = SelectedSpeed;
        SettingsStore.Save();
    }

    // ------------------------- Анимированная панель выбора -------------------------

    private void Chip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton chip)
            return;
        string tag = chip.Tag as string ?? "";
        if (_openChip == tag)
        {
            CloseOptions();
            return;
        }
        OpenOptions(tag);
    }

    private void OpenOptions(string tag)
    {
        _openChip = tag;
        DifficultyChip.IsChecked = tag == "diff";
        InstrumentChip.IsChecked = tag == "inst";
        SpeedChip.IsChecked = tag == "speed";

        string[] names = tag switch
        {
            "diff" => DifficultyNames,
            "inst" => InstrumentNames,
            _ => SpeedNames
        };
        int current = tag switch
        {
            "diff" => _diffIndex,
            "inst" => _instIndex,
            _ => _speedIndex
        };

        OptionsHost.Children.Clear();
        for (int i = 0; i < names.Length; i++)
        {
            var button = new Button
            {
                Content = names[i],
                Tag = $"{tag}:{i}",
                FontSize = 17,
                Padding = new Thickness(30, 15, 30, 15),
                Margin = new Thickness(6),
                // текущее значение подсвечиваем акцентом
                BorderThickness = new Thickness(i == current ? 3 : 2)
            };
            button.Click += Option_Click;
            OptionsHost.Children.Add(button);
        }

        OptionsPanel.Visibility = Visibility.Visible;
        OptionsPanel.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        // плавное разворачивание снизу вверх — без резкого выталкивания
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var scale = new DoubleAnimation(0.6, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease };
        OptionsScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
    }

    private void CloseOptions()
    {
        _openChip = null;
        DifficultyChip.IsChecked = InstrumentChip.IsChecked = SpeedChip.IsChecked = false;
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(150));
        fade.Completed += (_, _) => OptionsPanel.Visibility = Visibility.Collapsed;
        OptionsPanel.BeginAnimation(OpacityProperty, fade);
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var scale = new DoubleAnimation(1.0, 0.6, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease };
        OptionsScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
    }

    private void Option_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag })
            return;
        int sep = tag.IndexOf(':');
        if (sep < 0 || !int.TryParse(tag[(sep + 1)..], out int index))
            return;
        switch (tag[..sep])
        {
            case "diff": _diffIndex = index; break;
            case "inst": _instIndex = index; break;
            default: _speedIndex = index; break;
        }
        UpdateChips();
        SaveModes();
        CloseOptions();
    }

    private void RefreshSongs()
    {
        _songs = _library.LoadSongs();
        SongsList.ItemsSource = null;
        SongsList.ItemsSource = _songs;
        if (_songs.Count > 0)
            SongsList.SelectedIndex = 0;
        UpdatePlayButton();
        _ = UpgradeOldMapsAsync();
    }

    private async Task UpgradeOldMapsAsync()
    {
        var outdated = _songs.Where(SongLibrary.IsOutdated).ToList();
        if (outdated.Count == 0)
            return;

        // Загрузочный экран на весь экран; меню появляется плавно после
        MenuRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.Zero));
        MenuRoot.Opacity = 0;
        ProgressOverlay.Visibility = Visibility.Visible;
        ProgressText.Text = "переанализ…";
        ImportProgress.IsIndeterminate = true;
        IsEnabled = false;
        try
        {
            foreach (var song in outdated)
                await _library.UpgradeAsync(song);
        }
        finally
        {
            ImportProgress.IsIndeterminate = false;
            ProgressOverlay.Visibility = Visibility.Collapsed;
            IsEnabled = true;
            MenuRoot.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)));
        }

        // Обновляем список: число нот и подписи изменились
        var selected = SongsList.SelectedItem;
        SongsList.ItemsSource = null;
        SongsList.ItemsSource = _songs;
        SongsList.SelectedItem = selected ?? _songs.FirstOrDefault();
        UpdatePlayButton();
    }

    private void UpdatePlayButton()
    {
        PlayButton.IsEnabled = SongsList.SelectedItem is SongInfo;
        DeleteButton.IsEnabled = SongsList.SelectedItem is SongInfo { IsBuiltIn: false };
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (SongsList.SelectedItem is not SongInfo song || song.IsBuiltIn)
            return;

        var answer = MessageBox.Show(
            $"Удалить композицию «{song.Title}» из библиотеки?\nФайл мелодии и битмап будут стёрты.",
            "Удаление трека", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
            return;

        try
        {
            _library.DeleteSong(song);
            RefreshSongs();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось удалить композицию:\n{ex.Message}",
                "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SongsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdatePlayButton();
    }

    private void SongsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        StartSelected();
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        StartSelected();
    }

    private void StartSelected()
    {
        if (SongsList.SelectedItem is SongInfo song)
        {
            // Фоновая музыка уступает место игровому треку
            MenuMusic.Stop();
            MainWindow.NavigateTo(new GamePage(song, SelectedDifficulty, SelectedInstrument, SelectedSpeed));
        }
    }

    private PlayDifficulty SelectedDifficulty => _diffIndex switch
    {
        0 => PlayDifficulty.Easy,
        2 => PlayDifficulty.Extreme,
        _ => PlayDifficulty.Normal
    };

    private PlayInstrument SelectedInstrument => _instIndex switch
    {
        1 => PlayInstrument.Lead,
        _ => PlayInstrument.Vocal
    };

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите мелодию в формате MP3",
            Filter = "Мелодии MP3 (*.mp3)|*.mp3",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true)
            return;

        string title = System.IO.Path.GetFileNameWithoutExtension(dialog.FileName);
        var difficulty = SelectedDifficulty switch
        {
            PlayDifficulty.Easy => BeatmapGenerator.GenerationDifficulty.Easy,
            PlayDifficulty.Extreme => BeatmapGenerator.GenerationDifficulty.Extreme,
            _ => BeatmapGenerator.GenerationDifficulty.Normal
        };

        var progress = new Progress<double>(p =>
        {
            ImportProgress.Value = p * 100;
            ProgressText.Text = $"{p * 100:F0}%";
        });

        ProgressOverlay.Visibility = Visibility.Visible;
        IsEnabled = false;
        try
        {
            await _library.ImportMp3Async(dialog.FileName, title, difficulty, progress);
            RefreshSongs();
            // Выделяем только что импортированную композицию
            var added = _songs.LastOrDefault(s => !s.IsBuiltIn);
            if (added != null)
                SongsList.SelectedItem = added;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось загрузить мелодию:\n{ex.Message}",
                "Ошибка импорта", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            ProgressOverlay.Visibility = Visibility.Collapsed;
            IsEnabled = true;
        }
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.NavigateTo(new MenuPage());
    }
}
