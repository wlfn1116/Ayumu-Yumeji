using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private const string NoPages = "The event has no pages.";

    private EventDialog? _making;
    private (RareDialog Rare, NpcDialog Npc)? _asMade;

    private void MakeItems(Map map, MapEvent? ev)
    {
        bool events = work.Settings.Experiment("rare_and_chaser");
        if (events && ev != null)
        {
            List<MapEvent> chosen = _chosen.Count > 1 ? Chosen(map) : [ev];
            bool pages = ev.Pages.Count > 0, any = chosen.Exists(one => one.Pages.Count > 0), several = chosen.Count > 1;
            if (any && !Locked && _asMade == null && work.FullIndex is { } index)
            {
                var live = work.NewRecords(index);
                _asMade = (new RareDialog(work, map, chosen, live), new NpcDialog(work, map, chosen, live));
            }
            if (MakeItem($"{_asMade?.Rare.Title ?? RareDialog.TitleFor(several)}...###make_rare", "Lets chance decide when the event appears or what it does.", any)) _making = _asMade?.Rare;
            if (MakeItem($"{_asMade?.Npc.Title ?? NpcDialog.TitleFor(several)}...###make_npc", "You pick how it answers, what effects can do to it, and if it chases the player.", any)) _making = _asMade?.Npc;
            if (MakeItem("Make the event react...", $"Changes what the event does while a switch is ON{(work.EffectsOn ? ", an item is held, or an effect is equipped" : " or an item is held")}.", pages))
                _making = new ReactionDialog(work, map, ev, Shown(ev), work.EffectsOn ? work.EffectSystem.WithSwitch.FirstOrDefault() : 0);
            if (MakeItem("Make the event an ending...", "You pick what the player needs for it, the credits, and what comes afterwards.", pages)) _making = new EndingDialog(work, map, ev, Shown(ev));
        }
        if (ev != null) return;
        if (events && MakeItem("New ending...", "Makes an event here that starts an ending. You pick what the player needs for it, the credits, and what comes afterwards."))
            _making = new EndingDialog(work, map, _menuTile.X, _menuTile.Y);
        if (work.EffectsOn && work.EffectSystem.Items is [var first, ..] && MakeItem("New event that gives an effect...", "Makes an event here that gives the player an effect."))
            _making = new GiverDialog(work, map, _menuTile.X, _menuTile.Y, first);
    }

    private EventPage Shown(MapEvent ev) => ShownPage(ev, PageRules.Active(ev, work.Pages, work.Game!.Database.Is2003));

    private bool MakeItem(string label, string help, bool pages = true)
    {
        bool read = work.FullIndex != null, pressed = ImGui.MenuItem(label, "", false, !Locked && read && pages);
        Tip(!read ? work.MapsUnread : pages ? help : NoPages, disabled: true);
        return pressed;
    }

    private void AskEffect(Map map, EffectAsk asked)
    {
        var (item, target, x, y) = asked;
        if (target != map.Id) return;
        if (EventsAt(map, (x, y)).FirstOrDefault() is not { } here) _making = new GiverDialog(work, map, x, y, item);
        else
        {
            Select(here.Id);
            if (here.Pages.Count > 0) _making = new ReactionDialog(work, map, here, Shown(here), item);
        }
    }

    private void Make(Game game, Map map, EventDialog making, EventPlan plan)
    {
        if (Locked || !plan.ChangesRecords && plan.Events.Count == 0) return;
        var db = game.Database;
        List<RecordEdit> edits = [];
        try
        {
            if (plan.Events.Count > 0) edits = work.Edits.Apart(db, () => making.Apply(plan));
            else work.Edits.Do(db, () => making.Apply(plan));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not finish {making.Making}: {ex.Message}");
            return;
        }
        if (plan.ChangesRecords)
        {
            db.Refresh();
            work.GameChanged();
        }
        if (plan.Events.Count > 0) Record(making.Making, plan.Events, edits);
        if (plan.Events.Where(change => ReferenceEquals(change.Map, map)).ToList() is [{ Before: null } made]) Select(made.Id);
        if (making.Opens is var (page, line)) (_selectedPage, _markLine) = (page, line);
        string Said(string what, PlanStep step) => plan.Places.Where(place => place.Step == step).Select(place => place.Label).ToList() is { Count: > 0 } places ? $" {what}: {Words.Listed(places)}." : "";
        work.Log.Log($"Finished {making.Making}.{Said("New", PlanStep.Added)}{Said("Changed", PlanStep.Changed)}{Said("Deleted", PlanStep.Removed)}");
        work.WarnOutside(plan.Outside, making.Making);
    }
}
