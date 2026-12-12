namespace Ayumu_Yumeji.Lcf;

public static class PageRules
{
    public static bool Holds(PageCondition c, SaveFile? save, bool is2003)
    {
        if ((c.Flags & PageCondition.UsesSwitchA) != 0 && !(save?.Switch(c.SwitchA) ?? false)) return false;
        if ((c.Flags & PageCondition.UsesSwitchB) != 0 && !(save?.Switch(c.SwitchB) ?? false)) return false;
        if ((c.Flags & PageCondition.UsesVariable) != 0)
        {
            int value = save?.Variable(c.Variable) ?? 0;
            bool holds = (is2003 ? c.Operator : 1) switch
            {
                0 => value == c.Value,
                1 => value >= c.Value,
                2 => value <= c.Value,
                3 => value > c.Value,
                4 => value < c.Value,
                5 => value != c.Value,
                _ => value >= c.Value,
            };
            if (!holds) return false;
        }
        if ((c.Flags & PageCondition.UsesItem) != 0 && (save?.ItemCount(c.Item) ?? 0) <= 0) return false;
        if ((c.Flags & PageCondition.UsesActor) != 0 && !(save?.Party.Contains(c.Actor) ?? false)) return false;
        if ((c.Flags & (PageCondition.UsesTimer | PageCondition.UsesTimer2)) != 0) return false;
        return true;
    }

    public static EventPage? Active(MapEvent ev, SaveFile? save, bool is2003)
    {
        for (int i = ev.Pages.Count - 1; i >= 0; i--)
            if (Holds(ev.Pages[i].Condition, save, is2003)) return ev.Pages[i];
        return null;
    }
}
