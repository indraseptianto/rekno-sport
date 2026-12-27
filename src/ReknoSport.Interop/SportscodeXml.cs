using System.Globalization;
using System.Xml.Linq;
using ReknoSport.Domain;

namespace ReknoSport.Interop;

/// <summary>XML bergaya Sportscode (PRD IOP-01). Belum diuji dengan file asli dari tool lain.</summary>
public static class SportscodeXml
{
    private const string TeamGroup = "Tim";
    private const string NoteGroup = "Catatan";
    private const string RatingGroup = "Nilai";
    private const string FavoriteGroup = "Favorit";

    public static XDocument Export(IEnumerable<MatchEvent> events, IEnumerable<CodeButton> codes)
    {
        var list = events.ToList();
        var used = list.Select(e => e.Code).ToHashSet();

        var instances = list.Select((e, i) => new XElement("instance",
            new XElement("ID", i + 1),
            new XElement("start", Seconds(e.StartMs)),
            new XElement("end", Seconds(e.EndMs)),
            new XElement("code", e.Code),
            e.Team.Length > 0 ? Label(TeamGroup, e.Team) : null,
            e.Labels.Select(l => Label(l.Group, l.Text)),
            e.Note.Length > 0 ? Label(NoteGroup, e.Note) : null,
            e.Rating != Rating.None ? Label(RatingGroup, e.Rating.ToString()) : null,
            e.IsFavorite ? Label(FavoriteGroup, "Ya") : null));

        var rows = codes.Where(c => used.Contains(c.Name)).Select(c => new XElement("row",
            new XElement("code", c.Name),
            new XElement("R", Channel(c.Color, 1)),
            new XElement("G", Channel(c.Color, 3)),
            new XElement("B", Channel(c.Color, 5))));

        return new XDocument(new XElement("file",
            new XElement("ALL_INSTANCES", instances),
            new XElement("ROWS", rows)));
    }

    public static List<MatchEvent> Import(XDocument document) =>
        document.Descendants("instance").Select(x =>
        {
            var labels = x.Elements("label")
                .Select(l => new EventLabel((string?)l.Element("group") ?? "", (string?)l.Element("text") ?? ""))
                .ToList();
            string? Value(string group) => labels.FirstOrDefault(l => l.Group == group)?.Text;
            string[] reserved = [TeamGroup, NoteGroup, RatingGroup, FavoriteGroup];
            return new MatchEvent
            {
                Id = Guid.NewGuid(),
                Code = (string?)x.Element("code") ?? throw new FormatException("instance tanpa <code>"),
                StartMs = Milliseconds(x, "start"),
                EndMs = Milliseconds(x, "end"),
                Team = Value(TeamGroup) ?? "",
                Note = Value(NoteGroup) ?? "",
                Rating = Enum.TryParse<Rating>(Value(RatingGroup), out var rating) ? rating : Rating.None,
                IsFavorite = Value(FavoriteGroup) is not null,
                Labels = labels.Where(l => !reserved.Contains(l.Group)).ToList()
            };
        }).ToList();

    private static XElement Label(string group, string text) =>
        new("label", new XElement("group", group), new XElement("text", text));

    private static string Seconds(long ms) => (ms / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);

    private static long Milliseconds(XElement instance, string name)
    {
        var raw = (string?)instance.Element(name) ?? throw new FormatException($"instance tanpa <{name}>");
        return (long)Math.Round(double.Parse(raw, CultureInfo.InvariantCulture) * 1000);
    }

    // Warna 16-bit per kanal, dari "#RRGGBB".
    private static int Channel(string hex, int offset) =>
        int.Parse(hex.AsSpan(offset, 2), NumberStyles.HexNumber) * 257;
}
