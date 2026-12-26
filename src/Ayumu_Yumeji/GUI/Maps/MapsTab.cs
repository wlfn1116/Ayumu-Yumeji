using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab(Workspace work) : ITab
{
    public string Title => "Editor";

    internal Map? OpenMap => _scene?.Map;

    private MapScene? _scene;
    private Map? Map => _scene?.Map;
    private int _gameVersion = -1, _translationVersion = -1;
    private string _filter = "";
    private string _treeFilterApplied = "\0";
    private readonly List<MapInfo> _filtered = [];
    private bool _scrollTreeToMap;
    private readonly List<Place> _places = [];
    private int _place = -1;
    private Game? _sceneGame;
    private bool _triedInitial;
    private bool _focusView, _takeKeys;
    private (int X, int Y, double At)? _flash;
    private readonly FloatingPane _treePane = new("Map Tree###map_tree_float", "##map_tree", work.Settings.MapTree),
                                  _inspectorPane = new("Properties###map_inspector_float", "##map_inspector", work.Settings.Inspector);

    public void ForgetGame()
    {
        Dispose();
        (_sceneGame, work.MapInMemory) = (work.Game, InMemory);
    }

    public void Dispose()
    {
        _scene?.Dispose();
        _scene = null;
        foreach (var preview in _toPreviews) preview.Dispose();
        _fromPreview.Dispose();
        _doc = null;
        _unsaved.Clear();
        _kept.Clear();
        (_making, _asMade, _commandsOn, _shownFor, _mapConditionsOf) = (null, null, null, default, default);
        (_encounterPicked, _cursorMap) = ((0, -1), -1);
        _commands.ForgetGame();
        _commandPlaces.Clear();
        _commandsAt = default;
        (_linksGraph, _leads, _guards) = (null, MapLeads.None, [Guard.None]);
        _stroking = false;
        _strokeOld.Clear();
        Deselect();
        _area = 0;
        _places.Clear();
        _place = -1;
        _labels.Clear();
        _treeLabels.Clear();
        _playtest.Release();
        _tabs.Clear();
        _tabNames.Clear();
        _tabsCut.Clear();
        _closingTabs.Clear();
        _promptTabs.Clear();
        (_pickedTab, _shownTab, _menuTab, _openPrompt, _openTabMenu, _reopenTab, _triedInitial) = (0, 0, 0, false, false, false, false);
    }

    private readonly record struct Place(int Map, Vector2 Center, int Event);

    private const int MostPlaces = 100;

    private void KeepPlace()
    {
        if (_place >= 0 && Map is { } map) _places[_place] = new Place(map.Id, _center, _selected);
    }

    private void AddPlace()
    {
        if (Map is not { } map) return;
        var place = new Place(map.Id, _center, _selected);
        if (_place >= 0 && _places[_place] == place) return;
        if (_place + 1 < _places.Count) _places.RemoveRange(_place + 1, _places.Count - _place - 1);
        _places.Add(place);
        if (_places.Count > MostPlaces) _places.RemoveAt(0);
        _place = _places.Count - 1;
    }

    private int PlaceBeside(Game game, int from, int direction)
    {
        int to = from + direction;
        while (to >= 0 && to < _places.Count && !game.HasMap(_places[to].Map)) to += direction;
        return to < _places.Count ? to : -1;
    }

    private void Step(Game game, int direction)
    {
        KeepPlace();
        int to = _place;
        Place place;
        do
        {
            to = PlaceBeside(game, to, direction);
            if (to < 0) return;
            place = _places[to];
        }
        while (!Visit(game, place.Map, () => _tabs.Show(place.Map, ImGui.GetTime())));
        if (Map is not { } map) return;
        _place = to;
        (_fitOnDraw, _fitFrames) = (false, 0);
        _center = place.Center;
        Choose(map.Events.ContainsKey(place.Event) ? place.Event : 0);
        _selectedPage = 0;
        if (!map.Events.TryGetValue(_selected, out var ev)) return;
        var (x, y) = CopyNear(map, (ev.X, ev.Y), Middle);
        _flash = (x, y, ImGui.GetTime());
    }

    public void Draw()
    {
        var game = work.Game;
        if (game == null)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        FollowVersions();
        if (!_triedInitial)
        {
            _triedInitial = true;
            RestoreTabs(game);
        }
        TakeTabs(game);
        TakeAsksAndKeys(game);
        DrawPanes(game);
        DrawTreeDialogs(game);
        DrawDungeon(game);
        if (Map is { } open && work.Asks.Take(out EffectAsk effect)) AskEffect(open, effect);
    }

    private void FollowVersions()
    {
        if ((_gameVersion, _translationVersion) == (work.GameVersion, work.TranslationVersion)) return;
        (_gameVersion, _translationVersion) = (work.GameVersion, work.TranslationVersion);
        TreeChanged();
        _factsOf = null;
        _waits.Clear();
    }

    private void TakeAsksAndKeys(Game game)
    {
        if (work.Asks.Take(out MapTarget target))
        {
            KeepPlace();
            if (Show(game, target)) AddPlace();
        }
        var io = ImGui.GetIO();
        if (!io.WantTextInput && !AnyPopup)
        {
            if (BackOrForward() is not 0 and int step) Step(game, step);
            else TabKeys(game);
            if (io.KeyAlt && (ImGui.IsKeyDown(ImGuiKey.LeftArrow) || ImGui.IsKeyDown(ImGuiKey.RightArrow))) ImGuiP.NavMoveRequestCancel();
        }
        if (_scene != null && work.Asks.Take(out ZoomAsk asked))
        {
            work.Settings.MapZoom = asked.Zoom;
            (_fitOnDraw, _fitFrames) = (false, 0);
        }
        if (Map is not { } open)
        {
            if (SavePressed() && io.KeyShift) SaveAll();
            return;
        }
        if (work.Asks.Take(out PaneAsk pane)) ShowPane(pane.Pane);
        EndTyping();
        if (SavePressed())
        {
            if (io.KeyShift) SaveAll();
            else
            {
                work.WriteTree(game);
                Save(open);
            }
        }
        else if (!io.WantTextInput && !AnyPopup) Keys();
        Refit(game);
    }

    private void Refit(Game game)
    {
        if (_scene is not { } scene || !_reshaped && scene.UpToDate()) return;
        _reshaped = false;
        Rebuild(game, scene.Map);
    }

    private void DrawPanes(Game game)
    {
        var style = ImGui.GetStyle();
        var settings = work.Settings;
        float avail = ImGui.GetContentRegionAvail().X;
        var (tree, inspector) = (settings.MapTree, settings.Inspector);
        if (tree.Width <= 0f) tree.Width = Math.Clamp(avail * 0.2f, Em(13f), Em(20f));
        if (inspector.Width <= 0f) inspector.Width = Math.Clamp(avail * 0.3f, Em(19f), Em(29.5f));
        DrawToolbar(game);
        _takeKeys = _treePane.GivesKeys || _inspectorPane.GivesKeys || ClickTookKeys();
        DrawTabs(game);
        if (settings.SidePanes == "floating")
        {
            DrawMiddle(game, 0f, floating: true);
            if (_treePane.Begin())
            {
                DrawTree(game);
                _treePane.End();
            }
            if (_inspectorPane.Begin())
            {
                DrawInspector(game);
                _inspectorPane.End();
            }
            else if (_tabAsked != null) FollowTab(_tabAsked);
            return;
        }
        float least = Em(Least), leastInspector = LeastInspectorWidth(), room = avail - least - FloatingPane.SplitterWidth * 2f - style.ItemSpacing.X * 4f;
        room -= _treePane.FitColumn(least, MathF.Min(avail * 0.5f, room - leastInspector));
        room -= _inspectorPane.FitColumn(leastInspector, MathF.Min(avail * 0.6f, room));
        float middle = least + MathF.Max(0f, room);

        if (!tree.OnRight)
            using (_treePane.Column(last: false)) DrawTree(game);
        if (!inspector.OnRight)
            using (_inspectorPane.Column(last: false)) DrawInspector(game);
        DrawMiddle(game, tree.OnRight || inspector.OnRight ? middle : 0f, floating: false);
        if (tree.OnRight)
            using (_treePane.Column(last: !inspector.OnRight)) DrawTree(game);
        if (inspector.OnRight)
            using (_inspectorPane.Column(last: true)) DrawInspector(game);
    }

    private static bool ClickTookKeys()
    {
        var context = ImGui.GetCurrentContext();
        return !context.NavWindow.IsNull && context.NavWindow.RootWindowForNav == ImGuiP.GetCurrentWindow() &&
               !context.NavCursorVisible && !ImGui.IsAnyItemActive() && !AnyPopup;
    }

    private const float Least = 8f, LeastInspector = 17f;

    private static float LeastInspectorWidth()
    {
        var style = ImGui.GetStyle();
        float tabs = style.ItemInnerSpacing.X * 4f + style.WindowPadding.X * 2f;
        foreach (string label in (ReadOnlySpan<string>)[EventTab, "Events (0000)", TilesTab, "Area", ConditionsTab]) tabs += TextWidth(label) + style.FramePadding.X * 2f;
        return MathF.Max(Em(LeastInspector), tabs);
    }

    private void DrawMiddle(Game game, float width, bool floating)
    {
        ImGui.BeginChild("##map_middle", new Vector2(width, 0), ImGuiChildFlags.None,
                         ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (floating) PlacePanes();
        Refit(game);
        DrawCanvas(game, floating ? [_treePane.Rect, _inspectorPane.Rect] : []);
        DrawClosePrompt(game);
        ImGui.EndChild();
    }

    private void PlacePanes()
    {
        Vector2 min = ImGui.GetCursorScreenPos(), max = min + ImGui.GetContentRegionAvail();
        _treePane.Follow(min, max, new Vector2(Em(Least)));
        _inspectorPane.Follow(min, max, new Vector2(LeastInspectorWidth(), Em(Least)));
        _treePane.Place(_inspectorPane);
        _inspectorPane.Place(_treePane);
        FloatingPane.PlaceTabs(_treePane, _inspectorPane);
    }

    private Map? InMemory(int id) => !ReferenceEquals(_sceneGame, work.Game) ? null : Edited(id)?.Map;

    private void ShowPane(string pane)
    {
        pane = pane.ToLowerInvariant();
        work.Settings.Inspector.Minimized &= pane == "new-map";
        switch (pane)
        {
            case "event": (_tabAsked, _pageSettings) = (EventTab, false); break;
            case "settings": (_tabAsked, _pageSettings) = (EventTab, true); break;
            case "events": _tabAsked = EventsTab; break;
            case "lower": SetLayer(EditLayer.Lower); break;
            case "upper": SetLayer(EditLayer.Upper); break;
            case "map": _tabAsked = MapTab; break;
            case "conditions": _tabAsked = ConditionsTab; break;
            case "new-map" when work.Game is { } game: AskNewMap(game, Map?.Id ?? 0); break;
        }
    }

    private void Keys()
    {
        var io = ImGui.GetIO();
        if (ImGui.IsKeyPressed(ImGuiKey.F5, false)) SetLayer(EditLayer.Lower);
        else if (ImGui.IsKeyPressed(ImGuiKey.F6, false)) SetLayer(EditLayer.Upper);
        else if (ImGui.IsKeyPressed(ImGuiKey.F7, false)) SetLayer(EditLayer.Events);
        if (!io.KeyCtrl) return;
        if (ImGui.IsKeyPressed(ImGuiKey.Equal) || ImGui.IsKeyPressed(ImGuiKey.KeypadAdd)) Zoom(1, null);
        else if (ImGui.IsKeyPressed(ImGuiKey.Minus) || ImGui.IsKeyPressed(ImGuiKey.KeypadSubtract)) Zoom(-1, null);
        else if (ImGui.IsKeyPressed(ImGuiKey.Key0, false) || ImGui.IsKeyPressed(ImGuiKey.Keypad0, false)) _fitOnDraw = true;
        else if (ImGui.IsKeyPressed(ImGuiKey.Z))
        {
            if (io.KeyShift) MakeAgain();
            else TakeBack();
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Y)) MakeAgain();
    }

    private bool Show(Game game, MapTarget target)
    {
        if (!Visit(game, target.Map, () => _tabs.Show(target.Map, ImGui.GetTime())) || Map is not { } map) return false;
        (_fitOnDraw, _fitFrames) = (false, 0);
        if (target.Event > 0 && map.Events.TryGetValue(target.Event, out var ev))
        {
            Select(ev.Id);
            _selectedPage = target.Page;
            _markLine = target.Line;
            _center = new Vector2(ev.X * 16f + 8f, ev.Y * 16f + 8f);
        }
        else if (target.X >= 0 && target.Y >= 0)
        {
            _center = new Vector2(target.X * 16f + 8f, target.Y * 16f + 8f);
            _flash = (target.X, target.Y, ImGui.GetTime());
            var here = map.Events.Values.FirstOrDefault(e => e.X == target.X && e.Y == target.Y);
            if (here != null) Select(here.Id);
        }
        if (work.Settings.MapZoom < 1f) work.Settings.MapZoom = 2f;
        _focusView = !(target.Line >= 0 && map.Events.ContainsKey(target.Event)) || work.Settings.IsMinimized(work.Settings.Inspector);
        return true;
    }

    private bool SaveMap(Map map, bool force = false)
    {
        if (work.Game is not { } game) return false;
        if (_stroking && ReferenceEquals(map, Map))
        {
            EndStroke(map);
            _stroking = true;
        }
        return work.TrySave($"save {map.File.Name}", force, () =>
        {
            string? backup = game.SaveMap(map, work.Settings.SaveBackups, force);
            _mapFactsOf = null;
            if (DocOf(map) is { } saved)
            {
                saved.MarkSaved();
                Keep(saved);
            }
            work.LogSaved(map.File.Path, backup);
        }, () =>
        {
            if (DocOf(map) != null && SaveMap(map, force: true)) work.Reindex([map.Id]);
        });
    }

    private Doc? DocOf(Map map) =>
        _doc is { } open && ReferenceEquals(open.Map, map) ? open
        : _unsaved.TryGetValue(map.Id, out var kept) && ReferenceEquals(kept.Map, map) ? kept
        : _kept.TryGetValue(map.Id, out kept) && ReferenceEquals(kept.Map, map) ? kept : null;

    private void Zoom(int steps, Vector2? around)
    {
        float zoom = work.Settings.MapZoom, next = MapLens.Stepped(zoom, steps);
        if (around is { } offset) _center += offset / zoom - offset / next;
        work.Settings.MapZoom = next;
        _fitFrames = 0;
    }

    private bool IsYume2kki => work.IsYume2kki;
}
