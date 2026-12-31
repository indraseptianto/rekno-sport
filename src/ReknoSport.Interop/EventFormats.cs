using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using ReknoSport.Domain;

namespace ReknoSport.Interop;

public enum FormatKind { Sportscode, StatsPerform, AnyXml, FocusJson }

public sealed record EventFormat(string Name, FormatKind Kind, bool IsJson = false);

/// <summary>Data pertandingan yang dibutuhkan untuk mengubah jam pertandingan menjadi waktu video.</summary>
public sealed record ImportContext(IReadOnlyList<Period> Periods, string OurName, string OpponentName);

/// <summary>
/// Daftar format impor/ekspor event. Kebanyakan aplikasi analisis memakai tata letak XML Sportscode;
/// Stats Perform memakai tata letak Opta F24; sisanya dibaca secara umum. Belum diuji dengan file asli.
/// </summary>
public static class EventFormats
{
    /// <summary>Lama klip untuk data yang hanya mencatat satu titik waktu.</summary>
    private const long PointLeadMs = 5_000;

    public static readonly IReadOnlyList<EventFormat> Xml =
    [
        new("LiveTag.Pro XML", FormatKind.Sportscode), new("Focus XML", FormatKind.Sportscode),
        new("Metrica XML", FormatKind.Sportscode), new("Nacsport XML", FormatKind.Sportscode),
        new("Playmaker XML", FormatKind.Sportscode), new("Sportscode XML", FormatKind.Sportscode),
        new("Stats Perform XML", FormatKind.StatsPerform), new("StatsBomb XML", FormatKind.Sportscode),
        new("Wyscout XML", FormatKind.Sportscode)
    ];

    public static readonly IReadOnlyList<EventFormat> OtherXml =
    [
        new("XML lain", FormatKind.AnyXml), new("SICS XML", FormatKind.AnyXml), new("Ubitrack XML", FormatKind.AnyXml)
    ];

    public static readonly IReadOnlyList<EventFormat> Json = [new("Focus JSON", FormatKind.FocusJson, true)];

    // Nomor tipe event Opta yang umum.
    private static readonly Dictionary<int, string> OptaTypes = new()
    {
        [1] = "Umpan", [3] = "Dribel", [4] = "Pelanggaran", [5] = "Bola keluar", [6] = "Corner", [7] = "Tekel",
        [8] = "Intersep", [10] = "Penyelamatan", [12] = "Sapuan", [13] = "Tembakan", [14] = "Tembakan",
        [15] = "Tembakan", [16] = "Gol", [44] = "Duel", [49] = "Rebut bola", [50] = "Kehilangan bola"
    };

    // ---- Impor ----

    /// <summary>Membaca XML atau JSON; tata letaknya dikenali dari isi file.</summary>
    public static List<MatchEvent> Read(string text, ImportContext context)
    {
        text = text.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        var events = text.StartsWith('<') ? ReadXml(XDocument.Parse(text), context) : ReadJson(text, context);
        if (events.Count == 0)
            throw new FormatException("Tidak ada event yang bisa dibaca. Format file ini belum dikenali.");
        return events;
    }

    private static List<MatchEvent> ReadXml(XDocument document, ImportContext context)
    {
        if (document.Descendants("instance").Any()) return SportscodeXml.Import(document);
        var opta = document.Descendants("Event").Where(x => x.Attribute("min") is not null).ToList();
        if (opta.Count > 0) return ReadOpta(document, opta, context);

        // Umum: elemen apa pun yang punya waktu mulai dan nama, sebagai atribut atau anak.
        var found = new List<MatchEvent>();
        foreach (var element in document.Descendants())
        {
            var fields = element.Attributes().Select(a => (a.Name.LocalName, a.Value))
                .Concat(element.Elements().Where(c => !c.HasElements).Select(c => (c.Name.LocalName, c.Value)))
                .GroupBy(f => Key(f.Item1)).ToDictionary(g => g.Key, g => g.First().Item2);
            if (Generic(fields, context) is { } e) found.Add(e);
        }
        return found;
    }

