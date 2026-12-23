namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectSystem
{
    private const int UsualSpeed = 4, FewestToShare = 8;

    private List<int>? _items, _withSwitch;

    public EffectSystem(Database db)
    {
        Database = db;
        Effects = Lcf.Effects.Find(db);
        var known = Known;
        Shared = [.. known.SelectMany(effect => Calls([.. effect.On, .. effect.Off])).CountBy(id => id)
                          .Where(called => called.Value == known.Count && known.Count >= FewestToShare || EndsMost(known, called.Key)).Select(called => called.Key)];
        NormalSpeed = known.Select(SpeedAfter).Where(speed => speed > 0)
                           .CountBy(speed => speed).OrderByDescending(speed => speed.Value).ThenBy(speed => Math.Abs(speed.Key - UsualSpeed)).Select(speed => speed.Key).FirstOrDefault(UsualSpeed);
    }

    public Database Database { get; }
    public List<Effect> Effects { get; }
    internal HashSet<int> Shared { get; }
    internal int NormalSpeed { get; }

    internal List<KnownEffect> Known => [.. Effects.Select(effect => KnownEffect.Of(Database, effect)).OfType<KnownEffect>()];

    private int SpeedAfter(KnownEffect known)
    {
        if (known.Parts.Unequipping is not { } off) return 0;
        var run = CommandRun.Equipping(Database, known.Effect);
        int before = run.Played.Count;
        run.Play(known.Effect.CommonEvent, known.List, off);
        return WalkingSpeed.After(run.Played.Skip(before).Select(played => played.Command));
    }

    internal Effect? Of(int item) => Effects.Find(effect => effect.Items.Contains(item));

    public int SwitchOf(int item) => Of(item) is { } effect && KnownEffect.Of(Database, effect) is { } known ? known.Parts.Equipped.OnSwitch : 0;

    public List<int> Items => _items ??= Effects.ConvertAll(effect => effect.Items[0]);

    public List<int> WithSwitch => _withSwitch ??= Items.FindAll(item => SwitchOf(item) > 0);

    private bool EndsMost(List<KnownEffect> known, int commonEvent) =>
        known.Count(effect => Does(Database.Commands(commonEvent), c => EffectParts.Sets(c, effect.Parts.Equipped, on: false))) * 2 >= known.Count;

    internal static int[] Calls(ReadOnlySpan<EventCommand> lines)
    {
        var called = new List<int>();
        foreach (var c in lines)
            if (c.Code == Cmd.CallEvent && c.Arg(0) == 0 && !called.Contains(c.Arg(1))) called.Add(c.Arg(1));
        return [.. called];
    }

    private IEnumerable<EventCommand> Runs(EventCommand[] lines, HashSet<int>? seen = null)
    {
        seen ??= [];
        foreach (var c in lines)
        {
            yield return c;
            if (c.Code == Cmd.CallEvent && c.Arg(0) == 0 && seen.Add(c.Arg(1)))
                foreach (var called in Runs(Database.Commands(c.Arg(1)), seen)) yield return called;
        }
    }

    internal bool Does(EventCommand[] lines, Func<EventCommand, bool> what) => Runs(lines).Any(what);

    internal IEnumerable<int> Unequipping(EventCommand[] on, Test equipped) => Calls(on).Where(id => Does(Database.Commands(id), c => EffectParts.Sets(c, equipped, on: false)));
}
