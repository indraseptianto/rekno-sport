using System.Windows;
using Match = ReknoSport.Domain.Match;
using System.Windows.Controls;
using Microsoft.Win32;
using ReknoSport.Reports;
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
    private List<Row> _rows = [];
    private readonly string _our;
    private readonly string _opponent;

    public LineupWindow(Library library, Match match)
    {
        _library = library;
        _match = match;
        InitializeComponent();

        var teams = library.Teams().ToDictionary(t => t.Id, t => t.Name);
        _our = teams.GetValueOrDefault(match.OurTeamId, "Kita");
        _opponent = teams.GetValueOrDefault(match.OpponentTeamId, "Lawan");
        if (_opponent == _our) _opponent += " (lawan)";
        NewTeam.ItemsSource = new[] { _our, _opponent };
        NewTeam.SelectedIndex = 0;
        Reload();
    }

    private void Reload()
    {
        var lineup = _library.Lineup(_match.Id).ToDictionary(l => l.PlayerId);
        _rows = new[] { (_match.OurTeamId, _our), (_match.OpponentTeamId, _opponent) }
            .SelectMany(team => _library.Players(team.Item1).Select(p =>
            {
                var entry = lineup.GetValueOrDefault(p.Id);
                return new Row
                {
                    PlayerId = p.Id,
                    Team = team.Item2,
                    Player = $"{p.Number} {p.Name}",
                    Starter = entry?.IsStarter == true,
                    Bench = entry is { IsStarter: false },
                    On = entry?.OnMinute,
                    Off = entry?.OffMinute
                };
            })).ToList();
        Grid.ItemsSource = _rows;
    }

    // ---- Tambah, impor, ekspor ----

    private void OnAddPlayer(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(NewNumber.Text, out var number) || number < 0 || NewName.Text.Trim().Length == 0)
        {
            Ui.Error(this, "Isi nomor punggung (angka) dan nama.");
            return;
        }
        var opponent = NewTeam.SelectedIndex == 1;
        Import([new LineupRow(opponent, number, NewName.Text.Trim(), "", "Starter", null, null)], replace: false);
        NewNumber.Text = NewName.Text = "";
        NewNumber.Focus();
    }

    /// <summary>Menambah atau memperbarui pemain (dicocokkan lewat nomor) dan susunannya.</summary>
    private void Import(IReadOnlyList<LineupRow> rows, bool replace)
    {
        var entries = _library.Lineup(_match.Id).ToDictionary(l => l.PlayerId);
        foreach (var side in rows.GroupBy(r => r.Opponent))
        {
            var teamId = side.Key ? _match.OpponentTeamId : _match.OurTeamId;
            var old = _library.Players(teamId).GroupBy(p => p.Number).ToDictionary(g => g.Key, g => g.First());
            _library.ImportPlayers(teamId, side.Select(r => new Player
            {
                TeamId = teamId, Number = r.Number, Name = r.Name,
                Position = r.Position.Length > 0 ? r.Position : old.GetValueOrDefault(r.Number)?.Position ?? ""
            }));
            var players = _library.Players(teamId);
            // Impor mengganti susunan tim yang ada di file.
            if (replace)
                foreach (var player in players) entries.Remove(player.Id);
            foreach (var row in side.Where(r => r.Status.Length > 0))
            {
                var id = players.First(p => p.Number == row.Number).Id;
                entries[id] = new LineupEntry
                {
                    MatchId = _match.Id, PlayerId = id, IsStarter = row.Status == "Starter",
                    OnMinute = row.Status == "Starter" ? null : row.On, OffMinute = row.Off
                };
            }
        }
        _library.SaveLineup(_match.Id, entries.Values);
        Reload();
    }

    internal void ImportFile(string path) =>
        Import(LineupTable.Read(StatSheet.Load(path), _our, _opponent), replace: true);

    internal void ExportFile(string path, bool template = false)
    {
        var lineup = _library.Lineup(_match.Id).ToDictionary(l => l.PlayerId);
        var rows = template
            ? new[] { new LineupRow(false, 1, "Nama pemain", "GK", "Starter", null, null),
                      new LineupRow(true, 1, "Nama pemain", "GK", "Starter", null, null) }
            : new[] { (_match.OurTeamId, false), (_match.OpponentTeamId, true) }
                .SelectMany(team => _library.Players(team.Item1).Select(p =>
                {
                    var entry = lineup.GetValueOrDefault(p.Id);
                    return new LineupRow(team.Item2, p.Number, p.Name, p.Position,
                        entry is null ? "" : entry.IsStarter ? "Starter" : "Cadangan",
                        entry?.OnMinute, entry?.OffMinute);
                })).ToArray();
        StatSheet.Save([LineupTable.Build(rows, _our, _opponent)], path,
            $"Tim: {_our} atau {_opponent}. Status: Starter atau Cadangan. Masuk dan Keluar: menit pergantian.");
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Excel atau JSON|*.xlsx;*.json" };
        if (dialog.ShowDialog(this) != true) return;
        Try(() => ImportFile(dialog.FileName), "Impor gagal");
    }

    private void OnExport(object sender, RoutedEventArgs e) => SaveDialog("Lineup", false);
    private void OnTemplate(object sender, RoutedEventArgs e) => SaveDialog("Template lineup", true);

    private void SaveDialog(string name, bool template)
    {
        var dialog = new SaveFileDialog { Filter = "Excel|*.xlsx|JSON|*.json", FileName = name };
        if (dialog.ShowDialog(this) == true) Try(() => ExportFile(dialog.FileName, template), "Gagal menyimpan");
    }

    private void Try(Action action, string failed)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Ui.Error(this, $"{failed}: {ex.Message}");
        }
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
