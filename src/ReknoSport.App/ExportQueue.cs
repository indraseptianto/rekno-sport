using System.Collections.ObjectModel;
using System.ComponentModel;
using ReknoSport.Export;

namespace ReknoSport.App;

public sealed class ExportJob : INotifyPropertyChanged
{
    private string _status = "Menunggu";

    public required string Name { get; init; }
    /// <summary>Folder gambar beku yang dihapus setelah job selesai.</summary>
    public string TempFolder { get; init; } = "";
    internal CancellationTokenSource Cancel { get; } = new();
    public string Text => $"{Name}: {_status}";
    public override string ToString() => Text;

    public string Status
    {
        set
        {
            _status = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Antrean ekspor di latar belakang, satu per satu, bisa dibatalkan (PRD EXP-04).</summary>
public static class ExportQueue
{
    private static readonly SemaphoreSlim Turn = new(1, 1);

    public static ObservableCollection<ExportJob> Jobs { get; } = [];

    public static async void Add(
        ExportJob job, VideoExporter exporter, IReadOnlyList<ExportClip> clips, ExportOptions options)
    {
        Jobs.Add(job);
        var token = job.Cancel.Token;
        // Progress dibuat di thread UI sehingga laporannya kembali ke sana.
        var progress = new Progress<(int Done, int Total)>(p =>
        {
            if (!token.IsCancellationRequested) job.Status = $"klip {p.Done}/{p.Total}";
        });
        var entered = false;
        try
        {
            await Turn.WaitAsync(token);
            entered = true;
            job.Status = "Memproses";
            var files = await Task.Run(() => exporter.ExportAsync(clips, options, progress, token), token);
            // Laporan progress yang tertunda diproses dulu.
            await Task.Delay(100);
            job.Status = $"Selesai, {files.Count} file di {options.OutputFolder}";
        }
        catch (OperationCanceledException)
        {
            job.Status = "Dibatalkan";
        }
        catch (Exception ex)
        {
            job.Status = $"Gagal: {ex.Message}";
        }
        finally
        {
            if (entered) Turn.Release();
            if (job.TempFolder.Length > 0) Ffmpeg.TryDelete(job.TempFolder);
        }
    }

    public static void CancelAll()
    {
        foreach (var job in Jobs) job.Cancel.Cancel();
    }
}
