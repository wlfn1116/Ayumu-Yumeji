namespace Ayumu_Yumeji.Lcf;

internal sealed record KnownEffect(Effect Effect, EventCommand[] List, EffectParts Parts)
{
    public static KnownEffect? Of(Database db, Effect effect) =>
        db.Commands(effect.CommonEvent) is var list && EffectParts.Of(list) is { } parts ? new(effect, list, parts) : null;

    public EventCommand[] On => Parts.Equipping.In(List).ToArray();

    public EventCommand[] Off => Parts.Unequipping?.In(List).ToArray() ?? [];

    private bool WholeBranch => List[Parts.Branch].Indent == 0;

    public CommandPart? Before => WholeBranch ? new(0, Parts.Branch, 0) : null;

    public CommandPart? After => WholeBranch ? new(CommandEdit.End(List, Parts.Branch), EventCommand.Body(List).Count, 0) : null;
}
