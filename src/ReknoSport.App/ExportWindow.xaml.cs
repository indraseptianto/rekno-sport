using System.IO;
using System.Windows;
using Microsoft.Win32;
using ReknoSport.Export;

namespace ReknoSport.App;

public partial class ExportWindow : Window
{
    private readonly IReadOnlyList<ExportClip> _clips;
    private readonly string _name;

    public ExportWindow(IReadOnlyList<ExportClip> clips, string name)
    {
        _clips = clips;
        _name = name;
        InitializeComponent();
        CountText.Text = $"{clips.Count} klip dari \"{name}\"";
        HeightBox.ItemsSource = new[] { 720, 1080, 2160 };
        HeightBox.SelectedIndex = 0;
        FolderBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Rekno Sport");
        FfmpegBox.Text = Ffmpeg.Find();
        JobList.ItemsSource = ExportQueue.Jobs;
    }

    private void OnPickFfmpeg(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "ffmpeg.exe|ffmpeg.exe" };
        if (dialog.ShowDialog(this) != true) return;
        FfmpegBox.Text = dialog.FileName;
        Ffmpeg.Remember(dialog.FileName);
    }

    private void OnPickFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog(this) == true) FolderBox.Text = dialog.FolderName;
    }

    private async void OnStart(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(FfmpegBox.Text))
        {
            Ui.Error(this, "Pilih ffmpeg.exe dulu (gunakan build LGPL, lihat README).");
            return;
        }
        if (!Path.IsPathFullyQualified(FolderBox.Text))
        {
            Ui.Error(this, "Pilih folder tujuan.");
            return;
        }
        var exporter = Ffmpeg.Exporter(FfmpegBox.Text);
        var name = _name;
        var stills = Ffmpeg.TempFolder();
        IReadOnlyList<ExportClip> clips = _clips;
        if (DrawingsBox.IsChecked == true)
        {
            StartButton.IsEnabled = false;
            try
            {
                clips = await Ffmpeg.PrepareStillsAsync(_clips, stills);
            }
            catch (Exception ex)
            {
                Ffmpeg.TryDelete(stills);
                Ui.Error(this, $"Gambar tidak bisa disiapkan: {ex.Message}");
                return;
            }
            finally
            {
                StartButton.IsEnabled = true;
            }
        }
        ExportQueue.Add(new ExportJob { Name = name, TempFolder = stills }, exporter, clips,
            new ExportOptions
            {
                OutputFolder = FolderBox.Text,
                Name = _name,
                Height = (int)HeightBox.SelectedItem,
                Merge = MergeRadio.IsChecked == true,
                FoldersByPlayer = ByPlayerBox.IsChecked == true,
                FoldersByCode = ByCodeBox.IsChecked == true,
                ShowCode = ShowCodeBox.IsChecked == true,
                ShowPlayers = ShowPlayersBox.IsChecked == true,
                ShowMinute = ShowMinuteBox.IsChecked == true,
                ShowNote = ShowNoteBox.IsChecked == true
            });
    }

    private void OnCancel(object sender, RoutedEventArgs e) => (JobList.SelectedItem as ExportJob)?.Cancel.Cancel();
}
