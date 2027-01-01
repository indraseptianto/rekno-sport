using System.IO;
using System.Windows;
using ReknoSport.Domain;

namespace ReknoSport.App;

/// <summary>Salinan ringan: hanya untuk diputar di layar ini. Ekspor dan gambar tetap memakai file asli.</summary>
public partial class MainWindow
{
    private CancellationTokenSource? _proxying;
    private bool _onProxy;
    private bool _preferOriginal;

    // Ukuran file ikut di nama, sehingga salinan lama tidak dipakai untuk file lain.
    private static string ProxyFile(Video video) =>
        Path.Combine(App.DataFolder, "proxy", $"{video.Id:N}-{new FileInfo(video.Path).Length}.mp4");

    private string PlaybackPath(Video video)
    {
        var proxy = ProxyFile(video);
        _onProxy = !_preferOriginal && File.Exists(proxy);
        return _onProxy ? proxy : video.Path;
    }

    private void ShowProxyState()
    {
        if (_proxying is not null) return;
        var ready = _video is not null && File.Exists(_video.Path) && File.Exists(ProxyFile(_video));
        ProxyButton.IsEnabled = _video is not null && File.Exists(_video.Path);
        ProxyButton.Content = !ready ? "Buat salinan ringan" : _onProxy ? "Pakai file asli" : "Pakai salinan ringan";
        ProxyButton.ToolTip = _onProxy
            ? "Sedang memutar salinan ringan (540p). Ekspor tetap memakai file asli."
            : "Video 540p supaya rekaman panjang lancar di-scrub. Ekspor tetap memakai file asli.";
    }

    private async void OnProxy(object sender, RoutedEventArgs e)
    {
        if (_proxying is { } running)
        {
            running.Cancel();
            return;
        }
        if (_video is not { } video || !File.Exists(video.Path)) return;
        if (File.Exists(ProxyFile(video)))
        {
            _preferOriginal = _onProxy;
            Reload();
            return;
        }
        await CreateProxyAsync(video);
    }

    internal async Task CreateProxyAsync(Video video)
    {
        var ffmpeg = Ffmpeg.Find();
        if (ffmpeg.Length == 0)
        {
            Ui.Error(this, Ffmpeg.Missing);
            return;
        }
        using var cancel = _proxying = new CancellationTokenSource();
        void Stop(object? sender, EventArgs e) => cancel.Cancel();
        Closed += Stop;
        ProxyButton.Content = "Batalkan salinan (0%)";
        try
        {
            var progress = new Progress<int>(p =>
            {
                if (_proxying == cancel) ProxyButton.Content = $"Batalkan salinan ({p}%)";
            });
            await Ffmpeg.Exporter(ffmpeg).ProxyAsync(video.Path, ProxyFile(video), progress, cancel.Token);
            _preferOriginal = false;
            // Video lain boleh sudah dibuka; salinannya dipakai saat video ini dibuka lagi.
            if (_video?.Id == video.Id) Reload();
        }
        catch (OperationCanceledException) { /* dibatalkan */ }
        catch (Exception ex)
        {
            App.Log(ex);
            Ui.Error(this, ex.Message);
        }
        finally
        {
            Closed -= Stop;
            _proxying = null;
            ShowProxyState();
        }
    }

    /// <summary>Ganti file yang diputar tanpa pindah posisi.</summary>
    private void Reload()
    {
        if (_video is null || !File.Exists(_video.Path)) return;
        var at = NowMs;
        StopRecording();
        StopVoice();
        _playing = false;
        _frozen = null;
        Video.Close();
        Video.Source = null;
        _pendingSeekMs = at;
        Video.Source = new Uri(PlaybackPath(_video));
        Video.Play();
        Video.Pause();
        ShowProxyState();
    }

    internal bool PlayingProxy => _onProxy;

    internal Video? CurrentVideo => _video;
}
