using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ItemCompare
{
    private sealed record Fact(string Name, Cell Here, Cell There, MergePart? Part = null);

    private readonly CommandPair _commands = new();
    private readonly ButtonStrip _strip = new();
    private readonly List<string> _pageLabels = [];
    private MergeChange? _listed;
    private IReadOnlyList<PageSlot> _slots = [];
    private int _page;
    private readonly List<Fact> _facts = [];
    private EventPage? _herePage, _therePage;
    private readonly MapLens _near = new();
    private bool _nearFit;

    private MergeChange? Listed => _map != null ? _selected : _merge!.Changes.FirstOrDefault(change => change is RecordChange { Commands: not null } or RecordChange { Pages: not null });

    private PageSlot? Slot => _page < _slots.Count ? _slots[_page] : null;

    private void Show(MergeChange? change)
    {
        (_listed, _nearFit) = (change, true);
        _slots = change switch
        {
            MapEventChange ev => ev.Pages.Slots,
            RecordChange { Pages: { } pages } => pages.Slots,
            _ => [],
        };
        _pageLabels.Clear();
        _pageLabels.AddRange(_slots.Select((slot, at) => $"{(slot.Here < 0 ? slot.There + 1 : slot.There < 0 || slot.There == slot.Here ? slot.Here + 1 : $"{slot.Here + 1}/{slot.There + 1}")}##{at}"));
        var asked = _slots.Index().Where(slot => slot.Item.Parts.Count > 0).Select(slot => (slot.Index, Open: slot.Item.Parts.Any(part => part.Pick == MergePick.None))).ToList();
        ShowPage(asked.OrderByDescending(slot => slot.Open).Select(slot => slot.Index).FirstOrDefault());
    }

    private void ShowPage(int at)
    {
        _page = at;
        _strip.Reveal(at);
        _facts.Clear();
        (_herePage, _therePage) = (null, null);
        var (change, slot) = (_listed, Slot);
        EventCommand[] here = [], there = [];
        var commands = slot?.Commands;
        if (change is MapEventChange ev)
        {
            var made = ev.Side == MergeSide.Here ? ev.There : _map!.Made.Events.GetValueOrDefault(ev.DeltaId) ?? ev.There;
            (_herePage, _therePage) = (Paged(ev.Here, slot?.Here), Paged(ev.There, slot?.There));
            var own = Paged(made, slot?.There);
            MakeFacts(ev, slot, own);
            (here, there) = (_herePage?.Commands ?? [], own?.Commands ?? []);
        }
        else if (change is RecordChange { Pages: not null, Fields: [var field, ..] } && slot != null)
        {
            var (mine, theirs) = (Troop(_record!.Here, slot.Here), Troop(_record.Made, slot.There));
            if (slot.Whole != null || slot.Facts.Count > 0)
                _facts.Add(new Fact("Conditions", mine == null ? "" : _ourText!.TroopCondition(mine), theirs == null ? "" : _theirText!.TroopCondition(theirs), slot.Facts.Values.FirstOrDefault()));
            (here, there) = (Listing(mine), Listing(theirs));

            ChunkList? Troop(ChunkList record, int page) => page < 0 ? null : RecordMerge.Rows(record, field)[page];
            static EventCommand[] Listing(ChunkList? page) => page == null ? [] : EventCommand.Ended(EventCommand.ReadList(page.Get(RecordMerge.PageCommands.Id)));
        }
        else commands = (change as RecordChange)?.Commands;
        if (commands is not { Places.Count: > 0 }) _commands.Show(here, there, _ourText!, _theirText!);
        else _commands.Show(commands, _ourText!, _theirText!, _merge!.Theirs, !Chooses || !change!.ByPart ? null : (place, pick) =>
            Choose(change!, [commands.Places[place].Part], pick, $"{(_slots.Count > 1 ? $"page {PageName(slot!)}, " : "")}change {place + 1}"));

        static EventPage? Paged(MapEvent? of, int? page) => of != null && page is >= 0 and var at ? of.Pages[at] : null;
    }

    private static int PageName(PageSlot slot) => (slot.Here < 0 ? slot.There : slot.Here) + 1;

    private void MakeFacts(MapEventChange ev, PageSlot? slot, EventPage? made)
    {
        bool both = ev.Here != null && ev.There != null;
        Add("Name", work.Term(ev.Here?.Name ?? ""), work.Term(ev.There?.Name ?? ""), ev.Part(MapEventChange.Name), always: !both);
        Add("Position", At(ev.Here), At(ev.There), ev.Part(MapEventChange.Place), always: !both);
        if (ev.Part(MapEventChange.Rest) is { } rest) _facts.Add(new Fact("Other data", "", "Different", rest));
        if (_herePage != null && _therePage != null)
        {
            foreach (var (key, part) in slot!.Facts)
            {
                var fact = Enum.Parse<PageFact>(key);
                _facts.Add(fact == PageFact.Graphic ? new Fact(NameOf(fact), GraphicCell(_herePage, here: true), GraphicCell(_therePage, here: false), part)
                    : new Fact(NameOf(fact), Said(fact, _herePage, _ourText!), Said(fact, made!, _theirText!), part));
            }
            return;
        }
        if ((_herePage ?? made) is not { } page) return;
        var text = _herePage != null ? _ourText! : _theirText!;
        One("Conditions", text.PageCondition(page.Condition));
        One(NameOf(PageFact.Graphic), GraphicCell(page, here: _herePage != null));
        foreach (var fact in (ReadOnlySpan<PageFact>)[PageFact.Trigger, PageFact.Layer]) One(NameOf(fact), Said(fact, page, text));

        void Add(string name, string mine, string other, MergePart? part, bool always)
        {
            if (always || part != null) _facts.Add(new Fact(name, mine, other, part));
        }

        void One(string name, Cell said) => _facts.Add(new Fact(name, _herePage != null ? said : "", _herePage != null ? "" : said));

        static string At(MapEvent? of) => of == null ? "" : $"{of.X}, {of.Y}";
    }

    private static string NameOf(PageFact fact) => fact switch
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

    private string Said(PageFact fact, EventPage page, CommandText text) => fact switch
    {
        < PageFact.Graphic => text.PageCondition(page.Condition with { Flags = page.Condition.Flags & 1 << (int)fact }),
        PageFact.Trigger => page.TriggerName,
        PageFact.Layer => page.LayerName,
        PageFact.MoveType when page.MoveType == EventPage.CustomRoute => $"{Words.Named(EventPage.MoveTypeNames, page.MoveType)}: {RouteText(page)}",
        PageFact.MoveType => Words.Named(EventPage.MoveTypeNames, page.MoveType),
        PageFact.MoveFrequency => page.MoveFrequency.ToString(),
        PageFact.NoOverlap => page.NoOverlap ? "Yes" : "No",
        PageFact.AnimationType => Words.Named(EventPage.AnimationNames, page.AnimationType),
        PageFact.MoveSpeed => Words.Named(EventPage.SpeedNames, page.MoveSpeed - 1),
        _ => page == _herePage ? "" : "Different",
    };

    private static string GraphicText(EventPage page) => (page.UsesTile ? page.CharIndex > 0 ? $"Tile {page.CharIndex}" : "(none)" : $"{page.CharSet} {page.CharIndex + 1}") +
        $", {Words.Named(EventPage.DirectionNames, page.Direction)}, {Words.Named(EventPage.PatternNames, page.Pattern)}{(page.Translucent ? ", Transparent" : "")}";

    private Cell GraphicCell(EventPage page, bool here)
    {
        var version = here ? Version.Here : Version.There;
        bool drawn = page.UsesTile ? page.CharIndex > 0 : (here ? _of!.Here : _of!.There).Asset("CharSet", page.CharSet) != null;
        return new(GraphicText(page)) { Sights = drawn ? [new(MapsTab.GraphicEms, () => Sprite() is { } sprite ? new Vector2(sprite.Width, sprite.Height) : null, Draw)] : [] };

        Sprite? Sprite() => LayerOf(version).Scene.GameSprite(page, 0);

        void Draw(ImDrawListPtr dl, Vector2 at, float zoom)
        {
            Sampling.Pixel(dl);
            MapCanvas.SpriteImage(dl, Sprite()!.Value, page, at, zoom, 255);
            Sampling.Smooth(dl);
        }
    }

    private string RouteText(EventPage page)
    {
        var route = page.Route(_map!.Encoding);
        return string.Join(", ", new[] { CommandText.RouteText(route.Steps), route.Repeats ? "Repeat action" : "", route.Skips ? "Skip if cannot move" : "" }.Where(part => part.Length > 0));
    }

    private void DrawSides(Comparison of, MergeChange change)
    {
        var style = ImGui.GetStyle();
        if (_map != null && Chooses && change.Conflict) DrawResult(change);
        DrawPlaces(change);
        const ImGuiWindowFlags still = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        bool alone = change is MapEventChange { Here: null } or MapEventChange { There: null };
        if (alone) DrawAloneHead((MapEventChange)change);
        Vector2 room = ImGui.GetContentRegionAvail();
        float left = MathF.Floor((room.X - style.ItemSpacing.X) * (alone ? 0.35f : 0.5f));
        for (int side = 0; side < 2; side++)
        {
            bool here = side == 0;
            if (!here) ImGui.SameLine();
            ImGui.BeginChild(here ? "##compare_here" : "##compare_there", new Vector2(here ? left : 0f, 0f), ImGuiChildFlags.None, alone && here ? ImGuiWindowFlags.None : still);
            if (!alone) DrawHead(change, here);
            switch (change)
            {
                case MapEventChange shown when alone && here: DrawFacts(shown, shown.Here != null, _facts); break;
                case MapEventChange shown when alone: DrawCommands(shown.Here != null); break;
                case MapEventChange or RecordChange: DrawPage(change, here); break;
                case MapTileChange tiles: DrawArea(tiles, here); break;
                case MapSettingChange: DrawSettings(of, here); break;
            }
            ImGui.EndChild();
        }
    }

    private void DrawPlaces(MergeChange change)
    {
        bool places = Chooses && change.ByPart && _commands.Any, bar = places || _commands.Steps;
        float avail = ImGui.GetContentRegionAvail().X, wide = bar ? MathF.Min(_commands.BarWidth(places), avail) : 0f;
        var row = new OptionRow();
        int clicked = -1;
        if (_slots.Count > 1)
        {
            float label = TextWidth("Page") + ImGui.GetStyle().ItemInnerSpacing.X, strip = ButtonStrip.Width(_pageLabels), beside = avail - label - OptionGap - wide;
            if (!bar || strip > beside) strip = MathF.Min(strip, avail - label);
            row.Place(label + strip);
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, "Page");
            ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
            clicked = _strip.Draw("##compare_pages", _pageLabels, _page, strip, at => at == _page ? null : PageColor(change, _slots[at]));
        }
        if (bar)
        {
            row.Place(wide);
            _commands.DrawBar(places);
        }
        if (clicked >= 0) ShowPage(clicked);
    }

    private void DrawResult(MergeChange? change)
    {
        var item = _of!.Item!;
        var (waits, picked, mixed, open, why) = change != null ? (change.Open, change.Pick, change.Mixed, change.OpenParts, change.Why)
            : (item.Waits, _merge!.Pick, _merge.Mixed, item.Open, item.Why);
        ImGui.AlignTextToFramePadding();
        ColoredText(waits ? Yellow : Gray, "Result");
        ImGui.SameLine(0, OptionGap);
        var row = new OptionRow();
        foreach (var pick in (ReadOnlySpan<MergePick>)[MergePick.Here, MergePick.Delta, MergePick.Both, MergePick.Parts])
            if (change?.Offers(pick) ?? _merge!.Offers(pick))
                if (row.Radio(change != null ? Words.Capital(Outcome(change, pick)) : WholeAs(pick), picked == pick && !mixed))
                {
                    if (change != null) Choose(change, pick);
                    else ChooseWhole(pick);
                    if (pick == MergePick.Parts) _commands.GoToOpen();
                }
        if (mixed) row.Radio(MixedAs, active: true);
        if (change == null && item.Options.Contains(DeltaAction.Renumber))
        {
            string label = ContributionsTab.Label(_merge!.Theirs, item, DeltaAction.Renumber);
            if (row.Radio(label, item.Action == DeltaAction.Renumber && !waits)) Decide(label, null, () => item.Pick(DeltaAction.Renumber));
        }
        string note = open > 0 ? $"{open} to choose" : why;
        if (note.Length == 0) return;
        row.Place(TextWidth(note));
        ImGui.AlignTextToFramePadding();
        TextFitted(open > 0 ? Yellow : Gray, note);
    }

    private bool Ticks(MergeChange change, bool here) => _map != null && Chooses && !change.Conflict && change.Side == MergeSide.Here == here;

    private void DrawTick(MergeChange change, bool here)
    {
        var row = new Row(change, here);
        bool on = Taken(row);
        if (ImGui.Checkbox(Id(here ? Ours : Theirs, "##take"), ref on)) Tick(row, on);
        if (HelpHovered()) WrappedTooltip(TickHelp(row));
    }

    private void DrawAloneHead(MapEventChange ev)
    {
        bool ticks = Chooses && !ev.Conflict, here = ev.Side == MergeSide.Here;
        if (ticks)
        {
            DrawTick(ev, here);
            ImGui.SameLine();
        }
        ImGui.AlignTextToFramePadding();
        string did = ticks ? ", " + Did(ev, here) : ev.Side == MergeSide.Both ? "" : $", only in {(ev.There == null ? _merge!.Ours : _merge!.Theirs)}";
        TextFitted(Gray, NameOf(ev) + did + Numbered(ev));
    }

    private static string Did(MergeChange change, bool here) => WhatOf(new Row(change, here)).ToLowerInvariant();

    private string Numbered(MapEventChange ev) => Chooses && ev.There != null && ev.DeltaId != ev.Id ? $", {MapEvent.DefaultName(ev.DeltaId)} in {_merge!.Theirs}" : "";

    private static Vector4? PageColor(MergeChange change, PageSlot slot) =>
        change is MapEventChange { Here: null } or MapEventChange { There: null } || slot.Parts.Count == 0 ? null
        : slot.Parts.Any(part => part.Side == MergeSide.Both) ? Theme.Conflict
        : slot.Whole is not { } whole ? Theme.Changed
        : slot.Here < 0 == (whole.Side != MergeSide.Here) ? Theme.Added : Theme.Removed;

    private void DrawHead(MergeChange change, bool here)
    {
        if (Ticks(change, here)) DrawTick(change, here);
        else
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(here ? Ours : Theirs);
        }
        var slot = Chooses && Slot is { } page && page.Parts.Count < change.Parts.Count && (page.Whole != null || page.Parts.Count > 1) ? page : null;
        string take = slot == null ? "" : slot.Whole == null ? "Use this page" : HasPage(here) ? "With this page" : "Without this page";
        if (change is not RecordChange)
        {
            ImGui.SameLine();
            string did = change.Side == MergeSide.Unknown ? here ? "" : Did(change, here) : change.Side == MergeSide.Both || change.Side == MergeSide.Here == here ? Did(change, here) : "unchanged";
            string name = change is MapSettingChange ? "" : NameOf(change, here);
            TextFitted(Gray, string.Join(", ", new[] { name, did }.Where(part => part.Length > 0)) + (!here && change is MapEventChange ev ? Numbered(ev) : ""),
                       slot == null ? 0f : OptionGap + OptionRow.ControlWidth(take, null));
        }
        if (slot == null) return;
        ImGui.SameLine(0, OptionGap);
        var pick = here ? MergePick.Here : MergePick.Delta;
        if (ImGui.RadioButton(Id(take, "##page"), slot.Parts.All(part => part.Pick == pick))) Choose(change, slot.Parts, pick, $"page {PageName(slot)}");
    }

    private bool HasPage(bool here) => Slot is not { } slot || (here ? slot.Here : slot.There) >= 0;

    private void DrawPage(MergeChange change, bool here)
    {
        bool paged = HasPage(here);
        DrawFacts(change, here, paged ? _facts : [.. _facts.Where(fact => fact.Part != null)]);
        if (paged) DrawCommands(here);
        else ColoredText(Gray, "This version doesn't have the page.");
    }

    private void DrawFacts(MergeChange change, bool here, List<Fact> facts)
    {
        if (facts.Count == 0 || !BeginFacts("##compare_facts", LabelWidth([.. _facts.Select(fact => fact.Name)]))) return;
        for (int i = 0; i < facts.Count; i++)
        {
            ImGui.PushID(i);
            DrawFact(change, facts[i], here);
            ImGui.PopID();
        }
        EndFacts();
    }

    private void DrawCommands(bool here) => _commands.Draw(here ? "##here_commands" : "##there_commands", here, work, _map?.Here.Id ?? 0, battle: _listed is RecordChange { Pages: not null });

    private void DrawFact(MergeChange change, Fact fact, bool here)
    {
        var part = Chooses && change.ByPart ? fact.Part : null;
        FactName(fact.Name, framed: part != null);
        if (part != null)
        {
            var pick = here ? MergePick.Here : MergePick.Delta;
            if (ImGui.RadioButton("##part", part.Pick == pick)) Choose(change, [part], pick, Words.Small(fact.Name));
            ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        }
        var cell = here ? fact.Here : fact.There;
        if (cell.Sights.Count > 0)
        {
            DrawBeside(cell, ImGui.GetCursorScreenPos(), cell.Tall, ImGui.GetContentRegionAvail().X);
            ImGui.SameLine();
        }
        TextFitted(cell.Text);
    }

    private void DrawArea(MapTileChange tiles, bool here)
    {
        Vector2 origin = ImGui.GetCursorScreenPos(), size = ImGui.GetContentRegionAvail();
        if (size.X < 16f || size.Y < 16f) return;
        ImGui.InvisibleButton("##compare_near", size, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
        var layer = LayerOf(here ? Version.Here : Version.There);
        var extent = MapLens.Extent(layer.Scene.Map);
        var mark = MarkFor(tiles);
        if (_nearFit && mark.Bounds is var (min, max))
        {
            _nearFit = false;
            _near.Zoom = MapLens.Fitting(size, max - min + new Vector2(64f));
            _near.Look((min + max) * 0.5f, size, extent);
        }
        _near.Move(origin, size, MouseOver(), ImGui.IsItemActive());
        Vector2 topLeft = _near.TopLeft(origin, size, extent);
        float tile = 16f * _near.Zoom;
        var dl = ImGui.GetWindowDrawList();
        dl.PushClipRect(origin, origin + size, true);
        dl.AddRectFilled(origin, origin + size, GameArt.Back);
        _near.DrawMap(dl, layer.Scene, work.Settings, layer.Events, work.Settings.EditorView, origin, size, topLeft);
        MapCanvas.SquaresFrame(dl, topLeft, tile, mark.Rim, MapCanvas.Faded(ImGui.GetColorU32(ColorOf(tiles)), 235), (int.MinValue, int.MaxValue, int.MinValue, int.MaxValue));
        dl.PopClipRect();
        dl.AddOutline(origin, origin + size, ImGui.GetColorU32(ImGuiCol.Border));
    }

    private Cell SettingCell(MapField field, bool here)
    {
        var (game, map) = here ? (_of!.Here, _map!.Here) : (_of!.There, _map!.There);
        var (folder, name) = field == MapField.Tileset ? ("ChipSet", game.Database.Chipsets.GetValueOrDefault(map.ChipsetId)?.File ?? "")
            : ("Panorama", field == MapField.Parallax && map.HasParallax ? map.ParallaxName : "");
        return new(MapText.Value(field, map, game.Database.ChipsetName)) { Sights = name.Length > 0 && Sheet(game, folder, name) is { } sheet ? [Part(sheet)] : [] };
    }

    private void DrawSettings(Comparison of, bool here)
    {
        var (game, map) = here ? (of.Here, _map!.Here) : (of.There, _map!.There);
        var changed = _map.Changes.OfType<MapSettingChange>().ToDictionary(setting => setting.Field, ColorOf);
        if (_map.BackgroundAsOne && changed.TryGetValue(MapField.Parallax, out var background))
            (changed[MapField.ParallaxAcross], changed[MapField.ParallaxDown]) = (background, background);
        var fields = Enum.GetValues<MapField>().Where(field => _map.Here.HasParallax || _map.There.HasParallax || field is not (MapField.ParallaxAcross or MapField.ParallaxDown)).ToArray();
        Vector2 corner = ImGui.GetCursorScreenPos(), whole = ImGui.GetContentRegionAvail();
        float names = LabelWidth([.. fields.Select(MapText.Name)]), gap = ImGui.GetStyle().ItemSpacing.X;
        if (BeginFacts("##compare_settings", names))
        {
            foreach (var field in fields)
            {
                string value = MapText.Value(field, map, game.Database.ChipsetName);
                bool differs = changed.TryGetValue(field, out var color);
                if (value.Length == 0 && !differs) continue;
                FactName(MapText.Name(field));
                if (differs) TextFitted(color, value.Length > 0 ? value : "Different");
                else TextFitted(value);
            }
            EndFacts();
        }
        var pictured = _map.Changes.OfType<MapSettingChange>().Select(change => (Change: change, Pair: Pictured(change)!)).Where(entry => entry.Pair != null).ToArray();
        if (pictured.Length == 0) return;
        float facts = names + fields.Max(field => MathF.Max(TextWidth(MapText.Value(field, _map.Here, of.Here.Database.ChipsetName)), TextWidth(MapText.Value(field, _map.There, of.There.Database.ChipsetName)))) + gap * 3f;
        Vector2 aside = new(facts, 0f);
        (Vector2 At, Vector2 Room, Vector2 Along)[] places = [(ImGui.GetCursorScreenPos(), ImGui.GetContentRegionAvail(), Vector2.UnitX), (corner + aside, whole - aside, Vector2.UnitX), (corner + aside, whole - aside, Vector2.UnitY)];
        var sights = pictured.SelectMany(entry => entry.Pair.Cells).SelectMany(cell => cell.Sights).ToArray();
        var (at, room, along) = places.MaxBy(place => sights.Select(sight => SizeIn(sight, Each(place.Room, place.Along))).Sum(size => size.X * size.Y));
        Vector2 each = Each(room, along);
        if (each.X < 16f || each.Y < 16f) return;
        foreach (var (i, (change, pair)) in pictured.Index())
        {
            if ((here ? pair.Here : pair.There).Sights is [var shown, ..])
            {
                ImGui.SetCursorScreenPos(at);
                if (DrawSight(Id("##setting", i.ToString()), shown, SizeIn(shown, each))) Select(change);
            }
            at += (pair.Cells.SelectMany(cell => cell.Sights).Select(sight => SizeIn(sight, each)).Aggregate(Vector2.Max) + new Vector2(gap)) * along;
        }

        Vector2 Each(Vector2 room, Vector2 along) => (room - along * gap * (pictured.Length - 1)) / (Vector2.One + along * (pictured.Length - 1));

        static Vector2 SizeIn(Sight sight, Vector2 box) => Snap((sight.Pixels() ?? Vector2.Zero) * sight.Fitting(Vector2.Max(box, new Vector2(3f)))) + new Vector2(2f);
    }
}
