using System.Windows;
using Match = ReknoSport.Domain.Match;
using System.Windows.Controls;
using ReknoSport.Data;
using ReknoSport.Domain;

namespace ReknoSport.App;

public partial class LineupWindow : Window
{
    public sealed class Row
    {
        public Guid PlayerId { get; init; }
        public string Team { get; init; } = "";
        public string Player { get; init; } = "";
        public bool Starter { get; set; }
        public bool Bench { get; set; }
        public int? On { get; set; }
        public int? Off { get; set; }
    }

    private readonly Library _library;
    private readonly Match _match;
    private readonly List<Row> _rows;

    public LineupWindow(Library library, Match match)
    {
        _library = library;
        _match = match;
        InitializeComponent();

        var lineup = library.Lineup(match.Id).ToDictionary(l => l.PlayerId);
        var teams = library.Teams().ToDictionary(t => t.Id, t => t.Name);
        _rows = new[] { match.OurTeamId, match.OpponentTeamId }
            .SelectMany(id => library.Players(id))
            .Select(p =>
            {
                var entry = lineup.GetValueOrDefault(p.Id);
                return new Row
                {
                    PlayerId = p.Id,
                    Team = teams.GetValueOrDefault(p.TeamId) ?? "",
                    Player = $"{p.Number} {p.Name}",
                    Starter = entry?.IsStarter == true,
                    Bench = entry is { IsStarter: false },
                    On = entry?.OnMinute,
                    Off = entry?.OffMinute
                };
            }).ToList();
        Grid.ItemsSource = _rows;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (!Grid.CommitEdit(DataGridEditingUnit.Row, true))
        {
            Ui.Error(this, "Menit harus berupa angka.");
            return;
        }
        _library.SaveLineup(_match.Id, _rows.Where(r => r.Starter || r.Bench).Select(r => new LineupEntry
        {
            MatchId = _match.Id,
            PlayerId = r.PlayerId,
            IsStarter = r.Starter,
            OnMinute = r.Starter ? null : r.On,
            OffMinute = r.Off
        }));
        Close();
    }
}
