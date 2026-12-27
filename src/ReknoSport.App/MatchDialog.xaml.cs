using System.Windows;
using Match = ReknoSport.Domain.Match;
using ReknoSport.Data;
using ReknoSport.Domain;

namespace ReknoSport.App;

public partial class MatchDialog : Window
{
    private readonly Library _library;
    private readonly Match? _match;

    public MatchDialog(Library library, Match? match)
    {
        _library = library;
        _match = match;
        InitializeComponent();

        var teams = library.Teams();
        OurBox.ItemsSource = OpponentBox.ItemsSource = teams.Select(t => t.Name).ToList();
        DateBox.SelectedDate = DateTime.Today;
        if (match is null) return;

        OurBox.Text = teams.FirstOrDefault(t => t.Id == match.OurTeamId)?.Name ?? "";
        OpponentBox.Text = teams.FirstOrDefault(t => t.Id == match.OpponentTeamId)?.Name ?? "";
        DateBox.SelectedDate = match.Date.ToDateTime(TimeOnly.MinValue);
        CompetitionBox.Text = match.Competition;
        VenueBox.Text = match.Venue;
        ScoreOurBox.Text = match.ScoreOur?.ToString() ?? "";
        ScoreOpponentBox.Text = match.ScoreOpponent?.ToString() ?? "";
    }

    private static int? Score(string text) =>
        int.TryParse(text.Trim(), out var value) && value >= 0 ? value : null;

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var our = OurBox.Text.Trim();
        var opponent = OpponentBox.Text.Trim();
        if (our.Length == 0 || opponent.Length == 0 || string.Equals(our, opponent, StringComparison.OrdinalIgnoreCase))
        {
            Ui.Error(this, "Isi dua nama tim yang berbeda.");
            return;
        }

        _library.SaveMatch(new Match
        {
            Id = _match?.Id ?? Guid.NewGuid(),
            OurTeamId = _library.GetOrAddTeam(our).Id,
            OpponentTeamId = _library.GetOrAddTeam(opponent).Id,
            Date = DateOnly.FromDateTime(DateBox.SelectedDate ?? DateTime.Today),
            Competition = CompetitionBox.Text.Trim(),
            Venue = VenueBox.Text.Trim(),
            ScoreOur = Score(ScoreOurBox.Text),
            ScoreOpponent = Score(ScoreOpponentBox.Text)
        });
        DialogResult = true;
    }
}
