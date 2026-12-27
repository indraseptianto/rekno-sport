using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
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

    private sealed record SummaryView(string Nama, int Jumlah, int Berhasil, int Gagal, string Persen, string Durasi);

    private readonly Library _library;
    private readonly Match _match;
    private readonly List<MatchEvent> _events;
    private readonly IReadOnlyList<CodeButton> _codes;
    private readonly List<Player> _players;
    private readonly List<Period> _periods;
    private readonly List<Video> _videos;

    public StatsWindow(Library library, Match match, List<MatchEvent> events)
    {
        _library = library;
        _match = match;
        _events = events;
        _codes = library.LoadTemplate(match.Id);
        _players = [.. library.Players(match.OurTeamId), .. library.Players(match.OpponentTeamId)];
        _periods = library.Periods(match.Id);
        _videos = library.Videos(match.Id);
        InitializeComponent();

        InfoText.Text = $"{events.Count} event (sesuai filter)";
        var possession = Statistics.Possession(events, _codes);
        PossessionText.Text = possession.Count == 0
            ? ""
            : "Penguasaan: " + string.Join("   ", possession.Select(p => $"{p.Name} {p.Percent:0}%"));
        Fill(CodeGrid, "Kode", Statistics.ByCode(events));
        Fill(PlayerGrid, "Pemain", Statistics.ByPlayer(events, _players));

        ColumnsBox.ItemsSource = Enum.GetValues<MatrixColumns>();
        ColumnsBox.SelectedIndex = 0;
        MapModeBox.ItemsSource = Enum.GetValues<PitchMapMode>();
        MapModeBox.SelectedIndex = 0;
        MapCodeBox.ItemsSource = new[] { AllCodes }.Concat(events.Select(e => e.Code).Distinct().Order()).ToList();
        MapCodeBox.SelectedIndex = 0;
    }

    private static void Fill(DataGrid grid, string first, List<SummaryRow> rows)
    {
        foreach (var (header, property) in new[]
                 {
                     (first, "Nama"), ("Jumlah", "Jumlah"), ("Berhasil", "Berhasil"), ("Gagal", "Gagal"),
                     ("% Berhasil", "Persen"), ("Durasi", "Durasi")
                 })
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = header,
                Binding = new Binding(property),
                Width = property == "Nama" ? new DataGridLength(1, DataGridLengthUnitType.Star) : 90
            });
        grid.ItemsSource = rows.Select(r => new SummaryView(r.Name, r.Count, r.Success, r.Fail,
            r.SuccessPercent is { } p ? $"{p:0}%" : "-",
            $"{r.DurationMs / 60000:00}:{r.DurationMs / 1000 % 60:00}")).ToList();
    }

    private void OnColumnsChanged(object sender, SelectionChangedEventArgs e) => BuildMatrix();

    private void BuildMatrix()
    {
        var matrix = Statistics.BuildMatrix(_events, (MatrixColumns)ColumnsBox.SelectedItem, _players, _periods);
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
            Add(new TextBlock { Text = matrix.Columns[c], Margin = new Thickness(8, 2, 8, 4), FontWeight = FontWeights.Bold }, 0, c + 1);
        for (var r = 0; r < matrix.Rows.Count; r++)
        {
            Add(new TextBlock { Text = matrix.Rows[r], Margin = new Thickness(2, 4, 12, 4) }, r + 1, 0);
            for (var c = 0; c < matrix.Columns.Count; c++)
            {
                if (!matrix.Cells.TryGetValue((matrix.Rows[r], matrix.Columns[c]), out var events)) continue;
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

    private void OnMapChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MapModeBox.SelectedItem is not PitchMapMode mode || MapCodeBox.SelectedItem is not string code) return;
        Map.Show(_events.Where(x => code == AllCodes || x.Code == code).ToList(), _codes, mode);
    }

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

    private void Save(string filter, Action<string> write)
    {
        var dialog = new SaveFileDialog { Filter = filter };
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
