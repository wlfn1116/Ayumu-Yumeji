using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

namespace Ayumu_Yumeji.GUI;

using Ayumu_Yumeji.Lcf;

internal sealed class JumpTo
{
    private const string Popup = "##jump_to";
    private const int Lines = 14;

    private readonly record struct Place(string Label, string Original, string Kind, int Map, int Id, string? Section);

    private static readonly (DbSection Section, string Kind)[] Records =
    [
        (DbSections.StringVariables, "String variable"), (DbSections.Actors, "Actor"), (DbSections.Classes, "Class"),
        (DbSections.Skills, "Skill"), (DbSections.Items, "Item"),
        (DbSections.Enemies, "Enemy"), (DbSections.Troops, "Troop"), (DbSections.Elements, "Element"), (DbSections.States, "State"),
        (DbSections.Animations, "Animation"), (DbSections.BattlerAnimations, "Battler animation"), (DbSections.Terrain, "Terrain"),
        (DbSections.Tilesets, "Tileset"),
    ];

    private List<Place> _places = [], _events = [], _found = [];
    private (int Game, int Translation) _madeFor = (-1, -1);
    private string _query = "", _applied = "\0";
    private int _picked;
    private bool _scroll, _typeAgain;

    public void Forget() => (_places, _events, _found, _madeFor) = ([], [], [], (-1, -1));

