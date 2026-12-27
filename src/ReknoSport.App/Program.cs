using Velopack;

namespace ReknoSport.App;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        // Harus paling awal: menangani argumen pemasangan dan pembaruan.
        VelopackApp.Build().Run();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
