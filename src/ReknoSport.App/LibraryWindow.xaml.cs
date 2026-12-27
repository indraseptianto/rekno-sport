using System.Windows;
using Match = ReknoSport.Domain.Match;
using ReknoSport.Data;
using ReknoSport.Domain;

namespace ReknoSport.App;

public partial class LibraryWindow : Window
{
    private sealed record Item(Match Match, string Date, string Competition, string Our, string Score, string Opponent)
    {
        public string Search => $"{Date} {Competition} {Our} {Opponent} {Match.Venue}";
    }

    private readonly Library _library;

    public LibraryWindow(Library library)
    {
        _library = library;
        InitializeComponent();
        Refresh();
    }

    private void Refresh()
    {
        var teams = _library.Teams().ToDictionary(t => t.Id, t => t.Name);
        var items = _library.Matches().Select(m => new Item(m,
            m.Date.ToString("dd MMM yyyy"), m.Competition,
            teams.GetValueOrDefault(m.OurTeamId) ?? "",
            m.ScoreOur is null || m.ScoreOpponent is null ? "vs" : $"{m.ScoreOur} - {m.ScoreOpponent}",
            teams.GetValueOrDefault(m.OpponentTeamId) ?? ""))
            .Where(i => i.Search.Contains(SearchBox.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        MatchList.ItemsSource = items;
        EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (items.Count > 0) MatchList.SelectedIndex = 0;
    }

    private Match? Selected => (MatchList.SelectedItem as Item)?.Match;

    private void OnSearch(object sender, RoutedEventArgs e) => Refresh();

    private void OnNew(object sender, RoutedEventArgs e) => Edit(null);

    private void OnEdit(object sender, RoutedEventArgs e)
    {
        if (Selected is { } match) Edit(match);
    }

    private void Edit(Match? match)
    {
        if (new MatchDialog(_library, match) { Owner = this }.ShowDialog() == true) Refresh();
    }

    private async void OnDemo(object sender, RoutedEventArgs e)
    {
        DemoButton.IsEnabled = false;
        DemoButton.Content = "Membuat video...";
        try
        {
            await DemoData.CreateAsync(_library, System.IO.Path.Combine(App.DataFolder, "contoh"));
            SearchBox.Text = "";
            Refresh();
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Ui.Error(this, $"Data contoh gagal dibuat: {ex.Message}");
        }
        finally
        {
            DemoButton.IsEnabled = true;
            DemoButton.Content = "Isi data contoh";
        }
    }

    private void OnTeams(object sender, RoutedEventArgs e)
    {
        new TeamsWindow(_library) { Owner = this }.ShowDialog();
        Refresh();
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } match) return;
        new MainWindow(_library, match) { Owner = this }.ShowDialog();
        Refresh();
    }
}
