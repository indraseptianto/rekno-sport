namespace ReknoSport.Domain;

/// <summary>Membuat pemain tampil di atas grafis: piksel lapisan yang menimpa pemain dihapus.
/// Pemain = piksel di sekitar titik kakinya yang warnanya bukan warna rumput.</summary>
public static class PlayerKey
{
    /// <param name="frame">Piksel BGRA frame.</param>
    /// <param name="layer">Piksel BGRA lapisan grafis (premultiplied), diubah di tempat.</param>
    public static void Cut(byte[] frame, byte[] layer, int width, int height, IEnumerable<FramePoint> feet)
    {
        if (GrassHue(frame, width, height) is not { } grass) return; // bukan lapangan rumput
        var half = (int)(height * 0.033);
        foreach (var foot in feet)
        {
            var (cx, cy) = ((int)(foot.X * width), (int)(foot.Y * height));
            for (var y = Math.Max(0, cy - (int)(height * 0.13)); y <= Math.Min(height - 1, cy + (int)(height * 0.006)); y++)
                for (var x = Math.Max(0, cx - half); x <= Math.Min(width - 1, cx + half); x++)
                {
                    var i = (y * width + x) * 4;
                    if (!IsGrass(frame, i, grass)) layer.AsSpan(i, 4).Clear();
                }
        }
    }

    /// <summary>Rona hijau yang paling banyak muncul; null bila hijaunya terlalu sedikit.</summary>
    private static int? GrassHue(byte[] frame, int width, int height)
    {
        var bins = new int[36];
        var samples = 0;
        for (var y = height / 4; y < height; y += 6)
            for (var x = 0; x < width; x += 6)
            {
                samples++;
                var (hue, saturation, value) = Hsv(frame, (y * width + x) * 4);
                if (saturation >= 0.25 && value >= 0.15 && hue is >= 60 and < 180) bins[(int)(hue / 10)]++;
            }
        var best = Array.IndexOf(bins, bins.Max());
        return bins[best] > samples / 10 ? best * 10 + 5 : null;
    }

    private static bool IsGrass(byte[] frame, int i, int grass)
    {
        var (hue, saturation, value) = Hsv(frame, i);
        return Math.Abs(hue - grass) <= 22 && saturation >= 0.25 && value >= 0.15;
    }

    private static (double Hue, double Saturation, double Value) Hsv(byte[] pixels, int i)
    {
        double b = pixels[i] / 255.0, g = pixels[i + 1] / 255.0, r = pixels[i + 2] / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var delta = max - Math.Min(r, Math.Min(g, b));
        if (delta == 0) return (0, 0, max);
        var hue = max == r ? (g - b) / delta : max == g ? (b - r) / delta + 2 : (r - g) / delta + 4;
        return ((hue * 60 + 360) % 360, delta / max, max);
    }
}
