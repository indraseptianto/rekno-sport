using System.Globalization;
using System.Text;
using ReknoSport.Domain;

namespace ReknoSport.Interop;

/// <summary>Satu baris per event (PRD STA-05).</summary>
public static class CsvExport
{
    public static string Build(
        IEnumerable<MatchEvent> events,
        IEnumerable<Period> periods,
        IEnumerable<Video>? videos = null,
        IEnumerable<Player>? players = null)
    {
        var kickoffs = periods.ToList();
        var videoNames = (videos ?? []).ToDictionary(v => v.Id, v => Path.GetFileName(v.Path));
        var playerNames = (players ?? []).ToDictionary(p => p.Id, p => $"{p.Number} {p.Name}");
        var csv = new StringBuilder(
            "menit,kode,tim,mulai_detik,selesai_detik,label,favorit,nilai,catatan,pemain,x,y,x_akhir,y_akhir,video,gawang_x,gawang_y\r\n");
        foreach (var e in events)
        {
            string[] cells =
            [
                MatchClock.Minute(kickoffs, e)?.ToString() ?? "",
                e.Code,
                e.Team,
                Number(e.StartMs / 1000.0),
                Number(e.EndMs / 1000.0),
                string.Join("; ", e.Labels.Select(l => $"{l.Group}={l.Text}")),
                e.IsFavorite ? "ya" : "",
                e.Rating switch { Rating.Good => "good", Rating.Bad => "bad", _ => "" },
                e.Note,
                string.Join("; ", e.PlayerIds.Select(id => playerNames.GetValueOrDefault(id, ""))
                                             .Where(n => n.Length > 0)),
                e.Location is { } a ? Number(a.X) : "",
                e.Location is { } b ? Number(b.Y) : "",
                e.EndLocation is { } c ? Number(c.X) : "",
                e.EndLocation is { } d ? Number(d.Y) : "",
                videoNames.GetValueOrDefault(e.VideoId, ""),
                e.GoalPoint is { } g ? Number(g.X) : "",
                e.GoalPoint is { } h ? Number(h.Y) : ""
            ];
            csv.Append(string.Join(',', cells.Select(Escape))).Append("\r\n");
        }
        return csv.ToString();
    }

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Escape(string value)
    {
        // Cegah spreadsheet membaca teks sebagai rumus.
        if (value.Length > 0 && "=+-@".Contains(value[0])) value = "'" + value;
        return value.IndexOfAny([',', '"', '\r', '\n']) < 0 ? value : $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
