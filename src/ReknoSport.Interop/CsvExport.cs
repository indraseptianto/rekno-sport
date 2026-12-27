using System.Globalization;
using System.Text;
using ReknoSport.Domain;

namespace ReknoSport.Interop;

/// <summary>Satu baris per event (PRD STA-05).</summary>
public static class CsvExport
{
    public static string Build(IEnumerable<MatchEvent> events, IEnumerable<Period> periods)
    {
        var kickoffs = periods.ToList();
        var csv = new StringBuilder("menit,kode,tim,mulai_detik,selesai_detik,label\r\n");
        foreach (var e in events)
        {
            string[] cells =
            [
                MatchClock.Minute(kickoffs, e.StartMs)?.ToString() ?? "",
                e.Code,
                e.Team,
                (e.StartMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture),
                (e.EndMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture),
                string.Join("; ", e.Labels.Select(l => $"{l.Group}={l.Text}"))
            ];
            csv.Append(string.Join(',', cells.Select(Escape))).Append("\r\n");
        }
        return csv.ToString();
    }

    private static string Escape(string value)
    {
        // Cegah spreadsheet membaca teks sebagai rumus.
        if (value.Length > 0 && "=+-@".Contains(value[0])) value = "'" + value;
        return value.IndexOfAny([',', '"', '\r', '\n']) < 0 ? value : $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