    private static List<MatchEvent> ReadOpta(XDocument document, List<XElement> items, ImportContext context)
    {
        var game = document.Descendants("Game").FirstOrDefault();
        var teams = new Dictionary<string, string>();
        foreach (var side in new[] { "home", "away" })
            if ((string?)game?.Attribute($"{side}_team_id") is { } id)
                teams[id] = TeamOf((string?)game.Attribute($"{side}_team_name") ?? "", context);

        var events = new List<MatchEvent>();
        foreach (var item in items)
        {
            var half = (int?)item.Attribute("period_id") ?? 1;
            var type = (int?)item.Attribute("type_id") ?? 0;
            // Periode 14 dan 16 adalah sebelum dan sesudah pertandingan.
            if (half is < 1 or > 4) continue;
            var code = (string?)item.Attribute("rekno_code") ?? OptaTypes.GetValueOrDefault(type);
            if (code is null) continue;
            var team = (string?)item.Attribute("rekno_team")
                ?? teams.GetValueOrDefault((string?)item.Attribute("team_id") ?? "", "");
            var at = VideoTime(half, ((long)item.Attribute("min")! * 60 + ((long?)item.Attribute("sec") ?? 0)) * 1000, context);
            var x = (double?)item.Attribute("x");
            var y = (double?)item.Attribute("y");
            var outcome = (int?)item.Attribute("outcome");
            events.Add(new MatchEvent
            {
                Id = Guid.NewGuid(), Code = code, Team = team,
                StartMs = Math.Max(0, at - PointLeadMs), EndMs = at + PointLeadMs,
                Location = x is null || y is null ? null : Point(x.Value / 100, 1 - y.Value / 100, team),
                Labels = outcome is null ? [] : [new("Hasil", outcome == 1 ? "Berhasil" : "Gagal")]
            });
        }
        return events;
    }

