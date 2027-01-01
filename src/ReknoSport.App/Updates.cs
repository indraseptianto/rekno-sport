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

    /// <summary>Untuk uji otomatis: memasang versi dari folder, lalu berlaku setelah aplikasi keluar.</summary>
    public static async Task ApplyFromFolderAsync(string folder)
    {
        var manager = new UpdateManager(folder);
        var update = await CheckAsync(manager) ?? throw new InvalidOperationException("Tidak ada pembaruan di folder.");
        await manager.DownloadUpdatesAsync(update);
        manager.WaitExitThenApplyUpdates(update, silent: true, restart: false);
    }
}
