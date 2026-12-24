namespace Ayumu_Yumeji.Lcf;

internal sealed record SharedEvent(string Name, string Purpose, int Trigger = EventPage.CallOnly)
{
    public static readonly SharedEvent
        Unequip = new("Unequip effects", "Unequips every effect. New ones are added here."),
        GrayOut = new("Gray out effects", "Grays out every effect. New ones are added here."),
        MakeUsable = new("Make effects usable", "Makes effects usable. New ones are added here."),
        Lose = new("Lose effects", "Takes every effect away. New ones are added here."),
        Attack = new("Attack", "What the player does when attacking an NPC."),
        Revive = new("Bring NPCs back to life", "Brings dead NPCs back. New ones are added here."),
        Walk = new("Normal walking speed", "Sets how fast the player normally walks.");

    public static readonly SharedEvent[] All = [Unequip, GrayOut, MakeUsable, Lose, Attack, Revive, Walk];

    public IEnumerable<CommonEvent> Named(Database db)
    {
        db.Refresh();
        return db.CommonEvents.Values.Where(common => common.Name == Name || common.Commands is [{ Code: Cmd.Comment } first, ..] && first.Text(db.Encoding) == Purpose);
    }

    public int In(Database db) => Named(db).FirstOrDefault()?.Id ?? 0;

    public int Of(NewRecords records) => In(records.Database) is > 0 and var known ? known : Make(records);

    public int Make(NewRecords records, params EventCommand[] lines)
    {
        var to = new CommandWriter(records.Database);
        to.Note(Purpose);
        to.Add(lines);
        return records.CommonEvent(Name, Trigger, 0, to.Commands);
    }
}
