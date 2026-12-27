using System.Windows;
using Match = ReknoSport.Domain.Match;
using ReknoSport.Data;
using ReknoSport.Domain;

namespace ReknoSport.App;

public partial class LibraryWindow : Window
{
    private sealed record Item(Match Match, string Text)
    {
        public override string ToString() => Text;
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
        MatchList.ItemsSource = _library.Matches().Select(m =>
        {
            var score = m.ScoreOur is null || m.ScoreOpponent is null ? "vs" : $"{m.ScoreOur}-{m.ScoreOpponent}";
            return new Item(m,
                $"{m.Date:yyyy-MM-dd}  {teams.GetValueOrDefault(m.OurTeamId)} {score} " +
                $"{teams.GetValueOrDefault(m.OpponentTeamId)}  {m.Competition}  {m.Venue}");
        }).Where(i => i.Text.Contains(SearchBox.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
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
