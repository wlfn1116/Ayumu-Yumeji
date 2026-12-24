namespace Ayumu_Yumeji.Lcf;

public sealed partial class CommandText
{
    public static string Name(PageFact fact) => fact switch
    {
        < PageFact.Graphic => "Condition",
        PageFact.Graphic => "Graphic",
        PageFact.Trigger => "Trigger",
        PageFact.Layer => "Priority",
        PageFact.MoveType => "Movement type",
        PageFact.MoveFrequency => "Frequency",
        PageFact.NoOverlap => "Forbid event overlap",
        PageFact.AnimationType => "Animation type",
        PageFact.MoveSpeed => "Movement speed",
        _ => "Other data",
    };

    public string Value(PageFact fact, EventPage page) => fact switch
    {
        < PageFact.Graphic => PageCondition(page.Condition with { Flags = page.Condition.Flags & 1 << (int)fact }),
        PageFact.Graphic => page.GraphicText() + $", {Words.Named(EventPage.DirectionNames, page.Direction)}, {Words.Named(EventPage.PatternNames, page.Pattern)}{(page.Translucent ? ", Transparent" : "")}",
        PageFact.Trigger => page.TriggerName,
        PageFact.Layer => page.LayerName,
        PageFact.MoveType when page.MoveType == EventPage.CustomRoute => $"{Words.Named(EventPage.MoveTypeNames, page.MoveType)}: {Route(page)}",
        PageFact.MoveType => Words.Named(EventPage.MoveTypeNames, page.MoveType),
        PageFact.MoveFrequency => page.MoveFrequency.ToString(),
        PageFact.NoOverlap => page.NoOverlap ? "Yes" : "No",
        PageFact.AnimationType => Words.Named(EventPage.AnimationNames, page.AnimationType),
        PageFact.MoveSpeed => Words.Named(EventPage.SpeedNames, page.MoveSpeed - 1),
        _ => "Different",
    };

    private string Route(EventPage page)
    {
        var route = page.Route(encoding);
        return string.Join(", ", new[] { RouteText(route.Steps), route.Repeats ? "Repeat action" : "", route.Skips ? "Skip if cannot move" : "" }.Where(part => part.Length > 0));
    }
}
