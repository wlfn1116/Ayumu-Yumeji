using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private const string EventTab = "Event", EventsTab = "Events", TilesTab = "Tiles", MapTab = "Map", ConditionsTab = "Conditions";

    private string? _tabAsked;
    private string _tabShown = EventTab;
    private string _eventsLabel = "";
    private int _eventsCounted = -1;
    private (int Map, int Area, int Event) _typedInto;

    private string _eventFilter = "", _eventFilterApplied = "\0";
    private List<MapEvent>? _eventRows;
    private int _eventMost, _chosenMost;
    private readonly List<MapEvent> _chosenRows = [];
    private readonly RouteEditor _pageRoute = new();
    private MoveRoute? _routeDraft;
    private bool _openRoute;
    private Func<int, Texture?>? _tilesetPicture;

    private void Select(int id, (int X, int Y)? at = null)
    {
        Choose(id, at);
        _selectedPage = 0;
        _tabAsked = EventTab;
    }

    private string Stored(string name) => Transcode.Stored(name, work.Game!.Encoding);

    private void CenterOn(MapEvent ev) => _center = new Vector2(ev.X * 16f + 8f, ev.Y * 16f + 8f);

    private static string EventLabel(MapEvent ev) => EventLabel(ev.Id, ev.Name);

    internal static string EventLabel(int id, string name) =>
        name.Contains(id.ToString("0000"), StringComparison.Ordinal) ? name : $"{MapEvent.DefaultName(id)} {name}".TrimEnd();

    private Texture? TilesetPicture(int id) =>
        work.Game is { } game && game.Database.Chipsets.TryGetValue(id, out var tileset) ? work.Previews.Get(game, "ChipSet", tileset.File) : null;

    private bool TilesetPicker(string id, ref int tileset, float width) =>
        NamePicker.Number(id, ref tileset, work.Records(DbSections.Tilesets), width, _tilesetPicture ??= TilesetPicture);

    private void DrawInspector(Game game)
    {
        if (Map is not { } map)
        {
            ColoredText(Gray, "No map open.");
            return;
        }
        if (!BeginGappedTabBar("##inspector_tabs")) return;
        string? asked = _tabAsked;
        _tabAsked = null;
        string shown = _tabShown;
        if (_eventsCounted != map.Events.Count)
        {
            _eventsCounted = map.Events.Count;
            _eventsLabel = $"Events ({map.Events.Count})###events";
        }
        if (Tab(EventTab, EventTab, asked))
        {
            shown = EventTab;
            DrawEvent(game, map);
            ImGui.EndTabItem();
        }
        if (Tab(_eventsLabel, EventsTab, asked))
        {
            shown = EventsTab;
            DrawEventList(map);
            ImGui.EndTabItem();
        }
        if (Tab(TilesTab, TilesTab, asked))
        {
            shown = TilesTab;
            if (_scene is { } scene) DrawPalette(scene);
            ImGui.EndTabItem();
        }
        var area = PickedArea(game, map);
        string mapLabel = area != null ? "Area###map_pane" : "Map###map_pane";
        if (Tab(mapLabel, MapTab, asked))
        {
            shown = MapTab;
            if (area != null) DrawAreaInfo(game, map, area);
            else DrawMapInfo(game, map);
            ImGui.EndTabItem();
        }
        TabGap(EventTab, _eventsLabel, TilesTab, mapLabel, ConditionsTab);
        if (Tab(ConditionsTab, ConditionsTab, asked))
        {
            shown = ConditionsTab;
            DrawConditions(game, map);
            ImGui.EndTabItem();
        }
        ImGui.EndTabBar();
        if (asked == null) FollowTab(shown);
    }

    private void FollowTab(string shown)
    {
        if (shown == _tabShown) return;
        _tabShown = shown;
        if (shown == TilesTab && _layer == EditLayer.Events) SetLayer(_paletteUpper ? EditLayer.Upper : EditLayer.Lower);
        else if (shown is EventTab or EventsTab && _layer != EditLayer.Events) SetLayer(EditLayer.Events);
    }
}
