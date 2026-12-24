namespace Ayumu_Yumeji.Lcf;

public enum PageFact { SwitchA, SwitchB, Variable, Item, Actor, Timer, Timer2, Graphic, Trigger, Layer, MoveType, MoveFrequency, NoOverlap, AnimationType, MoveSpeed, Other }

public static class PageFacts
{
    internal const int Conditions = (int)PageFact.Graphic;

    public static PageFact[] Between(EventPage a, EventPage b) => Array.FindAll(Enum.GetValues<PageFact>(), fact => !Value(a, fact).Equals(Value(b, fact)));

    internal static IReadOnlyList<(string Key, object Value)> Of(EventPage page) => [.. Enum.GetValues<PageFact>().Select(fact => (fact.ToString(), Value(page, fact)))];

    private static object Value(EventPage page, PageFact fact)
    {
        var c = page.Condition;
        bool Uses(int flag) => (c.Flags & flag) != 0;
        return fact switch
        {
            PageFact.SwitchA => Uses(PageCondition.UsesSwitchA) ? c.SwitchA : -1,
            PageFact.SwitchB => Uses(PageCondition.UsesSwitchB) ? c.SwitchB : -1,
            PageFact.Variable => Uses(PageCondition.UsesVariable) ? (c.Variable, c.Operator, c.Value) : (-1, 0, 0),
            PageFact.Item => Uses(PageCondition.UsesItem) ? c.Item : -1,
            PageFact.Actor => Uses(PageCondition.UsesActor) ? c.Actor : -1,
            PageFact.Timer => Uses(PageCondition.UsesTimer) ? c.Timer : -1,
            PageFact.Timer2 => Uses(PageCondition.UsesTimer2) ? c.Timer2 : -1,
            PageFact.Graphic => (page.CharSet, page.CharIndex, page.Direction, page.Pattern, page.Translucent),
            PageFact.Trigger => page.Trigger,
            PageFact.Layer => page.Layer,
            PageFact.MoveType => (page.MoveType, page.MoveType == EventPage.CustomRoute ? Convert.ToBase64String(page.RouteContents()) : ""),
            PageFact.MoveFrequency => page.MoveFrequency,
            PageFact.NoOverlap => page.NoOverlap,
            PageFact.AnimationType => page.AnimationType,
            PageFact.MoveSpeed => page.MoveSpeed,
            _ => (c.Flags & ~PageCondition.All, Convert.ToBase64String(LcfIO.StructBytes(page.Rest))),
        };
    }

    internal static void Copy(EventPage from, EventPage to, PageFact fact)
    {
        var (take, c) = (from.Condition, to.Condition);
        PageCondition With(int flag, PageCondition now) => now with { Flags = c.Flags & ~flag | take.Flags & flag };
        switch (fact)
        {
            case PageFact.SwitchA: to.Condition = With(PageCondition.UsesSwitchA, c with { SwitchA = take.SwitchA }); break;
            case PageFact.SwitchB: to.Condition = With(PageCondition.UsesSwitchB, c with { SwitchB = take.SwitchB }); break;
            case PageFact.Variable: to.Condition = With(PageCondition.UsesVariable, c with { Variable = take.Variable, Operator = take.Operator, Value = take.Value }); break;
            case PageFact.Item: to.Condition = With(PageCondition.UsesItem, c with { Item = take.Item }); break;
            case PageFact.Actor: to.Condition = With(PageCondition.UsesActor, c with { Actor = take.Actor }); break;
            case PageFact.Timer: to.Condition = With(PageCondition.UsesTimer, c with { Timer = take.Timer }); break;
            case PageFact.Timer2: to.Condition = With(PageCondition.UsesTimer2, c with { Timer2 = take.Timer2 }); break;
            case PageFact.Graphic:
                (to.CharSet, to.CharIndex, to.Direction, to.Pattern, to.Translucent) = (from.CharSet, from.CharIndex, from.Direction, from.Pattern, from.Translucent);
                break;
            case PageFact.Trigger: to.Trigger = from.Trigger; break;
            case PageFact.Layer: to.Layer = from.Layer; break;
            case PageFact.MoveType:
                to.MoveType = from.MoveType;
                to.TakeRoute(from);
                break;
            case PageFact.MoveFrequency: to.MoveFrequency = from.MoveFrequency; break;
            case PageFact.NoOverlap: to.NoOverlap = from.NoOverlap; break;
            case PageFact.AnimationType: to.AnimationType = from.AnimationType; break;
            case PageFact.MoveSpeed: to.MoveSpeed = from.MoveSpeed; break;
            case PageFact.Other:
                to.Condition = With(~PageCondition.All, c);
                to.TakeRest(from);
                break;
        }
    }
}
