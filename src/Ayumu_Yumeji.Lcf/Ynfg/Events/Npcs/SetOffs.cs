namespace Ayumu_Yumeji.Lcf;

internal sealed class SetOffs
{
    private readonly Database _db;
    private readonly int[] _turned;

    public SetOffs(Map map, Database db)
    {
        _db = db;
        Watchers = [.. map.Events.Values.Select(ev => Watcher.In(map, ev, db.Encoding)).OfType<Watcher>()];
        Rolls = [.. RareRoll.On(map).Select(rolling => rolling.Roll)];
        _turned = [.. Watchers.SelectMany(watcher => watcher.Guards).Select(guard => guard.Switch), .. Rolls.Where(roll => roll is { Done: > 0, Tells: false }).Select(roll => roll.Done)];
    }

    public List<Watcher> Watchers { get; }
    public RareRoll[] Rolls { get; }

    public int In(EventCommand[] commands) => Math.Max(Array.FindIndex(commands, c => !Array.Exists(_turned, id => EffectParts.Switches(c, id, on: true)) && !Angers(c)), 0);

    private bool Angers(EventCommand c) => c.Code == Cmd.Switch && EffectParts.Switches(c, c.Arg(1), on: true) && NpcMarks.Named(_db.SwitchName(c.Arg(1)), NpcMarks.Angry);
}
