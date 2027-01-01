using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;
using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Reports;
using Match = ReknoSport.Domain.Match;

namespace ReknoSport.App;

/// <summary>Tren tim sendiri dan pola lawan dari beberapa pertandingan.</summary>
public partial class CompareWindow : Window
{
    private sealed record Choice(Guid? Id, string Name)
    {
        // Gaya ComboBox aplikasi menampilkan ToString, bukan DisplayMemberPath.
        public override string ToString() => Name;
    }

    private readonly Library _library;
    private readonly List<Match> _matches;
    private readonly Dictionary<Guid, string> _teams;
    private readonly Dictionary<Guid, List<MatchEvent>> _events = [];
    private readonly Dictionary<Guid, CheckBox> _checks = [];
    private StatTable _table = new("", [], []);
    private bool _filling;

    public CompareWindow(Library library)
    {
        _library = library;
        _teams = library.Teams().ToDictionary(t => t.Id, t => t.Name);
        _matches = [.. library.Matches().OrderBy(m => m.Date)];
        foreach (var match in _matches) _events[match.Id] = library.LoadEvents(match.Id);
        InitializeComponent();

        _filling = true;
        SideBox.ItemsSource = new[] { "Tim kita", "Lawan" };
        SideBox.SelectedIndex = 0;
        ValueBox.ItemsSource = new[] { "Jumlah", "% Berhasil" };
        ValueBox.SelectedIndex = 0;
        // Tim dengan pertandingan terbanyak dipilih lebih dulu.
        var ours = _matches.GroupBy(m => m.OurTeamId).OrderByDescending(g => g.Count())
            .Select(g => new Choice(g.Key, _teams.GetValueOrDefault(g.Key, "?"))).ToList();
        TeamBox.ItemsSource = ours;
        TeamBox.SelectedIndex = ours.Count > 0 ? 0 : -1;
        _filling = false;
        ListOpponents();
    }

    private Guid? Team => (TeamBox.SelectedItem as Choice)?.Id;

    private void ListOpponents()
    {
        _filling = true;
        OpponentBox.ItemsSource = new[] { new Choice(null, "Semua lawan") }.Concat(_matches
            .Where(m => m.OurTeamId == Team).Select(m => m.OpponentTeamId).Distinct()
            .Select(id => new Choice(id, _teams.GetValueOrDefault(id, "?"))).OrderBy(c => c.Name)).ToList();
        OpponentBox.SelectedIndex = 0;
        _filling = false;
        ListMatches();
    }

    private void ListMatches()
    {
        var opponent = (OpponentBox.SelectedItem as Choice)?.Id;
        MatchPanel.Children.Clear();
        _checks.Clear();
        foreach (var match in _matches.Where(m => m.OurTeamId == Team &&
                     (opponent is null || m.OpponentTeamId == opponent)))
        {
            var count = _events[match.Id].Count;
            // Pertandingan tanpa tag tidak ikut, supaya rata-rata tidak turun karenanya.
            var check = new CheckBox
            {
                Content = $"{match.Date:dd MMM yyyy}  {_teams.GetValueOrDefault(match.OpponentTeamId, "?")} ({count} tag)",
                IsChecked = count > 0, IsEnabled = count > 0, Margin = new Thickness(0, 0, 0, 6)
            };
            check.Click += (_, _) => ShowTable();
            _checks[match.Id] = check;
            MatchPanel.Children.Add(check);
        }
        ShowTable();
    }

    private List<ComparedMatch> Chosen() =>
        [.. _matches.Where(m => _checks.TryGetValue(m.Id, out var c) && c.IsChecked == true).Select(m =>
            new ComparedMatch($"{m.Date:dd/MM} {_teams.GetValueOrDefault(m.OpponentTeamId, "?")}", _events[m.Id]))];

    private void ShowTable()
    {
        var chosen = Chosen();
        var value = (ComparisonValue)ValueBox.SelectedIndex;
        var selected = (Table.SelectedItem as List<string>)?[0];
        _table = Comparison.Build(chosen, SideBox.SelectedIndex == 1, value);
        Table.ItemsSource = null;
        Table.Columns.Clear();
        for (var i = 0; i < _table.Headers.Count; i++)
            Table.Columns.Add(new DataGridTextColumn { Header = _table.Headers[i], Binding = new Binding($"[{i}]") });
        Table.ItemsSource = _table.Rows;
        InfoText.Text = chosen.Count == 0 ? "Belum ada pertandingan bertag yang dipilih."
            : SideBox.SelectedIndex == 1 ? $"Apa yang dilakukan lawan, dari {chosen.Count} pertandingan. Pilih baris untuk grafiknya."
            : $"Tren {chosen.Count} pertandingan, dari yang terlama. Pilih baris untuk grafiknya.";
        var index = _table.Rows.FindIndex(r => r[0] == selected);
        Table.SelectedIndex = _table.Rows.Count == 0 ? -1 : Math.Max(0, index);
        ShowChart();
    }

    private void ShowChart()
    {
        if (Table.SelectedItem is not List<string> row)
        {
            ChartTitle.Text = "";
            Chart.Show([], 0);
            return;
        }
        var percent = ValueBox.SelectedIndex == 1;
        ChartTitle.Text = $"{row[0]}: {(percent ? "% berhasil" : "jumlah")} per pertandingan";
        // Kolom pertama kode, kolom terakhir rata-rata.
        Chart.Show([.. Enumerable.Range(1, row.Count - 2).Select(i => (_table.Headers[i],
            row[i].Length == 0 ? (double?)null : double.Parse(row[i], CultureInfo.InvariantCulture)))], percent ? 100 : 0);
    }

    private void OnTeamChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_filling) ListOpponents();
    }

    private void OnOpponentChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_filling) ListMatches();
    }

    private void OnViewChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_filling) ShowTable();
    }

    private void OnRowChanged(object sender, SelectionChangedEventArgs e) => ShowChart();

    internal void Export(string path)
    {
        var chosen = Chosen();
        var tables = new List<StatTable>();
        foreach (var (side, opponent) in new[] { ("Kita", false), ("Lawan", true) })
            foreach (var value in Enum.GetValues<ComparisonValue>())
            {
                var table = Comparison.Build(chosen, opponent, value);
                // Nama lembar Excel harus berbeda.
                tables.Add(table with { Name = $"{side} - {table.Name}" });
            }
        StatSheet.Save(tables, path);
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "Excel|*.xlsx|JSON|*.json", FileName = "Perbandingan" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            Export(dialog.FileName);
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Ui.Error(this, $"Ekspor gagal: {ex.Message}");
        }
    }

    /// <summary>Untuk uji otomatis.</summary>
    internal int RowCount => _table.Rows.Count;
}
