using System.Globalization;

namespace ReknoSport.Domain;

public sealed record ComparedMatch(string Title, IReadOnlyList<MatchEvent> Events);

public enum ComparisonValue { Jumlah, PersenBerhasil }

/// <summary>Satu baris per kode, satu kolom per pertandingan, ditambah rata-rata.</summary>
public static class Comparison
{
    public const string Average = "Rata-rata";

    public static StatTable Build(IReadOnlyList<ComparedMatch> matches, bool opponent, ComparisonValue value)
    {
        var sides = matches.Select(m => m.Events.Where(e => TeamTables.IsOpponent(e.Team) == opponent)
            .ToLookup(e => e.Code)).ToList();
        var titles = new List<string>();
        foreach (var match in matches)
        {
            var title = match.Title;
            // Judul kembar (dua laga melawan tim yang sama di hari yang sama) diberi nomor.
            for (var n = 2; titles.Contains(title) || title == Average; n++) title = $"{match.Title} ({n})";
            titles.Add(title);
        }

        var rows = sides.SelectMany(s => s.Select(g => g.Key)).Distinct().Order().Select(code =>
        {
            var cells = sides.Select(s => Value(s[code].ToList(), value)).ToList();
            var known = cells.OfType<double>().ToList();
            return new List<string>([code, .. cells.Select(Text), Text(known.Count == 0 ? null : known.Average())]);
        }).ToList();
        return new StatTable(value == ComparisonValue.Jumlah ? "Jumlah" : "Persen berhasil",
            ["Kode", .. titles, Average], rows);
    }

    // Persentase dihitung hanya dari event yang diberi hasil; tanpa hasil berarti kosong, bukan 0.
    private static double? Value(List<MatchEvent> events, ComparisonValue value)
    {
        if (value == ComparisonValue.Jumlah) return events.Count;
        var good = events.Count(e => e.Labels.Any(l => l.Text == "Berhasil"));
        var bad = events.Count(e => e.Labels.Any(l => l.Text == "Gagal"));
        return good + bad == 0 ? null : 100.0 * good / (good + bad);
    }

    private static string Text(double? value) => value?.ToString("0.#", CultureInfo.InvariantCulture) ?? "";
}
