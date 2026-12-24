using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using RhythmGame.Game;
using RhythmGame.Models;
using RhythmGame.Storage;

namespace RhythmGame.Views;

public partial class ResultsPage : UserControl
{
    private readonly SongInfo _song;
    private readonly GameEngine _engine;
    private readonly PlayDifficulty _difficulty;
    private readonly PlayInstrument _instrument;
    private readonly ScoreStore _scores = new();
    private bool _saved;

    public ResultsPage(SongInfo song, GameEngine engine, PlayDifficulty difficulty,
        PlayInstrument instrument)
    {
        InitializeComponent();
        _song = song;
        _engine = engine;
        _difficulty = difficulty;
        _instrument = instrument;

        HeaderText.Text = "РЕЗУЛЬТАТ";
        string difficultyName = NoteFilter.ToRussian(difficulty);
        string instrumentName = $" · {NoteFilter.ToRussian(instrument)}";
        SongText.Text = $"{song.Title} · {difficultyName}{instrumentName}";
        ScoreValue.Text = engine.Score.ToString();
        ComboValue.Text = $"x{engine.MaxCombo}";
        AccuracyValue.Text = $"{engine.Accuracy:F1}%";
        PerfectValue.Text = engine.CountPerfect.ToString();
        GreatGoodValue.Text = $"{engine.CountGreat} / {engine.CountGood}";
        MissValue.Text = engine.CountMiss.ToString();

        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Заголовок «впрыгивает» при открытии страницы
        HeaderScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(1.4, 1.0, TimeSpan.FromMilliseconds(400)));
        HeaderScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(1.4, 1.0, TimeSpan.FromMilliseconds(400)));
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_saved)
        {
            SavedText.Text = "Рекорд уже сохранён.";
            return;
        }

        string name = string.IsNullOrWhiteSpace(NameBox.Text) ? "Игрок" : NameBox.Text.Trim();
        _scores.Add(new ScoreEntry
        {
            PlayerName = name,
            SongTitle = _song.Title,
            Score = _engine.Score,
            MaxCombo = _engine.MaxCombo,
            Accuracy = _engine.Accuracy,
            Difficulty = NoteFilter.ToRussian(_difficulty),
            Date = DateTime.Now
        });
        _saved = true;
        SavedText.Text = "Рекорд сохранён!";
    }

    private void Retry_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.NavigateTo(new GamePage(_song, _difficulty, _instrument));
    }

    private void Select_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.NavigateTo(new SongSelectPage());
    }

    private void Menu_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.NavigateTo(new MenuPage());
    }
}
