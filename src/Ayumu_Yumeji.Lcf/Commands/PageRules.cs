namespace Ayumu_Yumeji.Lcf;

public interface IPageState
{
    bool Switch(int id);
    int Variable(int id);
    bool Held(int item);
    bool Held(int item, IReadOnlyList<int> party) => Held(item);
    bool Carries(int item);
    IReadOnlyList<int> Party { get; }
    bool InParty(int actor) => Party.Contains(actor);
    int TimerSeconds(int timer);
    SaveFile? Save => null;
}

public static class PageRules
{
    public static IPageState NewGame(int[] party, IReadOnlyDictionary<int, ActorInfo> actors, IReadOnlyDictionary<int, ItemInfo> items) =>
        new Fresh([.. party.Where(actors.ContainsKey)], actors, items);

    public static bool Holds(PageCondition c, IPageState state, bool is2003) =>
        ((c.Flags & PageCondition.UsesSwitchA) == 0 || state.Switch(c.SwitchA)) &&
        ((c.Flags & PageCondition.UsesSwitchB) == 0 || state.Switch(c.SwitchB)) &&
        ((c.Flags & PageCondition.UsesVariable) == 0 || Compares(c, state.Variable(c.Variable), is2003)) &&
        ((c.Flags & PageCondition.UsesItem) == 0 || state.Held(c.Item)) &&
        ((c.Flags & PageCondition.UsesActor) == 0 || state.InParty(c.Actor)) &&
        ((c.Flags & PageCondition.UsesTimer) == 0 || state.TimerSeconds(1) <= c.Timer) &&
        ((c.Flags & PageCondition.UsesTimer2) == 0 || !is2003 || state.TimerSeconds(2) <= c.Timer2);

    public static IEnumerable<(int Bit, NeedKind Kind, int Id)> Reads(PageCondition c, bool is2003)
    {
        if ((c.Flags & PageCondition.UsesSwitchA) != 0) yield return (PageCondition.UsesSwitchA, NeedKind.Switch, c.SwitchA);
        if ((c.Flags & PageCondition.UsesSwitchB) != 0) yield return (PageCondition.UsesSwitchB, NeedKind.Switch, c.SwitchB);
        if ((c.Flags & PageCondition.UsesVariable) != 0) yield return (PageCondition.UsesVariable, NeedKind.Variable, c.Variable);
        if ((c.Flags & PageCondition.UsesItem) != 0) yield return (PageCondition.UsesItem, NeedKind.Item, c.Item);
        if ((c.Flags & PageCondition.UsesActor) != 0) yield return (PageCondition.UsesActor, NeedKind.Actor, c.Actor);
        if ((c.Flags & PageCondition.UsesTimer) != 0) yield return (PageCondition.UsesTimer, NeedKind.Other, 1);
        if ((c.Flags & PageCondition.UsesTimer2) != 0 && is2003) yield return (PageCondition.UsesTimer2, NeedKind.Other, 2);
    }

    public static bool Implies(PageCondition c, PageCondition other, bool is2003)
    {
        var needs = Need.Of(c, is2003);
        return Array.TrueForAll(Need.Of(other, is2003), need => Array.Exists(needs, own => own.Implies(need))) &&
               ((other.Flags & PageCondition.UsesTimer) == 0 || c.Timer <= other.Timer) && ((other.Flags & PageCondition.UsesTimer2) == 0 || c.Timer2 <= other.Timer2);
    }

    public static int HiddenBy(IReadOnlyList<EventPage> pages, int at, bool is2003)
    {
        for (int later = at + 1; at >= 0 && later < pages.Count; later++)
            if (Implies(pages[at].Condition, pages[later].Condition, is2003)) return later;
        return -1;
    }

    public static EventPage? Active(MapEvent ev, IPageState state, bool is2003)
    {
        for (int i = ev.Pages.Count - 1; i >= 0; i--)
            if (Holds(ev.Pages[i].Condition, state, is2003)) return ev.Pages[i];
        return null;
    }

    private static bool Compares(PageCondition c, int value, bool is2003) => (is2003 ? c.Operator : 1) switch
    {
        0 => value == c.Value,
        1 => value >= c.Value,
        2 => value <= c.Value,
        3 => value > c.Value,
        4 => value < c.Value,
        5 => value != c.Value,
        _ => true,
    };

    private sealed class Fresh(int[] members, IReadOnlyDictionary<int, ActorInfo> actors, IReadOnlyDictionary<int, ItemInfo> items) : IPageState
    {
        public bool Switch(int id) => false;
        public int Variable(int id) => 0;
        public bool Held(int item) => Held(item, members);
        public bool Held(int item, IReadOnlyList<int> party) =>
            items.ContainsKey(item) && party.Any(id => actors.TryGetValue(id, out var actor) && Array.Exists(actor.Equipment, worn => worn == item));
        public bool Carries(int item) => false;
        public IReadOnlyList<int> Party => members;
        public int TimerSeconds(int timer) => 0;
    }
}
