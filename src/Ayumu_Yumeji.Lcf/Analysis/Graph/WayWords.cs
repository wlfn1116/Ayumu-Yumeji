namespace Ayumu_Yumeji.Lcf;

public static class WayWords
{
    public static string Sentence(string phrase) => phrase.Length == 0 ? "" : Words.Capital(phrase) + ".";

    public static string Mark(bool? open) => open switch { true => "(open)", false => "(closed)", null => "(can't tell)" };

    public static string Marked(string conditions, bool? open) => $"{conditions.TrimEnd('.')} {Mark(open)}";

    public static string Kind(WayKind kind) => kind switch
    {
        WayKind.Chance => "chance", WayKind.Conditional => "conditional", WayKind.Uncertain => "uncertain", _ => "free",
    };

    public static List<string> Conditions(Guard guard, bool several, Database db, Translation? translation)
    {
        var lines = new List<string>(2);
        if (guard.Text(db, translation) is { Length: > 0 } needs) lines.Add(Sentence(needs));
        if (several) lines.Add("Its teleport takes the map from variables that can hold several maps.");
        return lines;
    }

    public static string Status(Guard guard, Database db, Translation? translation, IPageState state) =>
        guard.Status(state) switch
        {
            false => "Closed: " + guard.Why(db, translation, state),
            true => "Open",
            _ => guard.Unsure(db, translation, state) is { Length: > 0 } unsure ? "Can't tell: depends on " + unsure : "Can't tell",
        };
}
