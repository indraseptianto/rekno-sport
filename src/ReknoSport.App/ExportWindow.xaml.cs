using System.IO;
using System.Windows;
using Microsoft.Win32;
using ReknoSport.Export;

namespace ReknoSport.App;

public partial class ExportWindow : Window
{
    private static string SettingsFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ReknoSport", "ffmpeg.txt");

    private readonly IReadOnlyList<ExportClip> _clips;
    private readonly string _name;

    public ExportWindow(IReadOnlyList<ExportClip> clips, string name)
    {
        _clips = clips;
        _name = name;
        InitializeComponent();
        CountText.Text = $"{clips.Count} klip dari \"{name}\"";
        HeightBox.ItemsSource = new[] { 720, 1080 };
        HeightBox.SelectedIndex = 0;
        FolderBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Rekno Sport");
        FfmpegBox.Text = FindFfmpeg();
        JobList.ItemsSource = ExportQueue.Jobs;
    }

    private static string FindFfmpeg()
    {
        var candidates = new List<string?>
        {
            File.Exists(SettingsFile) ? File.ReadAllText(SettingsFile).Trim() : null,
            Environment.GetEnvironmentVariable("REKNO_FFMPEG"),
            Path.Combine(AppContext.BaseDirectory, "ffmpeg", "ffmpeg.exe")
        };
        candidates.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            // Hanya folder dengan path penuh.
            .Where(Path.IsPathFullyQualified)
            .Select(folder => Path.Combine(folder, "ffmpeg.exe")));
        return candidates.FirstOrDefault(c => c is not null && File.Exists(c)) ?? "";
    }

    private void OnPickFfmpeg(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "ffmpeg.exe|ffmpeg.exe" };
        if (dialog.ShowDialog(this) != true) return;
        FfmpegBox.Text = dialog.FileName;
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        File.WriteAllText(SettingsFile, dialog.FileName);
    }

    private void OnPickFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog(this) == true) FolderBox.Text = dialog.FolderName;
    }

    private void OnStart(object sender, RoutedEventArgs e)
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
        var font = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");
        ExportQueue.Add(new ExportJob { Name = _name }, new VideoExporter(FfmpegBox.Text, font), _clips,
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
