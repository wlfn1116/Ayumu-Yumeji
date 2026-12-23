namespace Ayumu_Yumeji.Lcf;

public sealed class EffectGiver(Map map, int x, int y)
{
    public int Item, Place;
    public string Graphic = "", Text = "";
    public Sound Sound = Sound.None;
    public Test? Needs;
    public bool Stays;

    public List<EventChange> Make(EffectSystem effects)
    {
        var db = effects.Database;
        var change = new MapChange(map);
        var ev = change.Add(x, y, $"Gives {db.ItemName(Item)}");
        var to = new CommandWriter(db);
        to.Give(Item);
        to.Play(Sound);
        to.Say(Text);
        var giving = ev.Pages[0];
        (giving.CharSet, giving.CharIndex, giving.Layer, giving.Commands) = (Graphic, Place, EventPage.SameLayer, to.Commands);
        if (Needs is { } needs) giving.Condition = giving.Condition.With(needs);
        foreach (int item in effects.Of(Item)?.Items ?? [Item])
        {
            var given = Stays ? giving.Clone() : new EventPage();
            (given.Condition, given.Commands) = (PageCondition.None.With(Test.Has(item)), EventCommand.Ended([]));
            change.Insert(ev, ev.Pages[^1], given);
        }
        return change.Done();
    }
}
