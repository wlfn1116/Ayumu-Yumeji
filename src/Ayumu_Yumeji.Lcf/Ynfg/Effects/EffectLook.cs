namespace Ayumu_Yumeji.Lcf;

public sealed record EffectLook(int CommonEvent, int Line, string Graphic, int Place)
{
    internal bool Shows(EffectLook other) => (Graphic, Place) == (other.Graphic, other.Place);

    internal IEnumerable<EffectLook> Same(Database db, int commonEvent, CommandPart? within = null)
    {
        var list = db.Commands(commonEvent);
        var part = within ?? CommandPart.Whole(list);
        for (int line = part.From; line < part.To; line++)
            if (list[line].Code == Cmd.HeroSprite && At(db, commonEvent, line, list[line]) is var look && Shows(look)) yield return look;
    }

    internal static (string Name, int Place) Own(Database db, string what) => Own(db, what, db.Leader);

    private static (string Name, int Place) Own(Database db, string what, int actor)
    {
        if (!db.Table(DbSections.Actors).TryGetValue(actor, out var record)) return ("", 0);
        var def = LcfSchema.Struct("Actor");
        return (record.Str(def.Field($"{what}_name")!.Id, db.Encoding), LcfValue.Int(record, def.Field($"{what}_index")!, db.Is2003));
    }

    internal static EventCommand With(Database db, EventCommand c, string graphic, int place) =>
        new(c.Code, c.Indent, db.Encoding.GetBytes(graphic), [c.Arg(0), place, .. c.Args.Skip(2)]);

    internal static bool Changes(Database db, EventCommand c, int code = Cmd.HeroSprite) =>
        c.Code == code && Own(db, code == Cmd.HeroFace ? "face" : "character", c.Arg(0)) != (c.Text(db.Encoding), c.Arg(1));

    internal static IEnumerable<EffectLook> In(Database db, int commonEvent, EventCommand[] list, CommandPart part)
    {
        for (int line = part.From; line < part.To; line++)
            if (Changes(db, list[line])) yield return At(db, commonEvent, line, list[line]);
    }

    internal static EffectLook At(Database db, int commonEvent, int line, EventCommand c) => new(commonEvent, line, c.Text(db.Encoding), c.Arg(1));

    internal static EffectLook Usual(Database db, int commonEvent)
    {
        var (graphic, place) = Own(db, "character");
        return new EffectLook(commonEvent, -1, graphic, place);
    }
}
