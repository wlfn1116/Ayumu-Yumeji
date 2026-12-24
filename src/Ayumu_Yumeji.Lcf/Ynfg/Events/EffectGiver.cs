namespace Ayumu_Yumeji.Lcf;

public sealed class EffectGiver
{
    private readonly Map _map;
    private readonly int _x, _y;

    public int Item, Place, Animation;
    public string Graphic = "";
    public string? Text;
    public Sound Sound = Sound.None;
    public Test? Needs;
    public bool Stays, RaisesLevel = true;

    public EffectGiver(Game game, GameIndex? index, EffectSystem effects, Map map, int x, int y)
    {
        (_map, _x, _y) = (map, x, y);
        if (index == null || LastGiving(game, index, effects) is not { } page) return;
        EventCommand[] giving = [.. effects.Runs(page.Commands)];
        if (Array.Find(giving, c => c.Code == Cmd.PlaySound) is { } played) Sound = Sound.Of(played, game.Encoding);
        Animation = Array.Find(giving, c => c.Animates(MapEvent.Player))?.Arg(0) ?? 0;
        RaisesLevel = Array.Exists(giving, c => c.Code == Cmd.Level);
    }

    private static EventPage? LastGiving(Game game, GameIndex index, EffectSystem effects)
    {
        foreach (int item in effects.Effects.SelectMany(effect => effect.Items).Reverse())
            if ((index.Items.GetValueOrDefault(item) ?? []).LastOrDefault(use => use.GivesItem && use.At.Map > 0).At is { Map: > 0 } at && game.HasMap(at.Map))
                return game.LoadMap(at.Map).Events.GetValueOrDefault(at.Event)?.Page(at.Page);
        return null;
    }

    public List<EventChange> Make(EffectSystem effects, NewRecords records)
    {
        var db = records.Database;
        int[] items = effects.Of(Item)?.Items ?? [Item];
        int found = EffectCounter.FoundSwitch(records, items[0]);
        var change = new MapChange(_map);
        var ev = change.Add(_x, _y, $"Gives {db.ItemName(Item)}");
        var to = new CommandWriter(db);
        to.Play(Sound);
        to.Animate(Animation, wait: false);
        to.Say(Text ?? db.ItemName(Item));
        to.Give(Item);
        if (RaisesLevel) to.RaiseLevel();
        to.Turn(found, true);
        var giving = ev.Pages[0];
        (giving.CharSet, giving.CharIndex, giving.AnimationType, giving.Layer, giving.Commands) = (Graphic, Place, EventPage.FixedGraphic, EventPage.SameLayer, to.Commands);
        if (Needs is { } needs) giving.Condition = giving.Condition.With(needs);
        foreach (var taken in (IEnumerable<Test>)[.. GivenElsewhere(records, items, found) ? items.Select(Test.Has) : [], Test.On(found)])
        {
            var given = Stays ? giving.Clone() : new EventPage();
            (given.Condition, given.Commands) = (PageCondition.None.With(taken), EventCommand.Ended([]));
            change.Insert(ev, ev.Pages[^1], given);
        }
        return change.Done();
    }

    private static bool GivenElsewhere(NewRecords records, int[] items, int found)
    {
        static (int Map, int Event) Place(Use use) => (use.At.Map, use.At.Event);
        var remembering = records.Uses(index => index.Switches, found).Select(Place).ToHashSet();
        return items.SelectMany(item => records.Uses(index => index.Items, item)).Any(use => use.GivesItem && use.At.Map > 0 && !remembering.Contains(Place(use)));
    }
}