    public void Draw(Workspace work)
    {
        if (work.Game is not { } game) return;
        if (CtrlNotAltGr && ImGui.IsKeyPressed(ImGuiKey.P, false) && !UI.AnyPopup)
        {
            (_query, _applied, _picked) = ("", "\0", 0);
            ImGui.OpenPopup(Popup);
        }
        var room = ImGui.GetMainViewport().WorkSize;
        uint id = ImGui.GetID(Popup);
        PlaceDialog(id, new Vector2(room.X * 0.5f, Em(3f)), new Vector2(0.5f, 0f));
        ImGui.SetNextWindowSize(new Vector2(MathF.Min(Em(48f), room.X - Em(2f)), 0f));
        if (!KeepPlace(id, ImGui.BeginPopup(Popup, ImGuiWindowFlags.NoNav))) return;

        bool renewed = Make(game, work);
        if (ImGui.IsWindowAppearing() || _typeAgain) ImGui.SetKeyboardFocusHere();
        ImGui.SetNextItemWidth(-1f);
        InputHint("##jump_query", "Go to a map, event, common event, switch, variable, or record", ref _query);
        if (_query != _applied) Find(keep: false);
        else if (renewed) Find(keep: true);

        int count = _found.Count;
        if (ImGui.IsKeyPressed(ImGuiKey.DownArrow)) (_picked, _scroll) = (Math.Max(0, Math.Min(count - 1, _picked + 1)), true);
        if (ImGui.IsKeyPressed(ImGuiKey.UpArrow)) (_picked, _scroll) = (Math.Max(0, _picked - 1), true);
        int page = Math.Min(count, Lines);
        if (ImGui.IsKeyPressed(ImGuiKey.PageDown)) (_picked, _scroll) = (Math.Max(0, Math.Min(count - 1, _picked + page)), true);
        if (ImGui.IsKeyPressed(ImGuiKey.PageUp)) (_picked, _scroll) = (Math.Max(0, _picked - page), true);
        if (ImGui.IsKeyPressed(ImGuiKey.Home, false)) (_picked, _scroll) = (0, true);
        if (ImGui.IsKeyPressed(ImGuiKey.End, false)) (_picked, _scroll) = (Math.Max(0, count - 1), true);
        bool enter = EnterKey(), go = count > 0 && enter;
        _typeAgain = count == 0 && enter;

        var style = ImGui.GetStyle();
        float line = ImGui.GetTextLineHeightWithSpacing();
        ImGui.BeginChild("##jump_found", new Vector2(0f, line * Math.Clamp(count, 1, Lines) + style.WindowPadding.Y * 2f - style.ItemSpacing.Y), ImGuiChildFlags.Borders);
        if (count == 0) ColoredText(Gray, "Nothing matches.");
        float right = ImGui.GetContentRegionAvail().X;
        foreach (int row in VisibleRows(count, line, _scroll ? _picked : -1))
        {
            var place = _found[row];
            ImGui.PushID(row);
            if (ImGui.Selectable("##place", row == _picked)) (_picked, go) = (row, true);
            if (_scroll && row == _picked) ImGui.SetScrollHereY();
            ImGui.SameLine(0, 0);
            float kind = TextWidth(place.Kind);
            ImGui.TextUnformatted(Fit(place.Label, right - kind - style.ItemSpacing.X * 2f));
            ImGui.SameLine(right - kind);
            ColoredText(Gray, place.Kind);
            ImGui.PopID();
        }
        _scroll = false;
        ImGui.EndChild();

        if (go && _picked < count)
        {
            Go(work, _found[_picked]);
            ImGui.CloseCurrentPopup();
        }
        else if (EscapePressed()) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private bool Make(Game game, Workspace work)
    {
        var made = (work.GameVersion, work.TranslationVersion);
        if (_madeFor == made) return false;
        _madeFor = made;
        _places.Clear();
        _events.Clear();
        foreach (var info in game.Tree.Maps.Values)
            if (info.Type == 1) _places.Add(new Place(MapsTab.NodeLabel(work, info), info.Name, "Map", info.Id, 0, null));
        var db = game.Database;
        foreach (var (id, common) in db.CommonEvents) _places.Add(new Place(work.Label(id, common.Name), common.Name, "Common event", 0, id, DbSections.CommonEvents.Key));
        for (int id = 1; id < db.SwitchNames.Length; id++) _places.Add(new Place(work.Label(id, db.SwitchNames[id]), db.SwitchNames[id], "Switch", 0, id, DbSections.Switches.Key));
        for (int id = 1; id < db.VariableNames.Length; id++) _places.Add(new Place(work.Label(id, db.VariableNames[id]), db.VariableNames[id], "Variable", 0, id, DbSections.Variables.Key));
        foreach (var (section, kind) in Records)
            foreach (int id in db.Table(section).Keys) _places.Add(new Place(work.Label(id, db.Name(section, id)), db.Name(section, id), kind, 0, id, section.Key));
        if (work.Index is not { } index) return true;
        var maps = new Dictionary<int, string>();
        foreach (var (entry, part) in index.FindTexts(Given))
        {
            if (entry.At.InCommonEvent) continue;
            if (!maps.TryGetValue(entry.At.Map, out string? map))
                maps[entry.At.Map] = map = game.Tree.Maps.TryGetValue(entry.At.Map, out var info) ? MapsTab.NodeLabel(work, info) : entry.At.Map.ToString("0000");
            _events.Add(new Place($"{map}  EV{entry.At.Event:0000} {game.Encoding.GetString(part.Of(entry))}", game.Tree.Name(entry.At.Map), "Event", entry.At.Map, entry.At.Event, null));
        }
        return true;
    }

    private static bool Given(int code, ReadOnlySpan<byte> name) =>
        code == GameIndex.EventName && !(name.Length == 6 && name.StartsWith("EV"u8) && !name[2..].ContainsAnyExceptInRange((byte)'0', (byte)'9'));

    private void Find(bool keep)
    {
        Place? kept = keep && _picked < _found.Count ? _found[_picked] : null;
        _applied = _query;
        _found.Clear();
        string[] words = _query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Holds(Place place)
        {
            foreach (string word in words)
                if (!ListFilter.Matches(word, place.Label, place.Original)) return false;
            return true;
        }
        foreach (var place in _places)
            if (Holds(place)) _found.Add(place);
        if (words.Length > 0)
            foreach (var place in _events)
                if (Holds(place)) _found.Add(place);
        if (words.Length == 1 && int.TryParse(words[0], out int number))
        {
            var first = _found.Where(p => (p.Kind == "Map" ? p.Map : p.Id) == number).ToList();
            _found.RemoveAll(p => (p.Kind == "Map" ? p.Map : p.Id) == number);
            _found.InsertRange(0, first);
        }
        int at = kept is { } was ? Math.Max(0, _found.IndexOf(was)) : 0;
        _scroll |= kept == null || at != _picked;
        _picked = at;
    }

    private static void Go(Workspace work, Place place)
    {
        switch (place.Kind)
        {
            case "Map":
                work.OpenMap(new MapTarget(place.Map, -1, -1));
                break;
            case "Event":
                work.OpenMap(new MapTarget(place.Map, -1, -1, place.Id));
                break;
            default:
                if (DbSections.All.FirstOrDefault(section => section.Key == place.Section) is { } section) work.OpenRecord(section, place.Id);
                break;
        }
    }
}
