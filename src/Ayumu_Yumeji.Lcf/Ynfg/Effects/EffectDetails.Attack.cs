namespace Ayumu_Yumeji.Lcf;

public sealed record EffectAttack(string Graphic, int Place, int Steps, Sound Sound);

public sealed partial class EffectDetails
{
    private const int StepTime = 1;

    private (int CommonEvent, CommandPart Part)? Swing =>
        Equipped > 0 && SharedEvent.Attack.In(_db) is > 0 and var id && _db.Commands(id) is var list &&
        Array.FindIndex(list, c => c.Indent == 0 && Test.Of(c) == Test.On(Equipped)) is >= 0 and var branch ? (id, CommandPart.Of(list, branch).Then) : null;

    public EffectAttack Attack => field ??= ReadAttack();

    private EffectAttack ReadAttack()
    {
        EventCommand[] swing = Swing is var (id, part) ? part.In(_db.Commands(id)).ToArray() : [];
        var (looks, sound) = (Array.FindAll(swing, c => c.Code == Cmd.HeroSprite), Array.Find(swing, c => c.Code == Cmd.PlaySound));
        return new(looks is [var first, ..] ? first.Text(_db.Encoding) : "", looks is [var at, ..] ? at.Arg(1) : 0, Math.Max(1, looks.Length - 1), sound == null ? Sound.None : Sound.Of(sound, _db.Encoding));
    }

    public void SetAttack(NewRecords records, EffectAttack attack)
    {
        int id = SharedEvent.Attack.Of(records);
        var list = _db.Commands(id);
        int at = EventCommand.Body(list).Count;
        if (Swing is var (_, old)) (at, list) = (old.From - 1, CommandEdit.Remove(list, old.From - 1));
        var to = new CommandWriter(_db);
        if (attack.Sound.Plays || attack.Graphic.Length > 0) to.If(Test.On(Equipped), () =>
        {
            to.Play(attack.Sound);
            if (attack.Graphic.Length == 0) return;
            for (int step = 0; step < attack.Steps; step++)
            {
                to.Look(attack.Graphic, attack.Place + step);
                to.Wait(StepTime);
            }
            to.Look(_effect.Look.Graphic, _effect.Look.Place);
        });
        _db.SetCommands(id, CommandEdit.InsertAt(list, at, 0, to.Lines));
    }
}
