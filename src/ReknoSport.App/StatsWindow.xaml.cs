using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Export;
using ReknoSport.Interop;
using ReknoSport.Reports;
using Match = ReknoSport.Domain.Match;

namespace ReknoSport.App;

/// <summary>Menampilkan event yang lolos filter di layar tagging.</summary>
public partial class StatsWindow : Window
{
    private const string AllCodes = "Semua kode";

    private readonly Library _library;
    private readonly Match _match;
    private readonly string _our;
    private readonly string _opponent;
    private readonly List<MatchEvent> _events;
    private readonly IReadOnlyList<CodeButton> _codes;
    private readonly List<Player> _players;
    private readonly List<Period> _periods;
    private readonly List<Video> _videos;
    private readonly Dictionary<string, List<StatTable>> _imported;
    private readonly HashSet<string> _showImported = [];
    private readonly Dictionary<string, (CheckBox Toggle, Button Remove)> _bars = [];

    public StatsWindow(Library library, Match match, List<MatchEvent> events)
    {
        _library = library;
        _match = match;
        _events = events;
        var teams = library.Teams().ToDictionary(t => t.Id, t => t.Name);
        _our = teams.GetValueOrDefault(match.OurTeamId, "Kita");
        _opponent = teams.GetValueOrDefault(match.OpponentTeamId, "Lawan");
        // Dua nama yang sama tidak boleh menghasilkan judul kolom kembar.
        if (_opponent == _our) _opponent += " (lawan)";
        _codes = library.LoadTemplate(match.Id);
        _players = [.. library.Players(match.OurTeamId), .. library.Players(match.OpponentTeamId)];
        _periods = library.Periods(match.Id);
        _videos = library.Videos(match.Id);
        _imported = library.LoadStats(match.Id);
        InitializeComponent();
        BuildBar(MatrixBar, StatPanels.Matrix);
        BuildBar(SummaryBar, StatPanels.Summary);
        BuildBar(MapBar, StatPanels.Map);
        BuildEditBar(MatrixBar, StatPanels.Matrix);
        BuildEditBar(SummaryBar, StatPanels.Summary);
        var passButton = new Button { Content = "Tambah pass map", Padding = new Thickness(10, 3, 10, 3), Style = (Style)FindResource("Primary") };
        passButton.Click += (_, _) => Tabs.SelectedItem = PassTab;
        MapBar.Children.Add(passButton);
        Passes = new PassMapPanel(library, match, events, _players, _our, _opponent);
        PassTab.Content = Passes;
        Closing += (_, e) => e.Cancel = !App.Smoke && _editing.Count > 0 && MessageBox.Show(this,
            "Ada perubahan tabel yang belum disimpan. Tutup tanpa menyimpan?", "Rekno Sport",
            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes;

        InfoText.Text = $"{events.Count} event (sesuai filter)";
        ShowSummary();

        ColumnsBox.ItemsSource = Enum.GetValues<MatrixColumns>();
        ColumnsBox.SelectedIndex = 0;
        MapModeBox.ItemsSource = Enum.GetValues<PitchMapMode>();
        MapModeBox.SelectedIndex = 0;
        ListMapCodes();
        ShowGoals();
    }

    private void ShowGoals()
    {
        var colors = _codes.ToDictionary(c => c.Name, c => (Brush)new BrushConverter().ConvertFromString(c.Color)!);
        foreach (var (view, title, name, opponent) in new[]
                 { (OurGoal, OurGoalTitle, _our, false), (TheirGoal, TheirGoalTitle, _opponent, true) })
        {
            var shots = _events.Where(e => e.GoalPoint is not null && TeamTables.IsOpponent(e.Team) == opponent).ToList();
            var target = shots.Count(e => GoalMouth.OnTarget(e.GoalPoint!));
            title.Text = $"{name}: {target} tepat sasaran, {shots.Count - target} melenceng";
            view.Show([.. shots.Select(e => (e.GoalPoint!, colors.GetValueOrDefault(e.Code, Brushes.Gold)))], zones: true);
        }
    }

    private bool Showing(string panel) => _showImported.Contains(panel) && _imported.ContainsKey(panel);

    private List<string> CodeNames() => [.. _codes.Where(c => c.Visible).Select(c => c.Name)];

    private List<StatTable> SummaryTables() =>
        TeamTables.Summary(_events, _players, _match.OpponentTeamId, _our, _opponent, CodeNames());

    private void ShowSummary()
    {
        var imported = Showing(StatPanels.Summary);
        var tables = imported ? _imported[StatPanels.Summary] : SummaryTables();
        var possession = Statistics.Possession(_events, _codes);
        PossessionText.Text = imported || possession.Count == 0
            ? ""
            : "Penguasaan: " + string.Join("   ", possession.Select(p => $"{p.Name} {p.Percent:0}%"));
        foreach (var (grid, name) in new[] { (CodeGrid, "Kode"), (PlayerGrid, "Pemain") })
            FillTable(grid, tables.FirstOrDefault(t => t.Name == name));
    }

    private static void FillTable(DataGrid grid, StatTable? table)
    {
        grid.ItemsSource = null;
        grid.Columns.Clear();
        if (table is null) return;
        for (var i = 0; i < table.Headers.Count; i++)
            grid.Columns.Add(new DataGridTextColumn
            {
                // "Tim: kolom" ditulis dua baris agar muat.
                Header = table.Headers[i].Replace(": ", "\n"),
                Binding = new Binding($"[{i}]") { Mode = BindingMode.TwoWay },
                Width = i == 0 ? new DataGridLength(1, DataGridLengthUnitType.Star) : 100,
                MinWidth = i == 0 ? 130 : 0
            });
        grid.ItemsSource = table.Rows;
    }

    private void OnColumnsChanged(object sender, SelectionChangedEventArgs e) => BuildMatrix();

    private Domain.Matrix CurrentMatrix() => TeamTables.BuildMatrix(
        _events, (MatrixColumns)ColumnsBox.SelectedItem, _players, _periods, _our, _opponent, CodeNames());

    private void BuildMatrix()
    {
        var imported = Showing(StatPanels.Matrix) ? _imported[StatPanels.Matrix][0] : null;
        // Tabel impor punya kolom sendiri.
        ColumnsBox.IsEnabled = imported is null;
        var matrix = imported is null ? CurrentMatrix() : new Domain.Matrix(
            imported.Rows.Select(r => r[0]).ToList(), imported.Headers.Skip(1).ToList(),
            new Dictionary<(string, string), IReadOnlyList<MatchEvent>>());
        MatrixGrid.Children.Clear();
        MatrixGrid.RowDefinitions.Clear();
        MatrixGrid.ColumnDefinitions.Clear();
        for (var r = 0; r <= matrix.Rows.Count; r++)
            MatrixGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var c = 0; c <= matrix.Columns.Count; c++)
            MatrixGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        void Add(UIElement element, int row, int column)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            MatrixGrid.Children.Add(element);
        }

