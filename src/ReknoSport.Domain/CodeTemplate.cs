using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ReknoSport.Domain;

/// <summary>Template tombol sebagai JSON berversi (PRD COD-01, COD-06).</summary>
public static partial class CodeTemplate
{
    private const int CurrentVersion = 1;

    private sealed record TemplateFile(int Version, List<CodeButton> Codes);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Serialize(IEnumerable<CodeButton> codes) =>
        JsonSerializer.Serialize(new TemplateFile(CurrentVersion, [.. codes]), Options);

    public static IReadOnlyList<CodeButton> Parse(string json)
    {
        var file = JsonSerializer.Deserialize<TemplateFile>(json, Options);
        if (file?.Codes is not { Count: > 0 }) throw new FormatException("Template tidak berisi tombol.");
        if (file.Version != CurrentVersion) throw new FormatException($"Versi template {file.Version} tidak didukung.");
        Validate(file.Codes);
        return file.Codes;
    }

    public static void Validate(IReadOnlyList<CodeButton> codes)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hotkeys = new HashSet<char>();
        foreach (var c in codes)
        {
            if (c is null || string.IsNullOrWhiteSpace(c.Name)) throw new FormatException("Ada tombol tanpa nama.");
            if (!names.Add(c.Name)) throw new FormatException($"Nama tombol ganda: {c.Name}.");
            if (!char.IsAsciiDigit(c.Hotkey) && !char.IsAsciiLetterUpper(c.Hotkey))
                throw new FormatException($"Hotkey {c.Name} harus A-Z atau 0-9.");
            if (!hotkeys.Add(c.Hotkey)) throw new FormatException($"Hotkey bentrok: {c.Hotkey}.");
            if (c.LeadMs < 0 || c.LagMs < 0) throw new FormatException($"Lead/lag {c.Name} tidak boleh negatif.");
            if (c.Group is null || c.Color is null || !HexColor().IsMatch(c.Color))
                throw new FormatException($"Grup atau warna {c.Name} tidak valid.");
        }
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}\\z")]
    private static partial Regex HexColor();
}
