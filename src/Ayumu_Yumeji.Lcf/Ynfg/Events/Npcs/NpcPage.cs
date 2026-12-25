namespace Ayumu_Yumeji.Lcf;

internal enum NpcRole { Attacked, Alarmed, AlarmedAttacked, Chasing, ChasingAttacked, Reacting }

public sealed class NpcPage : IHasSettings<Npc>
{
    private const int CalmFrequency = 3;

    private readonly Dictionary<(NpcRole Role, int Switch), EventPage> _found = [];
    private readonly Dictionary<(NpcRole Role, int Switch), Killing> _killings = [];
    private readonly Dictionary<EventPage, int> _setsOff = [];

    internal NpcPage(NpcEvents all, NpcEvent npc, EventPage page)
    {
        var (db, marks, abilities) = (all.Database, npc.Marks, all.Abilities);
        (Event, Page, At) = (npc.Event, page, (npc.Event.Id, page.Number));
        Settings = new Npc { Death = all.Habits.Usual.Death with { }, Chase = all.Habits.Usual.Chase with { } };
        _setsOff[page] = all.SetsOff(page.Commands);
        EventCommand[] After(EventPage of) => of.Commands[_setsOff[of]..];
        Killing Strike(EventPage of)
        {
            var strike = new Killing(db, After(of), marks, all.Habits.Calls);
            return strike.Kills || strike.Provokes || _setsOff[of] == 0 ? strike : new Killing(db, of.Commands[--_setsOff[of]..], marks, all.Habits.Calls);
        }
        foreach (var (found, switches) in npc.Later(page))
        {
            bool alarmed = switches.Contains(marks.Alarm), chased = switches.Contains(marks.Chases);
            int key = Array.Find(switches, id => id != marks.Alarm && id != marks.Chases);
            var ability = abilities.Of(key);
            NpcRole? role = (switches.Length, alarmed, chased, ability) switch
            {
                (1, true, _, _) => NpcRole.Alarmed, (1, _, true, _) => NpcRole.Chasing, (1, _, _, Ability.Kill) => NpcRole.Attacked,
                (2, true, false, Ability.Kill) => NpcRole.AlarmedAttacked, (2, false, true, Ability.Kill) => NpcRole.ChasingAttacked,
                (1, _, _, Ability.Hide or Ability.Scare or Ability.Call or Ability.Stop) => NpcRole.Reacting, _ => null,
            };
            if (role is not { } plays || !_found.TryAdd((plays, key), found)) continue;
            _setsOff[found] = all.SetsOff(found.Commands);
            if (plays == NpcRole.Reacting) Settings.Let(ability, true);
            else if (ability == Ability.Kill) _killings[(plays, key)] = Strike(found);
        }

        var chasing = Found(NpcRole.Chasing);
        if (chasing != null && npc.Watcher?.Ends.Exists(test => abilities.Of(test.OnSwitch) == Ability.Hide) == true) Settings.Let(Ability.Hide, true);
        bool chases = chasing == null && page.Trigger == EventPage.EventTouch && page.Layer == EventPage.SameLayer && page.Follows();
        Settings.Kind = chases ? NpcKind.Aggressive : chasing == null ? NpcKind.Normal : npc.Docile || Provokes ? NpcKind.Docile : NpcKind.Aggressive;
        if (chasing != null) Settings.Chase = Watched(all, npc, Settings.Chase);
        var commands = After(page);
        if (chases)
        {
            EventPage? Reacting(Ability ability) => abilities.Known(ability).Select(id => Found(NpcRole.Reacting, id)).FirstOrDefault(found => found != null);
            var (hides, stops) = (Reacting(Ability.Hide), Reacting(Ability.Stop));
            var held = ((EventPage?[])[hides, stops]).OfType<EventPage>().Select(After).ToArray();
            (Settings.Chase, Own) = Settings.Chase.Read(db, commands, Array.Find(held, own => own.Length > 1), 0);
            Calm = page.Clone();
            bool silent = held is [{ Length: <= 1 }, ..] && Own.Length > 1;
            (Calm.Trigger, Calm.MoveType, Calm.MoveFrequency) = (silent ? EventPage.PlayerTouch : EventPage.ActionButton, EventPage.Wandering, stops?.MoveFrequency ?? CalmFrequency);
            if ((hides ?? stops ?? Reacting(Ability.Scare) ?? Reacting(Ability.Call)) is { } calm) (Calm.MoveSpeed, Calm.Layer) = (calm.MoveSpeed, calm.Layer);
            if (hides != null)
            {
                (Calm.MoveType, Calm.MoveFrequency) = (hides.MoveType, hides.MoveFrequency);
                Calm.TakeRoute(hides);
            }
            (Settings.Chase.Speed, Settings.Chase.Frequency) = (page.MoveSpeed == Calm.MoveSpeed ? 0 : page.MoveSpeed, page.MoveFrequency);
        }
        else
        {
            (Settings.Talk, Own) = NpcTalk.In(db, commands);
            Calm = page.Clone();
            if (chasing != null)
            {
                (Settings.Chase, _) = Settings.Chase.Read(db, After(chasing), Own, marks.Hostile);
                (Settings.Chase.Speed, Settings.Chase.Frequency) = (chasing.MoveSpeed == page.MoveSpeed ? 0 : chasing.MoveSpeed, chasing.MoveFrequency);
            }
        }
        var sees = Found(NpcRole.Alarmed);
        if (sees != null && Settings.Kind == NpcKind.Normal) Settings.Seeing = sees.MoveType == EventPage.Fleeing ? NpcWitness.RunsAway : NpcWitness.Stares;
        bool? Flees(NpcRole role, EventPage usual) =>
            (usual.MoveType, usual.MoveFrequency) != (EventPage.Fleeing, CommandWriter.Quickest) && _killings.Where(killing => killing.Key.Role == role && killing.Value.Kills).Select(killing => _found[killing.Key]).ToArray() is { Length: > 0 } killed
                ? Array.Exists(killed, fleeing => fleeing.MoveType == EventPage.Fleeing && (fleeing.MoveType, fleeing.MoveFrequency) != (usual.MoveType, usual.MoveFrequency)) : null;
        Settings.FearsWeapons = Settings.Kind == NpcKind.Normal && (Flees(NpcRole.Attacked, page) ?? (sees != null ? Flees(NpcRole.AlarmedAttacked, sees) : null)) == true;
        ReadDeath(npc);
    }

