using System.IO;
using System.Windows;
using ReknoSport.Data;

namespace ReknoSport.App;

public partial class App : Application
{
    /// <summary>Mode uji otomatis: tanpa dialog yang menunggu pengguna.</summary>
    public static bool Smoke { get; private set; }

    /// <summary>Database, cadangan, dan log. Sengaja di luar folder pemasangan agar tidak ikut terhapus.</summary>
    public static string DataFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ReknoSport");

    public static void Log(Exception error)
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            File.AppendAllText(Path.Combine(DataFolder, "log.txt"), $"{DateTime.Now:s} {error}\n\n");
        }
        catch (IOException) { /* log tidak boleh membuat aplikasi jatuh */ }
        catch (UnauthorizedAccessException) { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ExportQueue.CancelAll();
        base.OnExit(e);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--update", var releases])
        {
            try
            {
                // Di luar thread UI supaya menunggu hasilnya tidak macet.
                Task.Run(() => Updates.ApplyFromFolderAsync(releases)).GetAwaiter().GetResult();
                Environment.Exit(0);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(releases, "error.txt"), ex.ToString());
                Environment.Exit(1);
            }
        }
        if (e.Args is ["--smoke", var folder])
        {
            Smoke = true;
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            DispatcherUnhandledException += (_, args) =>
            {
                File.WriteAllText(Path.Combine(folder, "error.txt"), args.Exception.ToString());
                Environment.Exit(1);
            };
            try
            {
                SmokeTest.Run(folder);
                Shutdown(0);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(folder, "error.txt"), ex.ToString());
                Environment.Exit(1);
            }
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            Log(args.Exception);
            Ui.Error(null, $"Terjadi kesalahan: {args.Exception.Message}\n\nRincian ada di log.txt pada folder data.");
            args.Handled = true;
        };
        try
        {
            var library = new Library(Path.Combine(DataFolder, "library.db"));
            try
            {
                library.Backup(Path.Combine(DataFolder, "cadangan"), DateOnly.FromDateTime(DateTime.Today));
            }
            catch (Exception ex)
            {
                Log(ex);
                Ui.Error(null, $"Cadangan harian gagal: {ex.Message}");
            }
            MainWindow = new LibraryWindow(library);
            MainWindow.Show();
        }
        catch (Exception ex)
        {
            Log(ex);
            Ui.Error(null, $"Database tidak bisa dibuka: {ex.Message}");
            Shutdown(1);
        }
    }
}
