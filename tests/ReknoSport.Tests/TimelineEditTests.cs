using Xunit;
using ReknoSport.Domain;

namespace ReknoSport.Tests;

public class TimelineEditTests
{
    private static readonly CodeButton Shot = new("Tembakan", "Menyerang", 'T', CodeMode.Instant,
        8_000, 3_000, "#000000", null, true);

    [Fact]
    public void Klip_yang_diseret_mulai_di_titik_jatuh_dan_tidak_lewat_ujung_video()
    {
        var session = new TaggingSession { DurationMs = 60_000 };
        var first = session.Insert(Shot, 20_000, "Kita");
        var last = session.Insert(Shot, 59_000);

        var a = session.Events.Single(e => e.Id == first);
        Assert.Equal((20_000, 31_000, "Kita"), (a.StartMs, a.EndMs, a.Team));
        var b = session.Events.Single(e => e.Id == last);
        Assert.Equal((49_000, 60_000), (b.StartMs, b.EndMs));
    }

    [Fact]
    public void Hapus_banyak_klip_cukup_sekali_urungkan()
    {
        var session = new TaggingSession();
        var ids = new[] { session.Insert(Shot, 0), session.Insert(Shot, 20_000), session.Insert(Shot, 40_000) };

        session.Delete([ids[0], ids[2]]);
        Assert.Equal(ids[1], Assert.Single(session.Events).Id);

        Assert.True(session.Undo());
        Assert.Equal(3, session.Events.Count);
    }
}
