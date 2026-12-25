namespace Ayumu_Yumeji.Lcf;

internal sealed class EffectActions
{
    private readonly EffectSystem _system;
    private readonly Dictionary<int, HashSet<int>> _events = [], _switches = [];

    public EffectActions(EffectSystem system, HashSet<int> equipped)
    {
        _system = system;
        var started = Effects.Started(system.Database);
        foreach (int id in equipped) Follow(id, id);

        void Follow(int effect, int from)
        {
            foreach (var common in started[from])
                if (Owners(_events, common.Id).Add(effect))
                    foreach (int turned in common.Commands.SelectMany(TurnedOn))
                        if (!equipped.Contains(turned) && Owners(_switches, turned).Add(effect)) Follow(effect, turned);
        }
    }

    private static HashSet<int> Owners(Dictionary<int, HashSet<int>> of, int id) => of.TryGetValue(id, out var owners) ? owners : of[id] = [];

    internal static IEnumerable<int> TurnedOn(EventCommand c) => c.Code switch
    {
        Cmd.Switch when c.Arg(0) == 0 && !c.TurnsOff => [c.Arg(1)],
        Cmd.MoveEvent => MoveRoute.Switches(c).Where(step => step.Code == MoveStep.SwitchOn).Select(step => step.A),
        _ => [],
    };

    public IEnumerable<int> Switches => _switches.Keys;

    public IEnumerable<int> EventsOf(int effect) => _events.Where(run => run.Value.Contains(effect) && run.Value.Count == 1).Select(run => run.Key);

    public IEnumerable<int> SwitchesOf(int effect) =>
        _switches.Where(turned => turned.Value.Contains(effect) && (turned.Value.Count == 1 || _system.Abilities.Of(turned.Key) != Ability.None)).Select(turned => turned.Key);
}
