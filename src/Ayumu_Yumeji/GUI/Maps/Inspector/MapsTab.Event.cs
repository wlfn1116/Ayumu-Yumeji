using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private int _selectedPage;
    private bool _pageSettings;
    private readonly CommandListView _commands = new();
    private int _markLine = -1;
    private MapEvent? _headEvent, _headTyped, _pagesOf;
    private (int X, int Y) _headAt;
    private string _headName = "", _headProblem = "";
    private int _headId, _headNumber, _headX, _headY;
    private EventPage? _pagesActive, _pagesShown;
    private readonly List<string> _pageLabels = [];
    private readonly ButtonStrip _pageStrip = new();
    private string _pageWhy = "";

    private static bool HeadNumber(ref OptionRow row, string label, string id, ref int value, int own, ref bool active, ref bool left)
    {
        float inner = InnerGap;
        row.Place(TextWidth(label) + inner + ShortNumberWidth);
        InlineLabel(Gray, label, inner);
        ImGui.SetNextItemWidth(ShortNumberWidth);
        if (WasTyping(id)) value = own;
        WholeNumber(id, ref value);
        active |= ImGui.IsItemActive();
        bool typed = TypedIn(out bool done);
        left |= done;
        return typed;
    }

    private string ApplyHead(Map map, MapEvent ev, int number, int x, int y)
    {
        if ((x, y) != (ev.X, ev.Y) && !(map.Holds(x, y) && MoveEvents(map, [ev], x - ev.X, y - ev.Y))) return $"({x}, {y}) is taken or outside the map.";
        return RenumberEvent(map, ev, number) ?? "";
    }

    private void TakeHead(Map map, MapEvent ev, int number, int x, int y, bool left) => WhenLeft(left, gone =>
    {
        if (!ReferenceEquals(_doc?.Map, map) || !map.Events.TryGetValue(ev.Id, out var now) || !ReferenceEquals(now, ev)) return;
        string problem = ApplyHead(map, ev, number, x, y);
        if (!gone) _headProblem = problem;
        else if (problem.Length > 0) work.Log.LogWarning($"EV{ev.Id:0000} on map {map.Id:0000}: {problem}");
    });

    private void DrawEvent(Game game, Map map)
    {
        if (_chosen.Count > 1)
        {
            DrawChosen(map);
            return;
        }
        if (!map.Events.TryGetValue(_selected, out var ev))
        {
            WrappedText(Gray, Locked ? "No event selected. Click one on the map, or select one in the Events list and press Enter."
                        : "No event selected. Click one on the map, or select one in the Events list and press Enter. Double-click an empty square to add one.");
            return;
        }
        if (_typedInto != (map.Id, 0, ev.Id)) _headId++;
        TypeInto(ref _typedInto, (map.Id, 0, ev.Id));
        DrawEventHead(map, ev);
        if (ev.Pages.Count == 0)
        {
            ColoredText(Gray, NoPages);
            ImGui.BeginDisabled(Locked);
            if (Glyphs.Button("New page", Glyph.Add)) AddPage(map, ev, null, new EventPage());
            ImGui.EndDisabled();
            return;
        }
        var active = PageRules.Active(ev, work.Pages, game.Database.Is2003);
        var page = ShownPage(ev, active);
        if (DrawPageBar(game, map, ev, page, active)) page = ShownPage(ev, active);

        if (_pageSettings ? ImGui.Button("Contents") : Theme.PrimaryButton("Contents")) _pageSettings = false;
        ImGui.SameLine(0, 1f);
        if (_pageSettings ? Theme.PrimaryButton("Settings") : ImGui.Button("Settings")) _pageSettings = true;

        if (_scene is { } scene) DrawGraphicDialog(scene, map, ev, page);
        if (_pageSettings) DrawPageSettings(game, map, ev, page);
        else DrawPageContents(map, ev, page);
    }

    private EventPage ShownPage(MapEvent ev, EventPage? active) => ev.Page(_selectedPage) ?? active ?? ev.Pages[0];

    private void DrawEventHead(Map map, MapEvent ev)
    {
        if (_headEvent != ev || _headAt != (ev.X, ev.Y))
        {
            (_headEvent, _headAt) = (ev, (ev.X, ev.Y));
            (_headName, _headProblem) = (ev.Name, "");
        }
        if (!ReferenceEquals(_headTyped, ev)) (_headNumber, _headX, _headY) = (ev.Id, ev.X, ev.Y);
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X, gap = style.ItemSpacing.X;
        float beside = gap + TextWidth("EV") + TextWidth("X") + TextWidth("Y") + inner * 3f + ShortNumberWidth * 3f + gap * 3f + ButtonWidth("Center");
        bool oneLine = ImGui.GetContentRegionAvail().X - beside >= Em(11f);
        ImGui.SetNextItemWidth(oneLine ? -beside : Fill);
        ImGui.BeginDisabled(Locked);
        ImGui.PushID(_headId);
        if (InputHint("##event_name", "Name", ref _headName) && work.Stored(_headName) is var name && name != ev.Name)
        {
            var before = ev.Clone();
            ev.Name = name;
            Commit(map, ev, before);
        }
        if (!ImGui.IsItemActive()) _headName = ev.Name;
        if (oneLine) ImGui.SameLine();
        var row = new OptionRow(gap);
        bool active = false, left = false;
        bool typed = HeadNumber(ref row, "EV", "##event_number", ref _headNumber, ev.Id, ref active, ref left) |
                     HeadNumber(ref row, "X", "##event_x", ref _headX, ev.X, ref active, ref left) |
                     HeadNumber(ref row, "Y", "##event_y", ref _headY, ev.Y, ref active, ref left);
        _headTyped = active ? ev : null;
        ImGui.PopID();
        ImGui.EndDisabled();
        if (typed) TakeHead(map, ev, _headNumber, _headX, _headY, left);
        row.Right(ButtonWidth("Center"));
        if (ImGui.Button("Center")) CenterOn(ev);
        if (_headProblem.Length > 0)
        {
            WrappedText(Yellow, _headProblem);
        }
    }

    private bool DrawPageBar(Game game, Map map, MapEvent ev, EventPage page, EventPage? active)
    {
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X;
        bool named = PageButtonsWidth(true) <= ImGui.GetContentRegionAvail().X;
        float operations = PageButtonsWidth(named);
        ColoredText(Gray, "Page");
        Tip("* marks the page the game shows: the last one whose conditions are met by the values on the Conditions tab. " +
            "No * means the event doesn't appear at all. Right-click a page to see the map as if its conditions were met. " +
            "That changes the values on the Conditions tab, where Reset undoes it.");
        ImGui.SameLine(0, inner);
        if (_pagesOf != ev || _pagesActive != active)
        {
            (_pagesOf, _pagesActive) = (ev, active);
            _pageLabels.Clear();
            foreach (var p in ev.Pages) _pageLabels.Add(p == active ? $"{p.Number}*##page{p.Number}" : $"{p.Number}##page{p.Number}");
        }
        int index = ev.Pages.IndexOf(page);
        if (_pagesShown != page)
        {
            _pagesShown = page;
            _pageStrip.Reveal(index);
        }
        float room = ImGui.GetContentRegionAvail().X;
        bool onLine = room - operations - style.ItemSpacing.X >= Em(7f);
        if (onLine) room -= operations + style.ItemSpacing.X;
        float lineEnd = ImGui.GetCursorPosX() + room;
        int clicked = _pageStrip.Draw("##pages", _pageLabels, index, room);
        if (clicked >= 0) _selectedPage = ev.Pages[clicked].Number;
        if (_pageStrip.RightClicked >= 0) ShowPage(game, ev, ev.Pages[_pageStrip.RightClicked]);
        if (ImGui.BeginPopup("##page_why"))
        {
            WrappedText(_pageWhy, MathF.Min(TextWidth(_pageWhy), DialogRoom.X));
            ImGui.EndPopup();
        }
        if (onLine)
        {
            ImGui.SameLine(0, 0);
            ImGui.SetCursorPosX(lineEnd + style.ItemSpacing.X);
        }
        return DrawPageButtons(map, ev, page, index, new OptionRow(inner, wraps: !onLine), named);
    }

    private static float PageButtonsWidth(bool named) =>
        Glyphs.Width("New page", Glyph.Add, named) + Glyphs.Width("Copy page", Glyph.Copy, named) + Glyphs.Width("Paste page", Glyph.Paste, named) +
        Glyphs.Width("Delete page", Glyph.Delete, named) + InnerGap * 3f;

    private bool DrawPageButtons(Map map, MapEvent ev, EventPage page, int index, OptionRow buttons, bool named)
    {
        buttons.Place(Glyphs.Width("New page", Glyph.Add, named));
        ImGui.BeginDisabled(Locked);
        if (Glyphs.Button("New page", Glyph.Add, name: named, small: true)) AddPage(map, ev, page, new EventPage());
        ImGui.EndDisabled();
        buttons.Place(Glyphs.Width("Copy page", Glyph.Copy, named));
        if (Glyphs.Button("Copy page", Glyph.Copy, name: named, small: true) && work.Game is { } source) Clips.Put(EventClip.CopyPage(source, map, page));
        buttons.Place(Glyphs.Width("Paste page", Glyph.Paste, named));
        var copiedPage = Clips.Held(EventClip.PageKind, EventClip.Of);
        ImGui.BeginDisabled(Locked || copiedPage == null);
        if (Glyphs.Button("Paste page", Glyph.Paste, name: named, small: true) && copiedPage != null) PastePage(map, ev, page, copiedPage);
        ImGui.EndDisabled();
        buttons.Place(Glyphs.Width("Delete page", Glyph.Delete, named));
        ImGui.BeginDisabled(Locked || ev.Pages.Count <= 1);
        bool deleted = Glyphs.Button("Delete page", Glyph.Delete, name: named, small: true);
        ImGui.EndDisabled();
        if (!deleted) return false;
        var before = ev.Clone();
        map.RemovePage(ev, page);
        Commit(map, ev, before, merge: false);
        _selectedPage = ev.Pages[Math.Min(index, ev.Pages.Count - 1)].Number;
        return true;
    }

    private void DrawPageContents(Map map, MapEvent ev, EventPage page)
    {
        var text = work.Text!;
        if (_factsOf != page)
        {
            _factsOf = page;
            _showsWhen = text.PageCondition(page.Condition);
            _startsBy = $"{page.TriggerName}, {page.LayerName}";
            _graphic = page.GraphicText() + (page.Translucent && (!page.UsesTile || page.CharIndex > 0) ? ", Transparent" : "");
        }
        if (BeginFacts("##page_facts"))
        {
            Fact("Conditions", _showsWhen);
            Fact("Trigger", _startsBy);
            FactName("Graphic");
            if (GraphicPreview(page)) _openGraphic = true;
            ImGui.SameLine();
            WrappedText(_graphic);
            EndFacts();
        }
        ImGui.Spacing();

        _commands.Changed ??= ApplyCommands;
        _commands.Events ??= EventNames;
        TurnCommandsTo((map.Id, ev.Id, page.Number));
        _commandsOn = (map, ev, page);
        _commands.Own = ev.Id;
        _commands.Set(page.Commands, text, work, map.Id);
        if (work.Asks.Take(out CommandAsk asked)) _commands.Edit(asked.Line);
        if (_markLine >= 0)
        {
            _commands.Mark(_markLine);
            _markLine = -1;
        }
        _commands.Draw("##event_commands", work, map.Id, BoxedPage.Rest(Em(6f), 1));
    }
}
