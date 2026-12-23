namespace Ayumu_Yumeji.Lcf;

public enum EndingScene { Own, Door, Jump }

public enum AfterEnding { Title, WakeUp, Transfer, Here }

public readonly record struct CreditsPicture(string Name, int Height);

public sealed partial class Ending(Map map, int x, int y, MapEvent? on = null)
{
    public EventPage? Page;
    public string Name = "Ending", Graphic = "", Refusal = "", Look = "", Face = "";
    public int Place, Trigger = EventPage.ActionButton, Wakes, LookPlace, FacePlace, JumpsTo = MoveStep.Forward;
    public bool Hidden = true, LosesEffects;
    public EndingScene Scene;
    public AfterEnding After;
    public Sound Music = Sound.None;
    public List<Test> Needs = [];
    public List<CreditsPicture> Credits = [];
    public (int Map, int X, int Y) To;

    public (EventPage Page, int Line) Written { get; private set; }

    public string? Problem =>
        Name.Length == 0 ? "The ending needs a name."
        : Page is { Condition.TakesSwitch: false } ? "This page already needs two switches, so it can't get one for the ending."
        : After == AfterEnding.WakeUp && Wakes == 0 ? "Pick the common event that wakes the player up."
        : After == AfterEnding.Transfer && To.Map == 0 ? "Pick where the player goes." : null;
}
