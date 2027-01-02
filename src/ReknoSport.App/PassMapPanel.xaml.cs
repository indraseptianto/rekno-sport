using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using ReknoSport.Data;
using ReknoSport.Domain;
using ReknoSport.Reports;
using Match = ReknoSport.Domain.Match;

namespace ReknoSport.App;

/// <summary>Pass map per tim atau pemain. Setiap perubahan langsung disimpan di pertandingan.</summary>
public partial class PassMapPanel : UserControl
{
    private const string WholeTeam = "Seluruh tim";
    private const string NoName = "(tanpa nama)";
    private const string Files = "Excel|*.xlsx|JSON|*.json";

    private readonly Library _library;
    private readonly Match _match;
    private readonly IReadOnlyList<MatchEvent> _events;
    private readonly List<Player> _players;
    private readonly string _our;
    private readonly string _opponent;
    private readonly List<string> _typed = [];
    private List<Pass> _passes;
    private List<Pass> _shown = [];
    private Pass? _selected;
    private PitchPoint? _start;
    private bool _redraw;
    private bool _filling;

    public PassMapPanel(Library library, Match match, IReadOnlyList<MatchEvent> events, List<Player> players,
        string our, string opponent)
    {
        (_library, _match, _events, _players, _our, _opponent) = (library, match, events, players, our, opponent);
        _passes = library.LoadStats(match.Id).TryGetValue(PassMap.Panel, out var tables)
            ? PassMap.FromTable(tables[0], "Kita", "Lawan") : [];
        InitializeComponent();
        View.Picked += Pick;
        View.Chosen += Select;

        _filling = true;
        TeamBox.ItemsSource = new[] { our, opponent };
        TeamBox.SelectedIndex = 0;
        ResultBox.ItemsSource = PassMap.Results;
        ResultBox.SelectedIndex = 0;
        EditResultBox.ItemsSource = PassMap.Results;
        _filling = false;
        ListPlayers(WholeTeam);
    }

    private string Team => TeamBox.SelectedIndex == 1 ? "Lawan" : "Kita";

    private List<string> Names()
    {
        var teamId = Team == "Lawan" ? _match.OpponentTeamId : _match.OurTeamId;
        return [.. _players.Where(p => p.TeamId == teamId).OrderBy(p => p.Number).Select(p => $"{p.Number} {p.Name}")
            .Concat(_passes.Where(p => p.Team == Team && p.Player.Length > 0).Select(p => p.Player))
            .Concat(_typed).Distinct()];
    }

    private void ListPlayers(string keep)
    {
        _filling = true;
        var names = Names();
        PlayerBox.ItemsSource = new[] { WholeTeam }.Concat(names).ToList();
        PlayerBox.SelectedItem = names.Contains(keep) ? keep : WholeTeam;
        EditPlayerBox.ItemsSource = new[] { NoName }.Concat(names).ToList();
        _filling = false;
        Refresh();
    }

    private string SelectedPlayer => PlayerBox.SelectedItem is string name && name != WholeTeam ? name : "";

    private void Refresh()
    {
        _shown = [.. _passes.Where(p => p.Team == Team && (SelectedPlayer.Length == 0 || p.Player == SelectedPlayer))];
        if (_selected is not null && !_shown.Any(p => ReferenceEquals(p, _selected))) _selected = null;

        _filling = true;
        PassList.ItemsSource = _shown.Select((p, i) =>
            $"{i + 1}. {(p.Player.Length == 0 ? NoName : p.Player)}, {p.Result}").ToList();
        PassList.SelectedIndex = _shown.FindIndex(p => ReferenceEquals(p, _selected));
        SelectedPanel.IsEnabled = _selected is not null;
        EditPlayerBox.SelectedItem = _selected is null ? null : _selected.Player.Length == 0 ? NoName : _selected.Player;
        EditResultBox.SelectedItem = _selected?.Result;
        _filling = false;

        View.Show(_shown, _selected, _start);
        var failed = _shown.Count(p => p.Result == PassMap.Failed);
        CountText.Text = _shown.Count == 0 ? "Belum ada operan"
            : $"{_shown.Count} operan, {100.0 * (_shown.Count - failed) / _shown.Count:0}% berhasil";
        HintText.Text = _start is not null ? "Sekarang klik tujuan operan."
            : _redraw ? "Gambar ulang: klik titik awal yang baru."
            : "Klik titik awal lalu tujuan untuk menambah operan. Klik kanan panah untuk memilihnya. Arah serang ke kanan.";
    }

    private void Save()
    {
        if (_passes.Count == 0) _library.DeleteStats(_match.Id, PassMap.Panel);
        else _library.SaveStats(_match.Id, PassMap.Panel, [PassMap.ToTable(_passes, "Kita", "Lawan")]);
    }

