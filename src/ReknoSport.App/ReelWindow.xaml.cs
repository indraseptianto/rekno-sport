using System.IO;
using System.Windows;
using Microsoft.Win32;
using ReknoSport.Data;
using ReknoSport.Domain;
using Match = ReknoSport.Domain.Match;

namespace ReknoSport.App;

public partial class ReelWindow : Window
{
    private readonly Library _library;
    private readonly Playlist _playlist;
    private CancellationTokenSource? _running;

    public ReelWindow(Library library, Match match, Playlist playlist)
    {
        _library = library;
        _playlist = playlist;
        InitializeComponent();
        var teams = library.Teams().ToDictionary(t => t.Id, t => t.Name);
        TitleBox.Text = playlist.Name;
        SubtitleBox.Text =
            $"{teams.GetValueOrDefault(match.OurTeamId)} vs {teams.GetValueOrDefault(match.OpponentTeamId)}, " +
            match.Date.ToString("dd MMM yyyy");
        HeightBox.ItemsSource = new[] { 720, 1080 };
        HeightBox.SelectedItem = 1080;
        FolderBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Rekno Sport");
        Closed += (_, _) => _running?.Cancel();
    }

    private void OnPickFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog(this) == true) FolderBox.Text = dialog.FolderName;
    }

    private async void OnStart(object sender, RoutedEventArgs e)
    {
        var ffmpeg = Ffmpeg.Find();
        if (ffmpeg.Length == 0)
        {
            Ui.Error(this, Ffmpeg.Missing);
            return;
        }
        if (!Path.IsPathFullyQualified(FolderBox.Text))
        {
            Ui.Error(this, "Pilih folder tujuan.");
            return;
        }
        var settings = new ReelSettings(
            TitleBox.Text.Trim(), SubtitleBox.Text.Trim(), CardsBox.IsChecked == true, FadeBox.IsChecked == true,
            DrawingsBox.IsChecked == true, LabelsBox.IsChecked == true, (int)HeightBox.SelectedItem);

        using var cancel = new CancellationTokenSource();
        _running = cancel;
        Form.IsEnabled = StartButton.IsEnabled = false;
        CloseButton.Content = "Batal";
        try
        {
            var progress = new Progress<string>(text => { if (_running is not null) StatusText.Text = text; });
            var (file, skipped) = await Reel.RenderAsync(
                _library, _playlist, settings, FolderBox.Text, ffmpeg, progress, cancel.Token);
            _running = null;
            StatusText.Text = $"Selesai: {file}" +
                              (skipped > 0 ? $"\n{skipped} klip dilewati (videonya hilang atau sudah dibuang)." : "");
        }
        catch (OperationCanceledException) { /* jendela ditutup */ }
        catch (Exception ex)
        {
            App.Log(ex);
            _running = null;
            StatusText.Text = "";
            Ui.Error(this, $"Video gagal dibuat: {ex.Message}");
        }
        finally
        {
            _running = null;
            Form.IsEnabled = StartButton.IsEnabled = true;
            CloseButton.Content = "Tutup";
        }
    }
}