        for (var c = 0; c < matrix.Columns.Count; c++)
            Add(new TextBlock { Text = matrix.Columns[c].Replace(": ", "\n"), TextAlignment = TextAlignment.Center, Margin = new Thickness(8, 2, 8, 4), FontWeight = FontWeights.Bold }, 0, c + 1);
        for (var r = 0; r < matrix.Rows.Count; r++)
        {
            Add(new TextBlock { Text = matrix.Rows[r], Margin = new Thickness(2, 4, 12, 4) }, r + 1, 0);
            for (var c = 0; c < matrix.Columns.Count; c++)
            {
                if (imported is not null)
                {
                    Add(new TextBlock { Text = imported.Rows[r][c + 1], Margin = new Thickness(8, 4, 8, 4) }, r + 1, c + 1);
                    continue;
                }
                if (!matrix.Cells.TryGetValue((matrix.Rows[r], matrix.Columns[c]), out var events))
                {
                    Add(new TextBlock { Text = "0", Opacity = 0.5, TextAlignment = TextAlignment.Center, Margin = new Thickness(8, 4, 8, 4) }, r + 1, c + 1);
                    continue;
                }
                var button = new Button { Content = events.Count, MinWidth = 46, Margin = new Thickness(2) };
                button.Click += (_, _) => Play(events);
                Add(button, r + 1, c + 1);
            }
        }
    }

    private void Play(IReadOnlyList<MatchEvent> events)
    {
        var paths = _videos.ToDictionary(v => v.Id, v => v.Path);
        var clips = events.Where(e => paths.ContainsKey(e.VideoId))
            .Select(e => new ExportClip(PlaylistItem.From(e, _players, _periods), paths[e.VideoId])).ToList();
        if (clips.Count > 0) new PlayerWindow(clips) { Owner = this }.ShowDialog();
    }

    private void OnMapChanged(object sender, SelectionChangedEventArgs e) => ShowMap();

    private List<MatchEvent> MapEvents() =>
        Showing(StatPanels.Map) ? StatPanels.ToEvents(_imported[StatPanels.Map][0]) : _events;

    private void ListMapCodes()
    {
        MapCodeBox.ItemsSource = new[] { AllCodes }.Concat(MapEvents().Select(e => e.Code).Distinct().Order()).ToList();
        MapCodeBox.SelectedIndex = 0;
    }

    private void ShowMap()
    {
        if (MapModeBox.SelectedItem is not PitchMapMode mode || MapCodeBox.SelectedItem is not string code) return;
        var events = MapEvents().Where(x => code == AllCodes || x.Code == code).ToList();
        // Data impor boleh mengisi kolom Tim dengan nama tim.
        bool Opponent(MatchEvent e) => TeamTables.IsOpponent(e.Team) ||
            e.Team.Equals(_opponent, StringComparison.OrdinalIgnoreCase);
        OurMapTitle.Text = _our;
        TheirMapTitle.Text = _opponent;
        Map.Show(events.Where(e => !Opponent(e)).ToList(), _codes, mode);
        TheirMap.Show(events.Where(Opponent).ToList(), _codes, mode);
    }

    // ---- Impor, ekspor, template per panel ----

    private const string Files = "Excel|*.xlsx|JSON|*.json";

    private void BuildBar(WrapPanel bar, string panel)
    {
        Button Add(string text, string tip, Action action)
        {
            var button = new Button { Content = text, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 0), ToolTip = tip };
            button.Click += (_, _) => action();
            bar.Children.Add(button);
            return button;
        }

        Add("Impor", "Tampilkan statistik dari file Excel atau JSON", () => OnImportPanel(panel));
        Add("Ekspor", "Simpan isi panel ini ke Excel atau JSON",
            () => SaveAs($"Statistik {panel}", path => ExportPanel(panel, path)));
        Add("Template", "File kosong untuk diisi lalu diimpor",
            () => SaveAs($"Template {panel}", path => SaveTemplate(panel, path)));
        var toggle = new CheckBox
        {
            Content = "Tampilkan hasil edit/impor", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0)
        };
        bar.Children.Add(toggle);
        var remove = Add("Hapus edit/impor", "Kembali ke hitungan dari tag; tag tidak ikut terhapus", () =>
        {
            _library.DeleteStats(_match.Id, panel);
            _imported.Remove(panel);
            ShowImported(panel, false);
        });
        _bars[panel] = (toggle, remove);
        toggle.Click += (_, _) => ShowImported(panel, toggle.IsChecked == true);
        ShowBarState(panel);
    }

    private void ShowBarState(string panel)
    {
        var (toggle, remove) = _bars[panel];
        var has = _imported.ContainsKey(panel);
        toggle.Visibility = remove.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        toggle.IsChecked = Showing(panel);
    }

    private void ShowImported(string panel, bool show)
    {
        if (show) _showImported.Add(panel);
        else _showImported.Remove(panel);
        ShowBarState(panel);
        if (panel == StatPanels.Matrix) BuildMatrix();
        else if (panel == StatPanels.Summary) ShowSummary();
        else
        {
            ListMapCodes();
            ShowMap();
        }
    }

    private void OnImportPanel(string panel)
    {
        var dialog = new OpenFileDialog { Filter = "Excel atau JSON|*.xlsx;*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            ImportPanel(panel, dialog.FileName);
            InfoText.Text = "Data impor ditampilkan. Data dari tag tidak berubah.";
        }
        catch (Exception ex)
        {
            Ui.Error(this, $"Impor gagal: {ex.Message}");
        }
    }

    internal void ImportPanel(string panel, string path)
    {
        var tables = StatPanels.Check(panel, StatSheet.Load(path));
        _library.SaveStats(_match.Id, panel, tables);
        _imported[panel] = tables;
        ShowImported(panel, true);
    }

    /// <summary>Menulis yang sedang tampil di panel.</summary>
    internal void ExportPanel(string panel, string path) => StatSheet.Save(
        Showing(panel) ? _imported[panel]
        : panel == StatPanels.Matrix ? [StatPanels.FromMatrix(CurrentMatrix())]
        : panel == StatPanels.Summary ? SummaryTables()
            : [StatPanels.FromEvents(_events)], path);

    internal void SaveTemplate(string panel, string path)
    {
        var names = _codes.Select(c => c.Name).ToList();
        List<string> Blank(string first, int width) => [first, .. Enumerable.Repeat("", width - 1)];
        List<StatTable> tables;
        string help;
        if (panel == StatPanels.Matrix)
        {
            var headers = TeamTables.MatrixTemplateHeaders(_our, _opponent);
            tables = [new(panel, headers, [.. names.Select(n => Blank(n, headers.Count))])];
            help = $"Isi angka per kode untuk {_our} dan {_opponent}. Kolom pertama tetap Kode.";
        }
        else if (panel == StatPanels.Summary)
        {
            tables = TeamTables.Summary([], _players, _match.OpponentTeamId, _our, _opponent);
            tables[0].Rows.AddRange(names.Select(n => Blank(n, tables[0].Headers.Count)));
            tables[1].Rows.AddRange(_players.Select(p =>
            {
                var row = Blank($"{p.Number} {p.Name}", tables[1].Headers.Count);
                row[1] = p.TeamId == _match.OpponentTeamId ? _opponent : _our;
                return row;
            }));
            help = "Isi angka per kode (kolom tiap tim) dan per pemain. Baris yang tidak dipakai boleh dihapus.";
        }
        else
        {
            tables = [StatPanels.FromEvents([])];
            tables[0].Rows.AddRange(new[] { _our, _opponent }.Select(t => new List<string> { "", t, "", "", "", "" }));
            help = $"Satu baris per titik. Tim: {_our} atau {_opponent}. X: 0 (kiri) sampai 1 (kanan). " +
                   "Y: 0 (atas) sampai 1 (bawah). X akhir dan Y akhir hanya untuk umpan atau tembakan.";
        }
        StatSheet.Save(tables, path, help);
    }

    private void SaveAs(string name, Action<string> write) => Save(Files, write, name);

    private ReportData Report(string pitchImage)
    {
        var teams = _library.Teams().ToDictionary(t => t.Id);
        var our = teams[_match.OurTeamId];
        var opponent = teams[_match.OpponentTeamId];
        var score = _match.ScoreOur is null || _match.ScoreOpponent is null
            ? "vs" : $"{_match.ScoreOur}-{_match.ScoreOpponent}";
        return new ReportData
        {
            Title = $"{our.Name} {score} {opponent.Name}",
            Subtitle = $"{_match.Date:dd-MM-yyyy}  {_match.Competition}  {_match.Venue}",
            OurLogo = our.LogoPath, OpponentLogo = opponent.LogoPath,
            Events = _events, Players = _players, Periods = _periods, Codes = _codes,
            PitchImage = pitchImage
        };
    }

    internal void SavePdf(string path)
    {
        var image = "";
        if (_events.Any(e => e.Location is not null))
        {
            var map = new PitchMap();
            map.Show(_events, _codes, PitchMapMode.Titik);
            var size = new Size(840, 544);
            map.Measure(size);
            map.Arrange(new Rect(size));
            map.UpdateLayout();
            image = Path.Combine(Path.GetTempPath(), $"rekno-{Guid.NewGuid():N}.png");
            Snapshot.Save(map, null, image);
        }
        try
        {
            PdfReport.Save(Report(image), path);
        }
        finally
        {
            if (image.Length > 0) File.Delete(image);
        }
    }

    private void OnPdf(object sender, RoutedEventArgs e) => Save("PDF|*.pdf", SavePdf);

    private void OnXlsx(object sender, RoutedEventArgs e) =>
        Save("Excel|*.xlsx", path => XlsxReport.Save(Report(""), path));

    private void OnCsv(object sender, RoutedEventArgs e) =>
        Save("CSV|*.csv", path => File.WriteAllText(path,
            CsvExport.Build(_events, _periods, _videos, _players), new UTF8Encoding(true)));

    private void Save(string filter, Action<string> write, string name = "")
    {
        var dialog = new SaveFileDialog { Filter = filter, FileName = name };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            write(dialog.FileName);
            InfoText.Text = $"Tersimpan: {dialog.FileName}";
        }
        catch (Exception ex)
        {
            Ui.Error(this, $"Gagal menyimpan: {ex.Message}");
        }
    }
}
