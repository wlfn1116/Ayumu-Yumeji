namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectSystem
{
    public int Make(NewRecords records, string name, string graphic, int place)
    {
        var db = Database;
        var known = Known;
        var swaps = EffectSwaps.Of(db, Effects);
        var pattern = new EffectPattern(db, known, NormalSpeed);
        int starts = records.Switch(name), equipped = records.Switch($"{name} equipped");
        int item = records.Item(name, ("type", RecordUses.SwitchItem), ("uses", 0), ("switch_id", starts));
        foreach (var other in known) EndWith(records, other, equipped);

        bool Ends(EventCommand c) => EffectParts.Switches(c, equipped, on: false);
        var steps = pattern.For(starts, equipped, item, (graphic, place), EffectLook.Own(db, "face"));
        var (first, on, off, to) = (new CommandWriter(db), new CommandWriter(db), new CommandWriter(db), new CommandWriter(db));
        if (!Does(steps.On, Ends) || !known.TrueForAll(other => Does(steps.On, c => EffectParts.Sets(c, other.Parts.Equipped, on: false)))) first.Call(UnequipEvent(records, equipped));
        on.Add(steps.On);
        if (!Array.Exists(steps.On, c => EffectParts.Switches(c, equipped, on: true))) on.Turn(equipped, true);
        if (!Array.Exists(steps.On, c => c.Code == Cmd.HeroSprite)) on.Look(graphic, place);
        first.Add(Resets([.. first.Lines, .. on.Lines], known));

        if (!Does(steps.Off, Ends)) off.Turn(equipped, false);
        off.Add(steps.Off);
        if (!Does(steps.Off, c => c.Code == Cmd.HeroSprite)) off.Call(UnequipEvent(records, equipped));

        to.Add(steps.Before);
        to.If(Test.On(equipped), () => to.Add(off.Lines), () => to.Add([.. first.Lines, .. on.Lines]));
        to.Add(steps.After);
        to.Turn(starts, false);
        if (SharedEvent.Unequip.In(db) > 0) UnequipEvent(records, equipped);
        EveryEffect.Add(db, EffectSwaps.Add(records, [item], swaps.Count > 0 ? swaps : EffectSwaps.Made(db)));
        records.CommonEvent(name, EventPage.Autorun, starts, to.Commands);
        db.Refresh();
        return item;
    }

    internal EventCommand[] Resets(EventCommand[] done, List<KnownEffect> known)
    {
        var to = new CommandWriter(Database);
        bool Left(Func<EventCommand, bool> resets) => known.Exists(other => Does(other.Off, resets)) && !Does(done, resets);
        var (face, place) = EffectLook.Own(Database, "face");
        if (Left(c => c.Code == Cmd.HeroFace)) to.Face(face, place);
        if (Left(WalkingSpeed.Sets)) to.Walk(NormalSpeed);
        foreach (int picture in known.SelectMany(other => Runs(other.Off)).Where(c => c.Code == Cmd.ErasePicture).Select(c => c.Arg(0)).Distinct())
            if (Left(c => EffectLight.Erases(c, picture))) to.Add(Cmd.ErasePicture, picture);
        return to.Lines;
    }

    internal int UnequipEvent(NewRecords records, int making = 0)
    {
        var known = Known;
        int id = SharedEvent.Unequip.Of(records);
        foreach (var other in Enumerable.Reverse(known)) TurnOffIn(id, other.Parts.Equipped);
        if (making > 0) TurnOffIn(id, Test.On(making));
        var (own, place) = EffectLook.Own(Database, "character");
        var to = new CommandWriter(Database);
        if (!Does(Database.Commands(id), c => c.Code == Cmd.HeroSprite)) to.Look(own, place);
        to.Add(Resets(Database.Commands(id), known));
        if (to.Count > 0) Database.AddCommands(id, to.Lines);
        return id;
    }

    private void TurnOffIn(int commonEvent, Test equipped)
    {
        var list = Database.Commands(commonEvent);
        if (Does(list, c => EffectParts.Sets(c, equipped, on: false))) return;
        var to = new CommandWriter(Database);
        if (equipped.Exactly is var (variable, _)) to.Set(variable, 0);
        else to.Turn(equipped.OnSwitch, false);
        Database.SetCommands(commonEvent, CommandEdit.InsertAt(list, list is [{ Code: Cmd.Comment }, ..] ? CommandEdit.End(list, 0) : 0, 0, to.Lines));
    }

    internal void StartWith(KnownEffect known, EventCommand[] lines)
    {
        var on = known.Parts.Equipping;
        if (lines.Length > 0) Database.SetCommands(known.Effect.CommonEvent, CommandEdit.InsertAt(known.List, on.From, on.Depth, lines));
    }

    private void EndWith(NewRecords records, KnownEffect other, int equipped)
    {
        if (Does(other.On, c => EffectParts.Switches(c, equipped, on: false))) return;
        if (Unequipping(other.On, other.Parts.Equipped).FirstOrDefault() is > 0 and var shared) TurnOffIn(shared, Test.On(equipped));
        else
        {
            var to = new CommandWriter(Database);
            to.Call(UnequipEvent(records, equipped));
            StartWith(other, to.Lines);
        }
    }
}
