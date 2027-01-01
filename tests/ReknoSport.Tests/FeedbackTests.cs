using ReknoSport.Domain;
using ReknoSport.Interop;
using ReknoSport.Reports;
using Xunit;

namespace ReknoSport.Tests;

public class FeedbackTests
{
    private static MatchEvent Event(string code, string team, long start, long end) =>
        new() { Id = Guid.NewGuid(), Code = code, Team = team, StartMs = start, EndMs = end };

    private static readonly ImportContext Context =
        new([new Period(1, 10_000, 0), new Period(2, 3_000_000, 2_700_000)], "Garuda", "Elang");

    [Fact]
    public void Removed_parts_take_no_space_on_the_timeline()
    {
        var edit = new VideoEdit().Remove(new Span(10_000, 20_000), 60_000).Remove(new Span(30_000, 40_000), 60_000);
        Assert.Equal(5_000, edit.ToTimeline(5_000));
        Assert.Equal(10_000, edit.ToTimeline(15_000));
        Assert.Equal(15_000, edit.ToTimeline(25_000));
        Assert.Equal(40_000, edit.ToTimeline(60_000));
        Assert.Equal(20_000, edit.FromTimeline(10_000));
        Assert.Equal(45_000, edit.FromTimeline(25_000));
        Assert.True(edit.IsGone(11_000, 19_000));
        Assert.False(edit.IsGone(5_000, 15_000));
    }

    [Fact]
    public void Moment_notes_can_be_added_changed_and_removed()
    {
        var note = new MomentNote(Guid.NewGuid(), 5_000, " potong di sini ");
        var edit = new VideoEdit().SetNote(note);
        Assert.Equal("potong di sini", edit.Notes.Single().Text);
        Assert.True(edit.IsEmpty);
        Assert.Equal("ulang", edit.SetNote(note with { Text = "ulang" }).Notes.Single().Text);
        Assert.Empty(edit.RemoveNote(note.Id).Notes);
    }

    [Theory]
    [InlineData("Sportscode XML")]
    [InlineData("LiveTag.Pro XML")]
    [InlineData("Stats Perform XML")]
    [InlineData("SICS XML")]
    [InlineData("Focus JSON")]
    public void Every_export_layout_can_be_read_back(string name)
    {
        var format = EventFormats.Xml.Concat(EventFormats.OtherXml).Concat(EventFormats.Json).Single(f => f.Name == name);
        var events = new[] { Event("Gol", "Lawan", 70_000, 80_000) };
        var read = EventFormats.Read(EventFormats.Write(format, events, [], Context), Context).Single();
        Assert.Equal("Gol", read.Code);
        Assert.Equal("Lawan", read.Team);
        Assert.InRange(read.StartMs, 69_000, 71_000);
        Assert.InRange(read.EndMs, 79_000, 81_000);
    }

    [Fact]
    public void Match_clock_data_is_placed_using_the_kickoff()
    {
        const string opta = """
            <Games><Game home_team_id="1" home_team_name="Garuda" away_team_id="2" away_team_name="Elang">
              <Event type_id="16" period_id="2" min="46" sec="0" team_id="2" x="90" y="50" outcome="1"/>
            </Game></Games>
            """;
        var goal = EventFormats.Read(opta, Context).Single();
        Assert.Equal(("Gol", "Lawan"), (goal.Code, goal.Team));
        Assert.Equal(3_060_000 - 5_000, goal.StartMs);
        Assert.Equal(0.1, goal.Location!.X, 3);

        const string statsbomb = """
            [{"type":{"name":"Shot"},"period":1,"minute":1,"second":30,"team":{"name":"Garuda"},"location":[60,40]}]
            """;
        var shot = EventFormats.Read(statsbomb, Context).Single();
        Assert.Equal(("Shot", "Kita", 95_000L), (shot.Code, shot.Team, shot.StartMs));
        Assert.Equal(new PitchPoint(0.5, 0.5), shot.Location);
        Assert.Throws<FormatException>(() => EventFormats.Read(statsbomb, Context with { Periods = [] }));
    }

    [Fact]
    public void Unknown_files_are_read_by_their_field_names()
    {
        const string xml = """<data><row startTime="00:01:00" duration="4" name="Duel" team="Garuda"/></data>""";
        var duel = EventFormats.Read(xml, Context).Single();
        Assert.Equal(("Duel", "Kita", 60_000L, 64_000L), (duel.Code, duel.Team, duel.StartMs, duel.EndMs));
        Assert.Throws<FormatException>(() => EventFormats.Read("<data/>", Context));
    }

    [Fact]
    public void Statistics_show_both_teams()
    {
        var events = new[] { Event("Gol", "Kita", 0, 1_000), Event("Duel", "Lawan", 0, 2_000) };
        var matrix = TeamTables.BuildMatrix(events, MatrixColumns.Half, [], [], "Garuda", "Elang");
        Assert.Equal(["Garuda: Total", "Elang: Total"], matrix.Columns);
        Assert.Equal(["Duel", "Gol"], matrix.Rows);

        var tables = TeamTables.Summary(events, [], Guid.NewGuid(), "Garuda", "Elang");
        Assert.Equal(11, tables[0].Headers.Count);
        Assert.Equal(["Duel", "0", "0", "0", "", "0", "1", "0", "0", "", "2"], tables[0].Rows[0]);
        Assert.Equal(tables[0].Rows, StatPanels.Check(StatPanels.Summary, tables)[0].Rows);
    }

    [Fact]
    public void Players_chosen_before_a_code_are_linked_to_the_tag()
    {
        var player = Guid.NewGuid();
        var session = new TaggingSession();
        var shot = new CodeButton("Tembakan", "", 'T', CodeMode.Instant, 1_000, 1_000, "#fff", null, true);
        var press = new CodeButton("Press", "", 'P', CodeMode.Continuous, 0, 0, "#fff", null, true);
        Assert.True(session.Press(shot, 5_000, "Kita", [player]));
        Assert.Equal([player], session.Events[0].PlayerIds);
        Assert.True(session.Press(press, 10_000, "Kita", [player]));
        Assert.False(session.Press(press, 20_000, "Kita"));
        Assert.Equal([player], session.Events[1].PlayerIds);
        session.Insert(shot, 30_000, "Kita", [player]);
        Assert.Equal([player], session.Events[2].PlayerIds);
    }

    [Fact]
    public void Lineup_survives_excel_and_json()
    {
        var rows = new List<LineupRow>
        {
            new(false, 1, "Andi", "GK", "Starter", null, null),
            new(true, 9, "Budi", "", "Cadangan", 60, null)
        };
        foreach (var type in new[] { "xlsx", "json" })
        {
            var path = Path.Combine(Path.GetTempPath(), $"lineup-{Guid.NewGuid():N}.{type}");
            StatSheet.Save([LineupTable.Build(rows, "Garuda", "Elang")], path, "Petunjuk");
            Assert.Equal(rows, LineupTable.Read(StatSheet.Load(path), "Garuda", "Elang"));
            File.Delete(path);
        }
        var unknown = new StatTable("Lineup", [.. LineupTable.Headers], [["Macan", "1", "X", "", "", "", ""]]);
        Assert.Throws<FormatException>(() => LineupTable.Read([unknown], "Garuda", "Elang"));
    }
}
