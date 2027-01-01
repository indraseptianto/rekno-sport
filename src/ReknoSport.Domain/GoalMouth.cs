namespace ReknoSport.Domain;

/// <summary>
/// Bidang gawang (7,32 x 2,44 m). X 0-1 dari tiang kiri ke tiang kanan, Y 0 di mistar dan 1 di tanah.
/// Titik di luar rentang itu berarti tembakan melenceng atau melambung.
/// </summary>
public static class GoalMouth
{
    public const double Left = -0.25, Right = 1.25, Top = -0.4, Bottom = 1.08;
    /// <summary>Lebar dibagi tinggi bidang gambar dalam meter.</summary>
    public const double Aspect = (Right - Left) * 7.32 / ((Bottom - Top) * 2.44);

    public static bool OnTarget(PitchPoint p) => p.X is >= 0 and <= 1 && p.Y is >= 0 and <= 1;

    public static PitchPoint Clamp(PitchPoint p) =>
        new(Math.Clamp(p.X, Left, Right), Math.Clamp(p.Y, Top, 1));

    /// <summary>Kolom dan baris zona 3x3; hanya untuk titik yang tepat sasaran.</summary>
    public static (int Column, int Row) Zone(PitchPoint p) =>
        (Math.Min(2, (int)(p.X * 3)), Math.Min(2, (int)(p.Y * 3)));

    public static string Describe(PitchPoint p)
    {
        if (!OnTarget(p))
            return p.Y < 0 ? "Di atas mistar" : p.X < 0 ? "Melenceng kiri" : "Melenceng kanan";
        var (column, row) = Zone(p);
        return $"{new[] { "Atas", "Tengah", "Bawah" }[row]} {new[] { "kiri", "tengah", "kanan" }[column]}";
    }
}
