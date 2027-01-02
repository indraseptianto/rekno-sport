using System.Windows;
using Microsoft.Win32;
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

    private CancellationTokenSource? _packaging;

    public LibraryWindow(Library library)
    {
        _library = library;
        InitializeComponent();
        Closed += (_, _) => _packaging?.Cancel();
        Refresh();
        VersionText.Text = $"Versi {GetType().Assembly.GetName().Version?.ToString(3)}";
        if (!App.Smoke) Loaded += async (_, _) => await CheckForUpdate();
    }

    private Velopack.UpdateManager? _updater;
    private Velopack.UpdateInfo? _update;

    private async Task CheckForUpdate()
    {
        try
        {
            _updater = Updates.Manager();
            if (await Updates.CheckAsync(_updater) is { } update) ShowUpdate(update);
        }
        catch (Exception ex)
        {
            // Tanpa internet aplikasi tetap dipakai seperti biasa.
            App.Log(ex);
        }
    }

    private void ShowUpdate(Velopack.UpdateInfo update)
    {
        _update = update;
        UpdateText.Text = $"Versi {Updates.Version(update)} tersedia. Data pertandingan tidak berubah.";
        UpdateBar.Visibility = Visibility.Visible;
    }

    /// <summary>Untuk tangkapan layar uji otomatis.</summary>
    internal void PreviewUpdate()
    {
        UpdateText.Text = "Versi 9.9.9 tersedia. Data pertandingan tidak berubah.";
        UpdateBar.Visibility = Visibility.Visible;
    }

    private async void OnCheckUpdate(object sender, RoutedEventArgs e) =>
        await Updates.CheckAndInstallAsync(this, text => StatusText.Text = text);

    private async void OnUpdate(object sender, RoutedEventArgs e)
    {
        if (_updater is null || _update is null) return;
        if (MessageBox.Show(this, "Unduh versi baru lalu mulai ulang aplikasi? Ekspor yang sedang berjalan akan batal.",
                "Rekno Sport", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        UpdateButton.IsEnabled = false;
        try
        {
            var progress = new Progress<int>(p => UpdateText.Text = $"Mengunduh {p}%");
            await _updater.DownloadUpdatesAsync(_update, p => ((IProgress<int>)progress).Report(p));
            ExportQueue.CancelAll();
            _updater.ApplyUpdatesAndRestart(_update);
        }
        catch (Exception ex)
        {
            App.Log(ex);
            UpdateButton.IsEnabled = true;
            ShowUpdate(_update);
            Ui.Error(this, $"Pembaruan gagal: {ex.Message}");
        }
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

    private void OnCompare(object sender, RoutedEventArgs e) =>
        new CompareWindow(_library) { Owner = this }.ShowDialog();

    private void OnTeams(object sender, RoutedEventArgs e)
    {
        new TeamsWindow(_library) { Owner = this }.ShowDialog();
        Refresh();
    }

    private async void OnExportProject(object sender, RoutedEventArgs e)
    {
        if (MatchList.SelectedItem is not Item item) return;
        var answer = MessageBox.Show(this,
            "Sertakan file video?\n\nYa: bisa langsung dibuka di laptop lain, ukurannya besar.\n" +
            "Tidak: hanya data dan rekaman suara; video dicari lagi saat dibuka.",
            "Ekspor proyek", MessageBoxButton.YesNoCancel);
        if (answer == MessageBoxResult.Cancel) return;
        var dialog = new SaveFileDialog
        {
            Filter = "Paket Rekno Sport|*.zip",
            FileName = string.Concat($"{item.Our} vs {item.Opponent} {item.Match.Date:yyyy-MM-dd}"
                .Split(System.IO.Path.GetInvalidFileNameChars()))
        };
        if (dialog.ShowDialog(this) != true) return;
        await Package("Ekspor", (progress, token) => ProjectPackage.Export(
                _library, item.Match.Id, dialog.FileName, answer == MessageBoxResult.Yes, progress, token),
            warnings => $"Paket disimpan: {dialog.FileName}", warnings => warnings);
    }

    private async void OnImportProject(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Paket Rekno Sport|*.zip" };
        if (dialog.ShowDialog(this) != true) return;
        await Package("Impor", (progress, token) => ProjectPackage.Import(
                _library, dialog.FileName, App.DataFolder, progress, token),
            _ => "Pertandingan diimpor.", result => result.Warnings);
    }

    /// <summary>Menjalankan ekspor atau impor di latar belakang; tombol dimatikan selama itu.</summary>
    private async Task Package<T>(
        string name, Func<IProgress<int>, CancellationToken, T> work,
        Func<T, string> done, Func<T, IReadOnlyList<string>> warnings)
    {
        using var cancel = new CancellationTokenSource();
        _packaging = cancel;
        HeaderBar.IsEnabled = FooterBar.IsEnabled = MatchList.IsEnabled = false;
        StatusText.Text = $"{name} berjalan…";
        try
        {
            var progress = new Progress<int>(percent => StatusText.Text = $"{name} berjalan… {percent}%");
            var result = await Task.Run(() => work(progress, cancel.Token));
            // Progress yang masih antre tidak boleh menimpa pesan akhir.
            await Task.Yield();
            SearchBox.Text = "";
            Refresh();
            StatusText.Text = string.Join("\n", new[] { done(result) }.Concat(warnings(result)));
        }
        catch (OperationCanceledException) { /* jendela ditutup */ }
        catch (Exception ex)
        {
            App.Log(ex);
            StatusText.Text = "";
            Ui.Error(this, $"{name} gagal: {ex.Message}");
        }
        finally
        {
            _packaging = null;
            HeaderBar.IsEnabled = FooterBar.IsEnabled = MatchList.IsEnabled = true;
        }
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (!MatchList.IsEnabled || Selected is not { } match) return;
        new MainWindow(_library, match) { Owner = this }.ShowDialog();
        Refresh();
    }
}