    internal void Pick(PitchPoint point)
    {
        if (_start is null)
        {
            _start = point;
            Refresh();
            return;
        }
        var from = _start;
        _start = null;
        if (_redraw && _selected is not null) Replace(_selected with { From = from, To = point });
        else
        {
            _passes.Add(new Pass(Team, SelectedPlayer, from, point, (string)ResultBox.SelectedItem));
            _selected = _passes[^1];
            Save();
        }
        _redraw = false;
        Refresh();
    }

    private void Select(Pass pass)
    {
        _selected = pass;
        _start = null;
        _redraw = false;
        Refresh();
    }

    private void Replace(Pass changed)
    {
        var index = _passes.FindIndex(p => ReferenceEquals(p, _selected));
        if (index < 0) return;
        _passes[index] = _selected = changed;
        Save();
    }

    private void OnTeamChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filling) return;
        _selected = null;
        _start = null;
        _redraw = false;
        ListPlayers(WholeTeam);
    }

    private void OnFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_filling) Refresh();
    }

    private void OnListSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_filling && PassList.SelectedIndex >= 0) Select(_shown[PassList.SelectedIndex]);
    }

    private void OnSelectedChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || _selected is null || EditPlayerBox.SelectedItem is not string name ||
            EditResultBox.SelectedItem is not string result) return;
        Replace(_selected with { Player = name == NoName ? "" : name, Result = result });
        Refresh();
    }

    private void OnNewName(object sender, KeyEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (e.Key != Key.Enter || name.Length == 0) return;
        _typed.Add(name);
        NameBox.Clear();
        ListPlayers(name);
        e.Handled = true;
    }

    private void OnRedraw(object sender, RoutedEventArgs e)
    {
        _redraw = true;
        _start = null;
        Refresh();
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        _passes.RemoveAll(p => ReferenceEquals(p, _selected));
        _selected = null;
        _redraw = false;
        Save();
        Refresh();
    }

    private bool Confirm(string question) => MessageBox.Show(Window.GetWindow(this)!, question, "Rekno Sport",
        MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    private void OnClear(object sender, RoutedEventArgs e)
    {
        if (_shown.Count == 0 || !Confirm($"Hapus {_shown.Count} operan yang sedang tampil?")) return;
        _passes.RemoveAll(p => _shown.Any(s => ReferenceEquals(s, p)));
        _selected = null;
        Save();
        Refresh();
    }

    private int Add(IEnumerable<Pass> added)
    {
        var before = _passes.Count;
        _passes = PassMap.Merge(_passes, added);
        _selected = null;
        Save();
        ListPlayers(SelectedPlayer);
        return _passes.Count - before;
    }

    private void OnFromTags(object sender, RoutedEventArgs e)
    {
        var count = Add(PassMap.FromEvents(_events, _players));
        CountText.Text = count == 0
            ? "Tidak ada operan baru: event butuh titik awal dan tujuan (tab Detail)."
            : $"{count} operan diambil dari tag";
    }

    internal int Import(string path)
    {
        var tables = StatSheet.Load(path);
        var table = tables.FirstOrDefault(t => t.Name == PassMap.Panel) ?? tables.FirstOrDefault()
            ?? throw new FormatException("Filenya kosong.");
        return Add(PassMap.FromTable(table, _our, _opponent));
    }

    internal void Export(string path) =>
        StatSheet.Save([PassMap.ToTable(_shown, _our, _opponent)], path);

    internal void SaveTemplate(string path)
    {
        var table = PassMap.ToTable([], _our, _opponent);
        table.Rows.AddRange(new[] { _our, _opponent }.Select(t => new List<string> { t, "", "", "", "", "", "" }));
        StatSheet.Save([table], path,
            $"Satu baris per operan. Tim: {_our} atau {_opponent}. X: 0 (kiri) sampai 1 (kanan), " +
            $"Y: 0 (atas) sampai 1 (bawah). Hasil: {string.Join(", ", PassMap.Results)}.");
    }

    private void Attempt(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Ui.Error(Window.GetWindow(this)!, ex.Message);
        }
    }

    private void SaveAs(string filter, string name, Action<string> write)
    {
        var dialog = new SaveFileDialog { Filter = filter, FileName = name };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) Attempt(() => write(dialog.FileName));
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Excel atau JSON|*.xlsx;*.json" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        Attempt(() =>
        {
            var count = Import(dialog.FileName);
            CountText.Text = $"{count} operan ditambahkan";
        });
    }

    private void OnExport(object sender, RoutedEventArgs e) => SaveAs(Files, "Pass map", Export);

    private void OnTemplate(object sender, RoutedEventArgs e) => SaveAs(Files, "Template pass map", SaveTemplate);

    private void OnPicture(object sender, RoutedEventArgs e) =>
        SaveAs("PNG|*.png", "Pass map", path => Snapshot.Save(View, null, path));

    /// <summary>Untuk uji otomatis.</summary>
    internal int Count => _passes.Count;
}
