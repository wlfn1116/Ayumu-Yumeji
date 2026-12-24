using System.Text;

namespace Ayumu_Yumeji.Lcf;

internal static class PageMovement
{
    public static void MoveQuickly(this EventPage page, int how) => (page.MoveType, page.MoveFrequency) = (how, CommandWriter.Quickest);

    public static void StandStill(this EventPage page) => (page.MoveType, page.AnimationType) = (EventPage.Still, page.AnimationType switch
    {
        EventPage.Walking => EventPage.Standing, EventPage.Animated => EventPage.Inanimate, EventPage.Spinning => EventPage.FixedGraphic, var still => still,
    });

    public static void Stare(this EventPage page, Encoding encoding)
    {
        page.MoveQuickly(EventPage.CustomRoute);
        page.SetRoute(new MoveRoute { Steps = [new(MoveStep.FacePlayer)] }, encoding);
    }

    public static bool Follows(this EventPage page) =>
        page.MoveType == EventPage.Approaching || page.MoveType == EventPage.CustomRoute && page.Route(Encoding.Latin1).Steps.Exists(step => step.Code == MoveStep.TowardPlayer);

    public static Ability Shows(this EventPage page) =>
        page.UsesTile || page.Trigger >= EventPage.Autorun ? Ability.None
        : Array.Exists(page.Commands, c => c.Code == Cmd.EraseEvent) ? Ability.Kill
        : page.Follows() ? Ability.Call
        : page.MoveType == EventPage.Fleeing ? Ability.Scare
        : page.MoveType == EventPage.Still && page.AnimationType is EventPage.Standing or EventPage.Inanimate or EventPage.FixedGraphic ? Ability.Stop : Ability.None;
}
