namespace ReknoSport.Domain;

public static class FootballTemplate
{
    public static IReadOnlyList<CodeButton> Default { get; } = Build();

    private static List<CodeButton> Build()
    {
        CodeButton I(string name, string group, char key, string color) =>
            new(name, group, key, CodeMode.Instant, 5_000, 5_000, color);
        CodeButton C(string name, string group, char key, string color) =>
            new(name, group, key, CodeMode.Continuous, 0, 0, color, "Penguasaan");

        return
        [
            C("Penguasaan Kita", "Penguasaan", '1', "#2563EB"),
            C("Penguasaan Lawan", "Penguasaan", '2', "#DC2626"),
            I("Build-up", "Menyerang", 'Q', "#16A34A"),
            I("Progresi", "Menyerang", 'W', "#16A34A"),
            I("Final Third", "Menyerang", 'E', "#16A34A"),
            I("Peluang", "Menyerang", 'R', "#16A34A"),
            I("Tembakan", "Menyerang", 'T', "#16A34A"),
            I("Gol", "Menyerang", 'G', "#CA8A04"),
            I("High Press", "Bertahan", 'A', "#EA580C"),
            I("Mid Block", "Bertahan", 'S', "#EA580C"),
            I("Low Block", "Bertahan", 'D', "#EA580C"),
            I("Duel", "Bertahan", 'F', "#EA580C"),
            I("Intersep", "Bertahan", 'V', "#EA580C"),
            I("Transisi Menyerang ke Bertahan", "Transisi", 'Z', "#7C3AED"),
            I("Transisi Bertahan ke Menyerang", "Transisi", 'X', "#7C3AED"),
            I("Corner", "Bola Mati", 'C', "#0891B2"),
            I("Free Kick", "Bola Mati", 'B', "#0891B2"),
            I("Throw-in", "Bola Mati", 'N', "#0891B2"),
            I("Penalti", "Bola Mati", 'P', "#0891B2"),
            I("Goal Kick", "Bola Mati", 'K', "#0891B2"),
        ];
    }
}
