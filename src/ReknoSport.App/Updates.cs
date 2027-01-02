using Velopack;
using Velopack.Sources;

namespace ReknoSport.App;

/// <summary>Pembaruan aplikasi dari halaman Releases di GitHub.</summary>
public static class Updates
{
    private const string Repository = "https://github.com/indraseptianto/rekno-sport";

    // Rilis masih berstatus pra-rilis, jadi harus ikut dibaca.
    public static UpdateManager Manager() => new(new GithubSource(Repository, null, true));

    public static string Version(UpdateInfo update) => update.TargetFullRelease.Version.ToString();

    /// <summary>Versi baru, atau null bila sudah terbaru atau dijalankan dari kode sumber.</summary>
    public static async Task<UpdateInfo?> CheckAsync(UpdateManager manager) =>
        manager.IsInstalled ? await manager.CheckForUpdatesAsync() : null;

    public static string Current => typeof(Updates).Assembly.GetName().Version?.ToString(3) ?? "";

    private static bool _busy;

    /// <summary>Tombol "Cek pembaruan": mengecek, lalu mengunduh dan memasang versi terbaru.</summary>
    public static async Task CheckAndInstallAsync(System.Windows.Window owner, Action<string> status)
    {
        if (_busy) return;
        _busy = true;
        void Tell(string text) => System.Windows.MessageBox.Show(owner, text, "Rekno Sport");
        try
        {
            status("Mengecek pembaruan…");
            var manager = Manager();
            if (!manager.IsInstalled)
            {
                Tell($"Aplikasi ini tidak dipasang lewat installer, jadi tidak bisa memperbarui diri.\n" +
                     $"Unduh ReknoSport-Setup.exe dari {Repository}/releases");
                return;
            }
            if (await manager.CheckForUpdatesAsync() is not { } update)
            {
                Tell($"Sudah versi terbaru ({Current}).");
                return;
            }
            if (System.Windows.MessageBox.Show(owner,
                    $"Versi {Version(update)} tersedia. Unduh dan pasang sekarang? Aplikasi akan mulai ulang.",
                    "Rekno Sport", System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes)
                return;
            var progress = new Progress<int>(p => status($"Mengunduh pembaruan {p}%"));
            await manager.DownloadUpdatesAsync(update, p => ((IProgress<int>)progress).Report(p));
            ExportQueue.CancelAll();
            manager.ApplyUpdatesAndRestart(update);
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Ui.Error(owner, $"Cek pembaruan gagal: {ex.Message}");
        }
        finally
        {
            status("");
            _busy = false;
        }
    }

    /// <summary>Untuk uji otomatis: memasang versi dari folder, lalu berlaku setelah aplikasi keluar.</summary>
    public static async Task ApplyFromFolderAsync(string folder)
    {
        var manager = new UpdateManager(folder);
        var update = await CheckAsync(manager) ?? throw new InvalidOperationException("Tidak ada pembaruan di folder.");
        await manager.DownloadUpdatesAsync(update);
        manager.WaitExitThenApplyUpdates(update, silent: true, restart: false);
    }
}
