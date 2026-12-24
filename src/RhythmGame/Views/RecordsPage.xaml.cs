using System.Windows;
using System.Windows.Controls;
using RhythmGame.Storage;

namespace RhythmGame.Views;

public partial class RecordsPage : UserControl
{
    private const string AllSongsFilter = "Все композиции";

    private readonly ScoreStore _scores = new();

    public RecordsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => LoadRecords();
    }

    private void LoadRecords()
    {
        var all = _scores.Load();

        SongFilter.Items.Clear();
        SongFilter.Items.Add(AllSongsFilter);
        foreach (var title in all.Select(e => e.SongTitle).Distinct().OrderBy(t => t))
            SongFilter.Items.Add(title);
        SongFilter.SelectedIndex = 0;

        ShowEntries(all);
    }

    private void SongFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var all = _scores.Load();
        if (SongFilter.SelectedItem is string filter && filter != AllSongsFilter)
            ShowEntries(all.Where(en => en.SongTitle == filter).ToList());
        else
            ShowEntries(all);
    }

    private void ShowEntries(List<Models.ScoreEntry> entries)
    {
        var top = entries.OrderByDescending(en => en.Score).Take(50).ToList();
        RecordsList.ItemsSource = top;
        EmptyText.Visibility = top.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.NavigateTo(new MenuPage());
    }
}
