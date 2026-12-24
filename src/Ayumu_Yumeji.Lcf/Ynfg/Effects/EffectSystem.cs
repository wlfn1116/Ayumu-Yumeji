namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectSystem
{
    private const int UsualSpeed = 4, FewestToShare = 8;

    private readonly GameIndex? _index;
    private List<int>? _items, _withSwitch;
    private List<Effect>? _combined;
    private EffectActions? _actions;
    private Abilities? _abilities;
    private ILookup<Ability, int>? _withAbility;

    public EffectSystem(Database db, GameIndex? index = null)
    {
        (Database, _index) = (db, index);
        Effects = Lcf.Effects.Find(db);
        var known = Known;
        Shared = [.. known.SelectMany(effect => Calls([.. effect.On, .. effect.Off])).CountBy(id => id)
                          .Where(called => called.Value == known.Count && known.Count >= FewestToShare || EndsMost(known, called.Key)).Select(called => called.Key)];
        Walking = SharedEvent.Walk.In(db);
        KnownSpeed = WalkingSpeed.After(Runs(db.Commands(Walking))) is > 0 and var set ? set : known.Select(SpeedAfter).Where(speed => speed > 0)
                           .CountBy(speed => speed).OrderByDescending(speed => speed.Value).ThenBy(speed => Math.Abs(speed.Key - UsualSpeed)).Select(speed => speed.Key).FirstOrDefault();
    }

    public Database Database { get; }
    public List<Effect> Effects { get; }
    internal HashSet<int> Shared { get; }
    internal int Walking { get; }
    internal int KnownSpeed { get; }
    internal int NormalSpeed => KnownSpeed > 0 ? KnownSpeed : UsualSpeed;

    internal List<KnownEffect> Known => [.. Effects.Select(effect => KnownEffect.Of(Database, effect)).OfType<KnownEffect>()];

    internal void WalkNormally(CommandWriter to)
    {
        if (Walking > 0) to.Call(Walking);
        else to.Walk(NormalSpeed);
    }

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

    public List<Effect> Combined => _combined ??= Lcf.Effects.Combined(Database, Known);

    private HashSet<int> Equipped => [.. Known.Select(effect => effect.Parts.Equipped.OnSwitch).Where(id => id > 0)];

    internal EffectActions Actions => _actions ??= new(this, Equipped);

    public Abilities Abilities => _abilities ??= new(Database, _index, Equipped, Actions.Switches);

    public ILookup<Ability, int> WithAbility => _withAbility ??=
        Effects.SelectMany(effect => new EffectDetails(this, effect).Abilities.Select(ability => (Ability: ability, Item: effect.Items[0]))).ToLookup(does => does.Ability, does => does.Item);

    private bool EndsMost(List<KnownEffect> known, int commonEvent) =>
        known.Count(effect => Does(Database.Commands(commonEvent), c => EffectParts.Sets(c, effect.Parts.Equipped, on: false))) * 2 >= known.Count;

    internal static int[] Calls(ReadOnlySpan<EventCommand> lines)
    {
        var called = new List<int>();
        foreach (var c in lines)
            if (c.Code == Cmd.CallEvent && c.Arg(0) == 0 && !called.Contains(c.Arg(1))) called.Add(c.Arg(1));
        return [.. called];
    }

    internal IEnumerable<EventCommand> Runs(EventCommand[] lines, HashSet<int>? seen = null)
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
