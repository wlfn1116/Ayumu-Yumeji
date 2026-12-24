namespace Ayumu_Yumeji.Lcf;

internal sealed record KnownEffect(Effect Effect, EventCommand[] List, EffectParts Parts)
{
    public static KnownEffect? Of(Database db, Effect effect)
    {
        var list = db.Commands(effect.CommonEvent);
        var parts = EffectParts.Of(list);
        if (effect.With is { } other) parts = EffectParts.Of(db.Commands(other.CommonEvent)) is { } second ? parts?.While(list, second.Equipped) : null;
        return parts == null ? null : new(effect, list, parts);
    }

    public EventCommand[] On => Parts.Equipping.In(List).ToArray();

    public EventCommand[] Off => Parts.Unequipping?.In(List).ToArray() ?? [];

    private bool WholeBranch => List[Parts.Branch].Indent == 0;

    public CommandPart? Before => WholeBranch ? new(0, Parts.Branch, 0) : null;

    public CommandPart? After => WholeBranch ? new(CommandEdit.End(List, Parts.Branch), EventCommand.Body(List).Count, 0) : null;
}