    public MapEvent Event { get; }
    public EventPage Page { get; }
    public (int Event, int Page) At { get; }
    public Npc Settings { get; }
    public bool Made => Settings.Kind != NpcKind.Normal || Recognized.Any();

    internal EventCommand[] Own { get; }
    internal EventPage Calm { get; }
    internal bool Provokes => _killings.Values.Any(killing => killing.Provokes);
    internal IEnumerable<EventPage> Recognized => _found.Where(found => !_killings.TryGetValue(found.Key, out var killing) || killing.Kills || killing.Provokes).Select(found => found.Value);

    internal EventPage? Found(NpcRole role, int key = 0) => _found.GetValueOrDefault((role, key));

    internal EventCommand[] SettingOff(EventPage page) => page.Commands[.._setsOff.GetValueOrDefault(page)];

    internal Killing? Killing(NpcRole role, int armed) => _killings.GetValueOrDefault((role, armed)) ?? _killings.OrderBy(killing => killing.Value.Provokes).FirstOrDefault(killing => killing.Key.Switch == armed).Value;

    public bool ActsOnTouch => Page.Trigger is EventPage.PlayerTouch or EventPage.EventTouch && EventCommand.Body(Own).Count > 0;

    public int SwitchesNeeded(Npc to) => to.SwitchesNeeded(Calm);

    public bool HasRoom(Npc to) => Page.Condition.Switches.Length + SwitchesNeeded(to) <= 2;

    public bool HidesFrom(Npc to) => to.Watched || to.Hides(Calm);

    public bool Holds(Setting<Npc> setting) => Made || NpcSettings.Talking.Contains(setting);

    public Npc Wanted(Npc shown, Predicate<Setting<Npc>> touched)
    {
        var wanted = Settings.Copy();
        void Take(IEnumerable<Setting<Npc>> settings)
        {
            foreach (var setting in settings) setting.Take(wanted, shown);
        }
        Take(NpcSettings.All.Where(setting => touched(setting) || !Holds(setting)));
        if (!Made) return wanted;
        if (wanted.Chases && !Settings.Chases) Take([NpcSettings.Start, NpcSettings.After, .. NpcSettings.Chased, .. NpcSettings.Caught]);
        if (wanted.Dies && !Settings.Dies) Take(NpcSettings.Dying);
        if (wanted.Struck && !Settings.Struck) Take(NpcSettings.Struck);
        return wanted;
    }

    private static Chase Watched(NpcEvents all, NpcEvent npc, Chase usual)
    {
        var chase = usual with { Apart = true, After = npc.After };
        if (npc.Watcher is not { } watcher) return chase with { Notices = ChaseNotices.Near };
        var stops = watcher.Ends.FindIndex(test => test != Test.Off(npc.Marks.Hostile) && test != Test.Off(npc.Marks.Alarm) && test != Test.On(npc.Marks.Dead) && all.Abilities.Of(test.OnSwitch) != Ability.Hide);
        return chase with
        {
            Notices = watcher.Notices, Distance = watcher.Near > 0 ? watcher.Near : usual.Distance, Facing = watcher.Facing, Keeps = watcher.Keeps, Noticing = watcher.Noticing,
            Stops = stops < 0 ? default : EventCondition.In(all.System, all.Database, watcher.Ends[stops]),
        };
    }

    private void ReadDeath(NpcEvent npc)
    {
        var strikes = _killings.Where(killing => killing.Value.Kills || killing.Value.Provokes).OrderBy(killing => killing.Value.Provokes).Select(killing => killing.Value).FirstOrDefault();
        if (strikes == null) return;
        var death = Settings.Death;
        (death.Animation, death.Sound) = (strikes.Death.Animation, strikes.Death.Sound);
        if (!strikes.Kills) return;
        Settings.Let(Ability.Kill, true);
        (death.Money, death.Runs) = (strikes.Death.Money, strikes.Death.Runs);
        if (death.Money > 0) (death.OneIn, death.MoneyAnimation) = (strikes.Death.OneIn, strikes.Death.MoneyAnimation);
        if (_killings.Values.All(killing => killing.Dead == 0)) return;
        (death.Stays, death.Wakes) = (npc.Stays, npc.Stays == StaysDead.ThisDream ? npc.Revives : death.Wakes);
        if (npc.Body is { } body) (death.Body, death.BodyPlace) = (body.CharSet, body.CharIndex);
    }
}
