using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class EffectsTab
{
    private const uint GivenField = 1, ReactionField = 2;

    private readonly PlacePicker _places = new();
    private int _commandsOf;
    private List<CommandPlace> _given = [], _reactions = [];
    private (EffectSystem? System, (int Item, int With) Effect) _usesOf;

    private void DrawCommands(Database db, EffectDetails details)
    {
        if (!details.CommonEvents.Contains(_commandsOf)) _commandsOf = details.CommonEvents[0];
        const string Open = "Open";
        ImGui.SetNextItemWidth(-(ButtonWidth(Open) + InnerGap));
        if (FittedCombo("##common_event", work.Label(_commandsOf, db.CommonEventName(_commandsOf))))
        {
            foreach (int id in details.CommonEvents)
                if (ComboRow(work.Label(id, db.CommonEventName(id)), id == _commandsOf)) _commandsOf = id;
            ImGui.EndCombo();
        }
        ImGui.SameLine(0, InnerGap);
        if (ImGui.Button(Open)) work.OpenRecord(DbSections.CommonEvents, _commandsOf);
        Tip("Opens the common event on the Database tab.");
        if (!db.Table(DbSections.CommonEvents).TryGetValue(_commandsOf, out var record)) return;
        if (_form.DrawCommands(LcfSchema.Struct("CommonEvent").Field("event_commands")!, record, _commandsOf, Rest(Em(6f), 1))) db.Touch(DbSections.CommonEvents);
    }

    private void TakePlaces(Game game, Effect effect)
    {
        foreach (uint field in (ReadOnlySpan<uint>)[GivenField, ReactionField])
            if (_places.Took(field, out int map, out int x, out int y) && map > 0)
            {
                work.Asks.Put(new EffectAsk(effect.Items[0], map, x, y));
                work.OpenMap(new MapTarget(map, x, y));
            }
        _places.Draw(game, work);
    }

    private void FindUses(Database db, Effect effect, EffectDetails details)
    {
        if (_usesOf == _detailsOf) return;
        if (_usesOf.Effect != effect.Key) _commandsOf = 0;
        _usesOf = _detailsOf;
        IEnumerable<Use> Standing(IReadOnlyDictionary<int, List<Use>>? of, int id) =>
            (of?.GetValueOrDefault(id) ?? []).Where(use => !use.At.InCommonEvent || db.CommonEvents.GetValueOrDefault(use.At.Event)?.Commands.Length > 0);
        HashSet<int> own = [.. details.CommonEvents, .. EffectCounter.EventsIn(db), .. GameWeather.EventsIn(db)];
        bool Reacts(Use use) => use.Kind is UseKind.Read or UseKind.PageCondition && !(use.At.InCommonEvent && own.Contains(use.At.Event));
        IEnumerable<CommandPlace> Checking(int equipped) => Standing(work.Index?.Switches, equipped).Where(Reacts).Select(use => use.At).Distinct();
        IEnumerable<CommandPlace> CheckingBoth((int Item, int With) way)
        {
            var second = Checking(work.EffectSystem.SwitchOf(way.With)).ToHashSet();
            return Checking(work.EffectSystem.SwitchOf(way.Item)).Where(at => second.Contains(at) || second.Contains(at with { Line = at.Line + 1 }) || second.Contains(at with { Line = at.Line - 1 }));
        }
        if (effect.With != null)
        {
            _reactions = [.. CheckingBoth(effect.Key).Order()];
            return;
        }
        var uses = effect.Items.SelectMany(id => Standing(work.Index?.Items, id).Select(use => (Item: id, Use: use))).ToLookup(own => (own.Use.At.Map, own.Use.At.Event));
        bool Swaps(IEnumerable<(int Item, Use Use)> here) => here.Any(lost => lost.Use.TakesItem && here.Any(given => given.Use.GivesItem && given.Item != lost.Item));
        List<Use> items = [.. uses.Where(here => !Swaps(here)).SelectMany(here => here).Select(own => own.Use)];
        _given = [.. items.Where(use => use.GivesItem).Select(use => use.At).Distinct()];
        var givers = _given.Select(at => (at.Map, at.Event)).ToHashSet();
        items.RemoveAll(use => use.Kind == UseKind.PageCondition && givers.Contains((use.At.Map, use.At.Event)));
        var weather = details.Weather is { Weather: { Type: > 0 } falls } ? GameWeather.SwitchesFor(work.EffectSystem, falls) : [];
        var both = effect.MadeOf is { } way ? CheckingBoth(way.Key) : [];
        _reactions = [.. items.Where(Reacts).Select(use => use.At).Concat(details.Switches.Concat(weather).SelectMany(Checking)).Concat(both).Distinct().Order()];
    }

    private void NewPlace(string button, string help, uint field, bool enabled)
    {
        ImGui.BeginDisabled(!enabled || work.ReadOnly || work.FullIndex == null);
        if (Glyphs.Button(button, Glyph.Add))
        {
            var game = work.Game!;
            var (map, x, y) = game.Tree.StartOf(0);
            if (work.Settings.MapId is var open && open != map && game.HasMap(open)) (map, x, y) = (open, 0, 0);
            _places.Ask(field, field == GivenField ? "Where the event goes" : "The event that reacts", map, x, y, onEvent: field == ReactionField);
        }
        ImGui.EndDisabled();
        Tip(work.FullIndex == null ? work.MapsUnread : enabled ? help : NoSwitch, disabled: true);
    }

    private void DrawPlaces(List<CommandPlace> places)
    {
        if (work.Text == null) return;
        ImGui.BeginChild("##places");
        foreach (int i in VisibleRows(places.Count))
        {
            ImGui.PushID(i);
            if (TextRow("##place", work.Place(places[i]))) work.Open(places[i]);
            ImGui.PopID();
        }
        ImGui.EndChild();
    }
}
