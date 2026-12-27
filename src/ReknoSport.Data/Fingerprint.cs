using System.Security.Cryptography;

namespace ReknoSport.Data;

public static class Fingerprint
{
    /// <summary>Ukuran file + hash 64 KB pertama; cukup untuk mengenali video yang dipindah.</summary>
    public static string Of(string path)
    {
        using var stream = File.OpenRead(path);
        var buffer = new byte[(int)Math.Min(stream.Length, 64 * 1024)];
        stream.ReadExactly(buffer);
        return $"{stream.Length}-{Convert.ToHexString(SHA256.HashData(buffer))}";
    }
}