    private static List<MatchEvent> ReadJson(string text, ImportContext context)
    {
        using var json = JsonDocument.Parse(text);
        var root = json.RootElement;
        var array = root.ValueKind == JsonValueKind.Array ? root
            : root.ValueKind == JsonValueKind.Object
                ? root.EnumerateObject().Select(p => p.Value).FirstOrDefault(v => v.ValueKind == JsonValueKind.Array)
                : default;
        if (array.ValueKind != JsonValueKind.Array) return [];

        var events = new List<MatchEvent>();
        foreach (var item in array.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object))
        {
            var fields = item.EnumerateObject().GroupBy(p => Key(p.Name))
                .ToDictionary(g => g.Key, g => Flat(g.First().Value));
            // Data event mentah (gaya StatsBomb): jam pertandingan, bukan waktu video.
            if (fields.ContainsKey("minute") && fields.ContainsKey("type"))
            {
                var half = int.TryParse(fields.GetValueOrDefault("period"), out var p) ? p : 1;
                if (half is < 1 or > 4) continue;
                var clock = (long)((Seconds(fields["minute"]) ?? 0) * 60_000 + (Seconds(fields.GetValueOrDefault("second")) ?? 0) * 1000);
                var at = VideoTime(half, clock, context);
                var team = TeamOf(fields.GetValueOrDefault("team", ""), context);
                PitchPoint? location = null;
                if (item.TryGetProperty("location", out var l) && l.ValueKind == JsonValueKind.Array && l.GetArrayLength() >= 2)
                    location = Point(l[0].GetDouble() / 120, l[1].GetDouble() / 80, team);
                var lasts = (long)((Seconds(fields.GetValueOrDefault("duration")) ?? 0) * 1000);
                events.Add(new MatchEvent
                {
                    Id = Guid.NewGuid(), Code = fields["type"], Team = team, Location = location,
                    StartMs = Math.Max(0, at - PointLeadMs), EndMs = at + Math.Max(PointLeadMs, lasts)
                });
            }
            else if (Generic(fields, context) is { } e) events.Add(e);
        }
        return events;
    }

    private static MatchEvent? Generic(Dictionary<string, string> fields, ImportContext context)
    {
        string? First(params string[] keys) =>
            keys.Select(k => fields.GetValueOrDefault(k)).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        long? Time(string[] seconds, string[] millis) =>
            Seconds(First(millis)) is { } ms ? (long)ms
            : Seconds(First(seconds)) is { } s ? (long)Math.Round(s * 1000) : null;

        var code = First("code", "category", "action", "eventname", "tag", "name", "type", "label");
        var start = Time(["start", "starttime", "time", "timestamp", "begin"], ["startms", "timems"]);
        if (code is null || start is null || start < 0) return null;
        var end = Time(["end", "endtime", "stop"], ["endms"]);
        if (end is null && Seconds(First("duration", "length")) is { } d) end = start + (long)(d * 1000);
        if (end is null || end <= start) (start, end) = (Math.Max(0, start.Value - PointLeadMs), start + PointLeadMs);
        return new MatchEvent
        {
            Id = Guid.NewGuid(), Code = code, StartMs = start.Value, EndMs = end.Value,
            Team = TeamOf(First("team", "teamname") ?? "", context), Note = First("note", "notes", "comment") ?? ""
        };
    }

    private static string Key(string name) => new([.. name.ToLowerInvariant().Where(char.IsLetterOrDigit)]);

    // Objek {"name": ...} dibaca sebagai namanya.
    private static string Flat(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? "",
        JsonValueKind.Number => value.GetRawText(),
        JsonValueKind.Object when value.TryGetProperty("name", out var name) => name.ToString(),
        _ => ""
    };

    /// <summary>Detik dari "12.5", "01:02" atau "00:01:02.500".</summary>
    private static double? Seconds(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        double total = 0;
        foreach (var part in text.Trim().Split(':'))
        {
            if (!double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n)) return null;
            total = total * 60 + n;
        }
        return total;
    }

    private static long VideoTime(int half, long clockMs, ImportContext context)
    {
        var period = context.Periods.FirstOrDefault(p => p.Number == half)
            ?? throw new FormatException(
                $"File ini memakai jam pertandingan. Tekan tombol Kickoff {half} dulu supaya waktunya cocok dengan video.");
        return Math.Max(0, period.KickoffVideoMs + clockMs - period.ClockStartMs);
    }

    private static string TeamOf(string name, ImportContext context) =>
        name.Equals(context.OpponentName, StringComparison.OrdinalIgnoreCase) || name == "Lawan" ? "Lawan"
        : name.Equals(context.OurName, StringComparison.OrdinalIgnoreCase) || name == "Kita" ? "Kita"
        : "";

    // Data penyedia menganggap tiap tim menyerang ke kanan; di sini tim lawan menyerang ke kiri.
    private static PitchPoint? Point(double x, double y, string team) =>
        x is < 0 or > 1 || y is < 0 or > 1 ? null
        : team == "Lawan" ? new(1 - x, 1 - y) : new(x, y);

    // ---- Ekspor ----

    public static string Write(
        EventFormat format, IReadOnlyList<MatchEvent> events, IEnumerable<CodeButton> codes, ImportContext context)
    {
        if (format.IsJson)
            return JsonSerializer.Serialize(new
            {
                events = events.Select(e => new
                {
                    code = e.Code, team = e.Team, start = e.StartMs / 1000.0, end = e.EndMs / 1000.0, note = e.Note
                })
            }, new JsonSerializerOptions { WriteIndented = true });
        var document = format.Kind == FormatKind.StatsPerform
            ? WriteOpta(events, context) : SportscodeXml.Export(events, codes);
        return $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n{document}";
    }

    private static XDocument WriteOpta(IReadOnlyList<MatchEvent> events, ImportContext context)
    {
        var items = new List<XElement>();
        foreach (var e in events)
        {
            var at = e.StartMs + (e.EndMs - e.StartMs) / 2;
            var period = context.Periods.Where(p => p.KickoffVideoMs <= at).MaxBy(p => p.KickoffVideoMs)
                ?? throw new FormatException("Format ini memakai jam pertandingan. Tekan Kickoff 1 dulu.");
            var clock = (period.ClockStartMs + at - period.KickoffVideoMs) / 1000;
            var type = OptaTypes.FirstOrDefault(t => t.Value == e.Code).Key;
            var item = new XElement("Event",
                new XAttribute("id", items.Count + 1), new XAttribute("type_id", type),
                new XAttribute("period_id", period.Number),
                new XAttribute("min", clock / 60), new XAttribute("sec", clock % 60),
                new XAttribute("rekno_code", e.Code), new XAttribute("rekno_team", e.Team));
            if (e.Location is { } p)
            {
                var (x, y) = e.Team == "Lawan" ? (1 - p.X, 1 - p.Y) : (p.X, p.Y);
                item.Add(new XAttribute("x", Math.Round(x * 100, 1)), new XAttribute("y", Math.Round((1 - y) * 100, 1)));
            }
            if (e.Labels.FirstOrDefault(l => l.Group == "Hasil") is { } result)
                item.Add(new XAttribute("outcome", result.Text == "Berhasil" ? 1 : 0));
            items.Add(item);
        }
        return new XDocument(new XElement("Games", new XElement("Game",
            new XAttribute("home_team_name", context.OurName),
            new XAttribute("away_team_name", context.OpponentName), items)));
    }
}
