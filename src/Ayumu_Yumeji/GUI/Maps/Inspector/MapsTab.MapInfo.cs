using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private Map? _mapFactsOf, _settingsOf;
    private string _mapFile = "", _mapName = "", _mapUnder = "", _leadsTo = "", _reachedFrom = "";
    private int _sizeWidth, _sizeHeight;
    private int _linksCounted = -1;

    private void DrawMapInfo(Game game, Map map)
    {
        TypeInto(ref _typedInto, (map.Id, 0, 0));
        ImGui.BeginChild("##map_info_scroll");
        DrawMapForm(game, map);
        ImGui.Spacing();
        ImGui.BeginDisabled(Locked);
        if (ImGui.Button("Generate dungeon...")) AskDungeon(game, map.Id);
        ImGui.EndDisabled();

        RefreshLinks(map);
        if (work.Index == null)
        {
            ImGui.Spacing();
            ColoredText(Gray, work.IndexBuilding ? "Reading the game's maps; links show when it's done." : "No links are known.");
        }
        else
        {
            DrawLeadsTo();
            DrawReachedFrom();
        }
        ImGui.EndChild();
    }

    private void ReadMapFacts(Game game, Map map, MapInfo? info)
    {
        if (_mapFactsOf != map)
        {
            _mapFactsOf = map;
            _mapFile = game.MapFiles.ContainsKey(map.Id) ? map.File.Name : "None yet";
            _mapName = info?.Name ?? "";
            _mapUnder = info != null && game.Tree.Maps.TryGetValue(info.Parent, out var parent) && parent.Id != 0 ? work.Text!.MapName(parent.Id) : "";
        }
        if (_settingsOf == map) return;
        _settingsOf = map;
        (_sizeWidth, _sizeHeight) = (map.Width, map.Height);
    }

    private void DrawMapForm(Game game, Map map)
    {
        var info = game.Tree.Maps.GetValueOrDefault(map.Id);
        ReadMapFacts(game, map, info);
        if (!BeginFacts("##map_form")) return;
        var settings = map.Settings;
        var to = settings;
        ImGui.BeginDisabled(Locked);
        if (info != null) DrawNameRow(game.Tree, info);
        Fact("File", _mapFile);
        if (_mapUnder.Length > 0) Fact("Under", _mapUnder);

        FactName("Tileset", framed: true);
        int chipset = settings.ChipsetId;
        if (TilesetPicker("##chipset", ref chipset, Fill)) to = to with { ChipsetId = chipset };

        DrawSizeRow(map);
        FactName("Scroll type", framed: true);
        int scroll = Math.Clamp(settings.ScrollType, 0, 3);
        ImGui.SetNextItemWidth(Fill);
        if (Dropdown("##scroll_type", ref scroll, MapText.ScrollTypes)) to = to with { ScrollType = scroll };

        if (info != null) DrawEncounterRows(game, info);
        FactName("Parallax background", framed: true);
        string picture = settings.HasParallax ? settings.ParallaxName : "";
        ImGui.SetNextItemWidth(Fill);
        if (NamePicker.File("##parallax", ref picture, work, "Panorama", Words.None)) to = to with { HasParallax = picture.Length > 0, ParallaxName = work.Stored(picture) };
        if (settings.HasParallax) to = DrawParallaxRows(settings, to);
        if (info != null)
        {
            DrawMusicRows(game, info);
            DrawBackgroundRow(game.Tree, info);
            DrawAccessRows(game.Tree, info);
        }
        ImGui.EndDisabled();
        EndFacts();
        if (to != settings) ChangeSettings(map, to);
    }

    private void DrawNameRow(MapTree tree, MapInfo info)
    {
        FactName("Name", framed: true);
        ImGui.SetNextItemWidth(Fill);
        if (Input("##map_name", ref _mapName) && work.Stored(_mapName) is var name && name != info.Name)
        {
            tree.Rename(info.Id, name);
            TreeChanged();
        }
        if (!ImGui.IsItemActive()) _mapName = info.Name;
    }

    private void DrawSizeRow(Map map)
    {
        float inner = InnerGap, between = inner * 2f + TextWidth("x");
        FactName("Map size", framed: true);
        float width = Math.Clamp(MathF.Floor((ImGui.GetContentRegionAvail().X - between) * 0.5f), Whole(Em(2.6f)), ShortNumberWidth);
        var size = new OptionRow(inner);
        size.Place(width * 2f + between);
        SizeInputs(ref _sizeWidth, ref _sizeHeight, own: map, boxes: width);
        size.Place(ButtonWidth("Resize"));
        ImGui.BeginDisabled(Locked || _sizeWidth == map.Width && _sizeHeight == map.Height);
        if (ImGui.Button("Resize")) Resize(map, _sizeWidth, _sizeHeight);
        ImGui.EndDisabled();
        Tip("Resizes from the top left corner. New squares get the selected lower tile; squares cut off are " +
            "lost, and events on them stay put.", disabled: true);
    }

    private void DrawEncounterRows(Game game, MapInfo info)
    {
        FactName(game.Database.Is2003 ? "Encounters" : "Encounter(s)", framed: true);
        DrawEncounters(game, info);
        FactName("Set encounter rate", framed: true);
        int steps = info.EncounterSteps;
        ImGui.SetNextItemWidth(NumberWidth);
        if (WholeNumber("##encounter_steps", ref steps, least: 0)) game.Tree.SetEncounterSteps(info.Id, steps);
        Tip("Average number of steps between encounters. 0 means none.");
    }

    private static MapSettings DrawParallaxRows(MapSettings settings, MapSettings to)
    {
        bool loopX = settings.ParallaxLoopX, autoX = settings.ParallaxAutoX, loopY = settings.ParallaxLoopY, autoY = settings.ParallaxAutoY;
        int speedX = settings.ParallaxSpeedX, speedY = settings.ParallaxSpeedY;
        float first = MathF.Max(OptionRow.ControlWidth("Loop horizontally", null), OptionRow.ControlWidth("Loop vertically", null));
        FactName("", framed: true);
        Drift("Loop horizontally", first, ref loopX, ref autoX, ref speedX);
        FactName("", framed: true);
        Drift("Loop vertically", first, ref loopY, ref autoY, ref speedY);
        return to with { ParallaxLoopX = loopX, ParallaxAutoX = autoX, ParallaxSpeedX = speedX, ParallaxLoopY = loopY, ParallaxAutoY = autoY, ParallaxSpeedY = speedY };
    }

    private void DrawMusicRows(Game game, MapInfo info)
    {
        float inner = InnerGap;
        FactName("BGM", framed: true);
        int musicType = info.MusicType;
        string music = info.Music;
        ImGui.SetNextItemWidth(Fill);
        bool musicSet = Dropdown("##music_type", ref musicType, MapText.MusicTypes);
        if (musicType == 2)
        {
            ImGui.SetNextItemWidth(-(ImGui.GetFrameHeight() + inner));
            musicSet |= NamePicker.File("##music", ref music, work, "Music", Words.None);
            ImGui.SameLine(0, inner);
            ImGui.EndDisabled();
            ImGui.PushID(info.Id);
            SoundButton.Draw(work, "##play_music", "Music", info.Bgm, game);
            ImGui.PopID();
            ImGui.BeginDisabled(Locked);
        }
        if (musicSet) game.Tree.SetMusic(info.Id, musicType, work.Stored(music));
        if (musicType != 2 || ResourceUses.IsNone(music)) return;
        foreach (var part in LcfSchema.Struct("Music").Fields)
        {
            if (part.Kind != FieldKind.Number) continue;
            FactName(part.Label, framed: true);
            int value = LcfValue.Int(info.MusicSound, part, game.Database.Is2003);
            var (least, most) = PlayerLimits.OfSound(part.Key);
            ImGui.SetNextItemWidth(Fill);
            if (SliderInt(Id("##music_", part.Key), ref value, least, most, part.Key is "volume" or "tempo" ? "%d%%" : "%d"))
                game.Tree.SetMusicValue(info.Id, part, Math.Clamp(value, least, most));
        }
    }

    private void DrawBackgroundRow(MapTree tree, MapInfo info)
    {
        FactName("Battle background", framed: true);
        int backType = info.BackgroundType;
        string backdrop = info.Background;
        ImGui.SetNextItemWidth(Fill);
        bool backSet = Dropdown("##background_type", ref backType, MapText.BackgroundTypes);
        if (backType == 2)
        {
            ImGui.SetNextItemWidth(Fill);
            backSet |= NamePicker.File("##background", ref backdrop, work, "Backdrop", Words.None);
        }
        if (backSet) tree.SetBackground(info.Id, backType, work.Stored(backdrop));
    }

    private static void DrawAccessRows(MapTree tree, MapInfo info)
    {
        int teleport = info.Teleport, escape = info.Escape, saving = info.Save;
        FactName("Teleport", framed: true);
        ImGui.SetNextItemWidth(Fill);
        bool access = Dropdown("##teleport", ref teleport, MapText.Access);
        FactName("Escape", framed: true);
        ImGui.SetNextItemWidth(Fill);
        access |= Dropdown("##escape", ref escape, MapText.Access);
        FactName("Save", framed: true);
        ImGui.SetNextItemWidth(Fill);
        access |= Dropdown("##saving", ref saving, MapText.Access);
        if (access) tree.SetAccess(info.Id, teleport, escape, saving);
    }

    private void DrawLeadsTo()
    {
        if (_linksCounted != _linksStamp)
        {
            _linksCounted = _linksStamp;
            _leadsTo = $"Leads to ({Words.Counted(_leads.Maps.Length, "map")})";
            _reachedFrom = $"Reached from ({Words.Counted(_leads.Sources.Length, "map")})";
        }

        GroupTitle(_leadsTo);
        for (int i = 0; i < _leads.Maps.Length; i++)
        {
            var way = _leads.Maps[i];
            if (WayRow("##to", i, $"{work.Text!.MapName(way.Map)}  x{way.Count}{KindWord(way.Kind)}", out bool hovered))
                work.Asks.Put(new MapTarget(way.Map, way.Lead.ToX, way.Lead.ToY));
            if (hovered) TeleportsTip(way.Map);
        }
    }

    private const int MostTeleports = 10;

    private void TeleportsTip(int map)
    {
        var events = _scene!.Map.Events;
        var ways = _ways.Where(leads => events.ContainsKey(leads.Key) && Array.Exists(leads.Value, to => to.Map == map))
                        .SelectMany(leads => Judged(events[leads.Key], map), (leads, way) => (leads.Key, way.To, way.Way)).OrderBy(way => MapLeads.Rank(way.Way.Open)).ToList();
        if (ways.Count == 0) return;
        _tip.Clear();
        foreach (var (ev, to, way) in ways.Take(MostTeleports))
            _tip.To.Add(new($"EV{ev:0000}{(to.Lead.Known ? $" to ({to.Lead.ToX}, {to.Lead.ToY})" : "")}{KindWord(to.Kind)}", "", TextColor, Needs(way, out string mark), mark));
        _tip.To.More = Math.Max(0, ways.Count - MostTeleports);
        _tip.Show();
    }

    private void DrawReachedFrom()
    {
        GroupTitle(_reachedFrom);
        for (int i = 0; i < _leads.Sources.Length; i++)
        {
            var way = _leads.Sources[i];
            var at = way.Lead.At;
            if (way.From == 0)
            {
                if (WayRow("##from_ce", i, $"Common event {work.Label(DbSections.CommonEvents, at.Event)}", out _))
                    work.OpenRecord(DbSections.CommonEvents, at.Event);
                continue;
            }
            if (WayRow("##from", i, $"{work.Text!.MapName(way.From)}  x{way.Count}{KindWord(way.Kind)}", out bool hovered))
                work.Asks.Put(new MapTarget(way.From, way.Lead.FromX, way.Lead.FromY, at.Event, at.Page, at.Line));
            if (!hovered) continue;
            var best = MapLeads.Under(_guards, _leads.From(way.From), work.Pages);
            if (Needs(best, out string mark) is not { Length: > 0 } needs) continue;
            _tip.Clear();
            _tip.From.Add(new("", "", Gray, needs, mark));
            _tip.Show();
        }
    }

    private static string KindWord(WayKind kind) => kind == WayKind.Free ? "" : ", " + WayWords.Kind(kind);

    private static bool WayRow(string id, int row, string text, out bool hovered)
    {
        ImGui.PushID(row);
        bool clicked = ImGui.Selectable(id);
        ImGui.PopID();
        hovered = ImGui.IsItemHovered();
        ImGui.SameLine(0, 0);
        ImGui.TextUnformatted(Fit(text, ImGui.GetContentRegionAvail().X));
        return clicked;
    }

    internal static void SizeInputs(ref int width, ref int height, int leastWidth = 1, int leastHeight = 1, Map? own = null, float boxes = 0f)
    {
        float inner = InnerGap;
        if (boxes == 0f) boxes = ShortNumberWidth;
        ImGui.SetNextItemWidth(boxes);
        WholeNumber("##width", ref width);
        ImGui.SameLine(0, inner);
        ImGui.TextUnformatted("x");
        ImGui.SameLine(0, inner);
        ImGui.SetNextItemWidth(boxes);
        WholeNumber("##height", ref height);
        (width, height) = Map.Allowed(Math.Max(leastWidth, width), Math.Max(leastHeight, height), own?.Width ?? 0, own?.Height ?? 0);
    }

    private static void Drift(string loop, float first, ref bool loops, ref bool scrolls, ref int speed)
    {
        ImGui.PushID(loop);
        float inner = InnerGap;
        var row = new OptionRow();
        row.Checkbox(loop, ref loops, width: first);
        row.Checkbox("Auto scroll", ref scrolls, disabled: !loops);
        row.Place(TextWidth("Speed") + inner + ShortNumberWidth);
        ImGui.BeginDisabled(!loops || !scrolls);
        InlineLabel("Speed", inner);
        ImGui.SetNextItemWidth(ShortNumberWidth);
        WholeNumber("##speed", ref speed, -PlayerLimits.ParallaxSpeed, PlayerLimits.ParallaxSpeed);
        ImGui.EndDisabled();
        ImGui.PopID();
    }
}
