namespace Ayumu_Yumeji.Lcf;

internal sealed record SharedEvent(string Name, string Purpose)
{
    public static readonly SharedEvent
        Unequip = new("Unequip effects", "Unequips every effect. New ones are added here."),
        GrayOut = new("Gray out effects", "Grays out every effect. New ones are added here."),
        MakeUsable = new("Make effects usable", "Makes effects usable. New ones are added here."),
        Lose = new("Lose effects", "Takes every effect away. New ones are added here.");

    public static readonly SharedEvent[] All = [Unequip, GrayOut, MakeUsable, Lose];

    public int In(Database db)
    {
        db.Refresh();
        foreach (var common in db.CommonEvents.Values)
            if (common.Name == Name || common.Commands is [{ Code: Cmd.Comment } first, ..] && first.Text(db.Encoding) == Purpose) return common.Id;
        return 0;
    }

    public int Of(NewRecords records)
    {
        if (In(records.Database) is > 0 and var known) return known;
        var to = new CommandWriter(records.Database);
        to.Note(Purpose);
        return records.CommonEvent(Name, EventPage.CallOnly, 0, to.Commands);
    }
}
