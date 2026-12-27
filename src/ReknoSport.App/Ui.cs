using System.Windows;

namespace ReknoSport.App;

internal static class Ui
{
    public static void Error(Window? owner, string message)
    {
        if (App.Smoke) throw new InvalidOperationException(message);
        if (owner is null) MessageBox.Show(message, "Rekno Sport");
        else MessageBox.Show(owner, message, "Rekno Sport");
    }

    public static bool Confirm(Window owner, string message) =>
        !App.Smoke &&
        MessageBox.Show(owner, message, "Rekno Sport", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
}
