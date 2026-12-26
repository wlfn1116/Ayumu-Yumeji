namespace Ayumu_Yumeji.Lcf;

public sealed partial class RareEvent
{
    internal void Make(NewRecords records, MapChange change, EffectSystem system, IReadOnlySet<int>? only, bool again)
    {
        if (again) Plan = _start;
        Pages = Array.ConvertAll(Pages, page => page.Now(_rolling == null ? null : _roll));
        var db = records.Database;
        bool responds = To.Kind == RareKind.Responds, rolls = Chosen.Any();
        if (rolls && !again && db.VariableName(To.Variable).Length == 0) records.Name(switches: false, To.Variable, $"Roll for {Label}");
        var made = new RareRoll(To.Variable, Highest) { Grows = To.Grows, BetterChance = To.BetterChance, PerDream = To.PerDream && !responds, Tells = !To.EndsWhenUsed, HidesOnEntering = again && _roll!.HidesOnEntering };
        if (rolls && !To.Weighs)
        {
            if (To.Grows > 0) made.Misses = _roll is { Misses: > 0 } ? _roll.Misses : records.OwnVariable($"Misses for {Label}");
            if (To.End != RareEnd.Never) made.Done = Ended(records);
            made.Better = To.Better.Of(records, system);
        }
        made.Tells &= made.Done > 0;
        foreach (var page in Pages)
        {
            bool on = page.On && Takes(page);
            if (!on && page.Roll == null) continue;
            change.Edit(page.Event);
            (page.Page.Condition, page.Page.Commands) = (page.Condition, page.Whole(page.Own));
            if (on) Put(records, page, made, again);
        }
        Reset(db, change, made, rolls && !responds, only, again);
        if (rolls && !responds) Roll(db, change, made);
        else if (_rolling is var (ev, rolling))
            if (ev.Pages.Count == 1) change.Delete(ev);
            else change.Arrange(ev, [.. ev.Pages.Where(page => page != rolling)]);
    }

    private int Ended(NewRecords records)
    {
        string Name(Rare of) => $"{Label} {(of.EndsWhenUsed ? "used" : of.Kind == RareKind.Responds ? "responded" : "appeared")}";
        if (_roll is not { Done: > 0 and var known }) return records.OwnSwitch(Name(To));
        if (Name(To) != Name(Settings) && records.Database.SwitchName(known) == Name(Settings)) records.Name(switches: true, known, Name(To));
        return known;
    }

    private void Put(NewRecords records, RarePage page, RareRoll made, bool again)
    {
        var (db, own) = (records.Database, page.Page);
        if (To.Kind == RareKind.Responds)
        {
            int start = page.Roll != null && AsBefore ? page.From : Math.Max(page.From, new SetOffs(_map, db).In(page.Own));
            own.Commands = page.Whole([.. page.Own[..start], .. made.OnUse(db, page.Own[start..page.To], To.Runs), .. page.Own[page.To..]]);
            return;
        }
        var (from, to) = Shows(page);
        if (SwitchFor(page) is not var (known, name)) own.Condition = page.Condition.WithVariable(To.Variable, from);
        else
        {
            int shown = made.Shown.Find(other => (other.From, other.To) == (from, to)).Switch;
            if (shown == 0) made.Shown.Add(new(shown = known > 0 ? known : records.OwnSwitch(name), from, to));
            own.Condition = page.Condition.WithSwitch(shown);
        }
        bool asBefore = again || page.Roll != null && Settings.EndsWhenUsed;
        if (To.EndsWhenUsed && (page.Ends || !asBefore)) own.Commands = [.. page.Own[..page.From], CommandWriter.Turns(made.Done, true), .. page.Own[page.From..]];
    }

    private void Reset(Database db, MapChange change, RareRoll made, bool rolls, IReadOnlySet<int>? only, bool again)
    {
        var was = _rolling == null ? null : _roll!.Resets(db);
        EventCommand[] now = rolls ? made.Resets(db) : [];
        void Waking(int wakes, EventCommand[] reset, EventCommand[]? known)
        {
            if (wakes > 0) DreamEvents.BeforeWaking(db, wakes, reset, known, again);
        }
        void Leaving(EventCommand[] reset, EventCommand[]? known)
        {
            foreach (var ev in _map.Events.Values)
                foreach (var page in ev.Pages)
                    if (LeavingMap.Resets(page.Commands, _map.Id, reset, known, again) is { } commands)
                    {
                        change.Edit(ev);
                        page.Commands = commands;
                    }
            foreach (int id in db.CommonEvents.Keys)
                if (LeavingMap.Resets(db.Commands(id), _map.Id, only?.Contains(id) == false ? [] : reset, known, again) is { } commands) db.SetCommands(id, commands);
        }
        var (dreamed, dreams) = (was != null && Settings.PerDream, made.PerDream);
        bool stays = was != null && dreamed == dreams && (!dreams || Settings.Wakes == To.Wakes);
        if (was != null && !stays)
            if (dreamed) Waking(Settings.Wakes, [], was);
            else Leaving([], was);
        if (dreams) Waking(To.Wakes, now, stays ? was : null);
        else if (now.Length > 0 || stays) Leaving(now, stays ? was : null);
    }

    private void Roll(Database db, MapChange change, RareRoll made)
    {
        var rolling = _rolling;
        if (rolling is var (ev, _)) change.Edit(ev);
        else if (MapEdits.FreeSquare(_map) is var (x, y))
        {
            ev = change.Add(x, y, $"Roll for {MapEvent.DefaultName(Pages[0].Event.Id)}");
            rolling = (ev, ev.Pages[0]);
            ev.Pages[0].Trigger = EventPage.Parallel;
        }
        if (rolling is var (_, page)) page.Commands = made.OnEntering(db);
    }
}
