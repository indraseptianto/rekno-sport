using System.IO;
using System.Windows;
using ReknoSport.Data;

namespace ReknoSport.App;

public partial class App : Application
{
    /// <summary>Mode uji otomatis: tanpa dialog yang menunggu pengguna.</summary>
    public static bool Smoke { get; private set; }

    protected override void OnExit(ExitEventArgs e)
    {
        ExportQueue.CancelAll();
        base.OnExit(e);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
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
            Ui.Error(null, args.Exception.Message);
            args.Handled = true;
        };
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ReknoSport", "library.db");
            MainWindow = new LibraryWindow(new Library(path));
            MainWindow.Show();
        }
        catch (Exception ex)
        {
            Ui.Error(null, $"Database tidak bisa dibuka: {ex.Message}");
            Shutdown(1);
        }
    }
}
