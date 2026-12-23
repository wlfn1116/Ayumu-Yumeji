namespace Ayumu_Yumeji.Lcf;

public sealed record EncounterClip(int Troop)
{
    public const string Kind = "encounter";

    public static Clip Copy(Game game, int troop) => Clip.From(game, Kind, [], $"troop: {troop}");

    public static EncounterClip? Of(Clip clip) => clip.Kind == Kind && clip.Number("troop") is > 0 and var troop ? new EncounterClip(troop) : null;

    public int For(Game game, ICollection<string> lacks)
    {
        var found = Lacking.Set();
        Lacking.Record(game, DbSections.Troops, Troop, found);
        Lacking.Add(found, lacks);
        return Troop;
    }
}
