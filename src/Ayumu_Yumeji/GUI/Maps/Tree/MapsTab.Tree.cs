using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly Dictionary<int, string> _labels = [];
    private readonly Dictionary<(int Id, bool Changed), (float Room, string Label, bool Cut)> _treeLabels = [];
    private int _menuNode;
    private bool _openTreeMenu;
    private bool _intoTree;
    private int _area;

    private MapInfo? PickedArea(Game game, Map map)
    {
        if (_area == 0) return null;
        if (game.Tree.Maps.TryGetValue(_area, out var area) && area.IsArea && area.Parent == map.Id) return area;
        _area = 0;
        return null;
    }

    private int Marked => _area != 0 ? _area : Map?.Id ?? 0;

    private void DrawTree(Game game)
    {
        var style = ImGui.GetStyle();
        ImGui.SetNextItemWidth(-(ClearButtonSize + style.ItemInnerSpacing.X));
        InputHint("##map_filter", FittingHint("Filter by name or number", "Filter"), ref _filter);
        if (EnterPressed() || (ImGui.IsItemFocused() && ImGui.GetCurrentContext().NavMoveDir == ImGuiDir.Down))
        {
            ImGuiP.NavMoveRequestCancel();
            _intoTree = true;
        }
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_map_filter", "Clear the filter", ref _filter);
        var row = new OptionRow(style.ItemSpacing.X);
        row.Place(Glyphs.Width("New map...", Glyph.Add));
        ImGui.BeginDisabled(Locked);
        if (Glyphs.Button("New map...", Glyph.Add)) AskNewMap(game, Map?.Id ?? 0);
        ImGui.EndDisabled();
        Tip("Adds a map under the open one. Drag a map in the list to move it. Right-click it, or select it and press Shift+F10, to add, rename, move, copy, delete, or shift it.", disabled: true);
        row.Place(Glyphs.Width("New area...", Glyph.Area));
        ImGui.BeginDisabled(Locked || Map is not { } open || !game.Tree.Maps.TryGetValue(open.Id, out var on) || !on.IsMap);
        if (Glyphs.Button("New area...", Glyph.Area)) AskNewArea(game, Map?.Id ?? 0);
        ImGui.EndDisabled();
        Tip("Adds an area to the open map: a rectangle with its own encounters.", disabled: true);

        ImGui.BeginChild("##map_tree_list", new Vector2(0, 0), ImGuiChildFlags.Borders);
        ForgetSaved(game.Tree);
        FollowCut(game);
        if (_cut != 0 && ImGui.IsWindowFocused()) ImGuiP.SetKeyOwner(ImGuiKey.Escape, ImGui.GetID("##map_cut"));
        if (_filter.Trim().Length > 0) DrawFiltered(game);
        else if (game.Tree.Maps.TryGetValue(0, out var root)) foreach (int child in root.Children) DrawNode(game, child);
        else foreach (var info in game.Tree.Maps.Values) DrawLeaf(game, info);
        (_scrollTreeToMap, _intoTree, _treeReveal) = (false, false, 0);
        EndTreeDrag(game);
        _treeCursor.End(Marked);
        if ((ImGui.IsWindowHovered() && !ImGui.IsAnyItemHovered() && ImGui.IsMouseReleased(ImGuiMouseButton.Right)) ||
            (!_openTreeMenu && ImGui.IsWindowFocused() && MenuKey()))
            (_menuNode, _openTreeMenu) = (0, true);
        OpenAsked("##tree_menu", ref _openTreeMenu);
        DrawTreeMenu(game);
        ImGui.EndChild();
    }

    private string Label(MapInfo info)
    {
        if (!_labels.TryGetValue(info.Id, out string? label)) _labels[info.Id] = label = NodeLabel(work, info);
        return label;
    }

    internal static string NodeLabel(Workspace work, MapInfo info)
    {
        string name = work.MapName(info.Name);
        string label = name.Contains(info.Id.ToString("0000"), StringComparison.Ordinal) ? name : $"{info.Id:0000} {name}";
        return info.Type == 2 ? label + "  (area)" : label;
    }

    private static string Starred(string label, bool changed) => changed ? label + " *" : label;

    internal static void FilterMaps(Workspace work, Game game, string filter, List<MapInfo> into)
    {
        into.Clear();
        foreach (var info in game.Tree.Maps.Values)
            if (info.Id != 0 && ListFilter.Matches(filter, info.Id, info.Name, work.MapName(info.Name))) into.Add(info);
    }

    internal static string FittedNode(Workspace work, MapInfo info, bool changed, Dictionary<(int Id, bool Changed), (float Room, string Label, bool Cut)> kept,
                                      out bool cut)
    {
        float room = ImGui.GetContentRegionAvail().X - ImGui.GetTreeNodeToLabelSpacing();
        if (!kept.TryGetValue((info.Id, changed), out var label) || label.Room != room)
        {
            string full = Starred(NodeLabel(work, info), changed), shown = Fit(full, room);
            kept[(info.Id, changed)] = label = (room, AsLabel(shown) + "###n" + info.Id, !ReferenceEquals(shown, full));
        }
        cut = label.Cut;
        return label.Label;
    }

    internal static void WholeName(Workspace work, MapInfo info, bool cut)
    {
        if (cut && ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) WrappedTooltip(NodeLabel(work, info));
    }

    private void NodeClicks(Game game, MapInfo info, bool toggled, bool enter, bool cut)
    {
        WholeName(work, info, cut);
        if (_scrollTreeToMap && Marked == info.Id) ImGui.SetScrollHereY(0.3f);
        else if (_treeReveal == info.Id) ImGuiP.ScrollToItem(ImGuiScrollFlags.KeepVisibleEdgeY);
        _treeCursor.On(info.Id);
        if (ImGui.IsItemClicked() && !toggled) _pressed = info.Id;
        if (enter && !toggled || _pressed == info.Id && ImGui.IsItemHovered() && ImGui.IsMouseReleased(ImGuiMouseButton.Left)) Pick(game, info);
        if (DoubleClicked() && !toggled) Twice(game, info);
        if (ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Middle)) Pick(game, info, newTab: true);
        if ((ImGui.IsItemHovered() && ImGui.IsMouseReleased(ImGuiMouseButton.Right)) || MenuKeyOnItem()) (_menuNode, _openTreeMenu) = (info.Id, true);
        else if (!Locked && DeleteOnItem()) (_deleteNode, _openDelete) = (info.Id, true);
        if (_intoTree)
        {
            _intoTree = false;
            ImGuiP.FocusItem();
            ImGui.SetNavCursorVisible(true);
        }
    }

    private void DrawNode(Game game, int id)
    {
        if (!game.Tree.Maps.TryGetValue(id, out var info)) return;
        if (_cut == id) Dim();
        if (info.Children.Count == 0) DragNode(game, info, open: false, DrawLeaf(game, info));
        else DrawBranch(game, info);
        if (_cut == id) ImGui.PopStyleVar();
    }

    private void DrawBranch(Game game, MapInfo info)
    {
        int id = info.Id;
        var flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (Marked == id) flags |= ImGuiTreeNodeFlags.Selected;
        if (_scrollTreeToMap && Marked != 0 && game.Tree.IsUnder(Marked, id) || _treeReveal != 0 && game.Tree.IsUnder(_treeReveal, id) || OpensHeld(id))
            ImGui.SetNextItemOpen(true);
        bool changed = ChangedInTree(id);
        string label = FittedNode(work, info, changed, _treeLabels, out bool cut);
        bool enter = EnterOn(label), tinted = Tint(game, info, changed);
        bool open = ImGui.TreeNodeEx(label, flags);
        if (tinted) ImGui.PopStyleColor();
        var at = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        NodeClicks(game, info, ImGui.IsItemToggledOpen(), enter, cut);
        DragNode(game, info, open, at);
        if (!open) return;
        foreach (int child in info.Children) DrawNode(game, child);
        ImGui.TreePop();
    }

    private (Vector2 Min, Vector2 Max) DrawLeaf(Game game, MapInfo info)
    {
        bool changed = ChangedInTree(info.Id), tinted = Tint(game, info, changed);
        var flags = ImGuiTreeNodeFlags.Leaf | ImGuiTreeNodeFlags.NoTreePushOnOpen | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (Marked == info.Id) flags |= ImGuiTreeNodeFlags.Selected;
        string label = FittedNode(work, info, changed, _treeLabels, out bool cut);
        bool enter = EnterOn(label);
        ImGui.TreeNodeEx(label, flags);
        if (tinted) ImGui.PopStyleColor();
        var at = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        NodeClicks(game, info, toggled: false, enter || ImGui.IsItemActivated() && !MouseActivated(), cut);
        return at;
    }

    private bool Tint(Game game, MapInfo info, bool changed)
    {
        if (!changed) return GrayIfNoFile(game, work, info);
        ImGui.PushStyleColor(ImGuiCol.Text, Yellow);
        return true;
    }

    internal static bool GrayIfNoFile(Game game, Workspace work, MapInfo info)
    {
        if (!info.IsMap || game.MapFiles.ContainsKey(info.Id) || work.MapInMemory?.Invoke(info.Id) is { Dirty: true }) return false;
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
        return true;
    }

    private void Pick(Game game, MapInfo info, bool newTab = false)
    {
        int id = game.Tree.MapOf(info.Id);
        if (!game.HasMap(id)) return;
        bool opened = Map?.Id != id;
        if (newTab ? !OpenTab(game, id) : opened && !ShowMap(game, id)) return;
        if (!info.IsArea) _area = 0;
        else ShowArea(info, reveal: !opened);
    }

    private void Twice(Game game, MapInfo info)
    {
        int id = game.Tree.MapOf(info.Id);
        if (game.HasMap(id)) Go(game, id, () => _tabs.OpenTwice(id, ImGui.GetTime(), ImGui.GetIO().MouseDoubleClickTime));
    }

    private void ShowArea(MapInfo area, bool reveal)
    {
        (_area, _tabAsked) = (area.Id, MapTab);
        if (!reveal) return;
        var (left, top, right, bottom) = area.Area;
        Vector2 min = new Vector2(left, top) * 16f, max = new Vector2(right, bottom) * 16f, half = _canvasSize * 0.5f / work.Settings.MapZoom;
        if (min.X < _center.X - half.X || min.Y < _center.Y - half.Y || max.X > _center.X + half.X || max.Y > _center.Y + half.Y)
            _center = (min + max) * 0.5f;
    }

    private void DrawFiltered(Game game)
    {
        string filter = _filter.Trim();
        if (filter != _treeFilterApplied)
        {
            _treeFilterApplied = filter;
            FilterMaps(work, game, filter, _filtered);
        }
        if (_filtered.Count == 0) ColoredText(Gray, "No map matches.");
        foreach (int i in VisibleRows(_filtered.Count))
        {
            var info = _filtered[i];
            bool dims = _cut != 0 && (info.Id == _cut || game.Tree.IsUnder(info.Id, _cut));
            if (dims) Dim();
            DrawLeaf(game, info);
            if (dims) ImGui.PopStyleVar();
        }
    }

    private void TreeChanged()
    {
        _labels.Clear();
        _treeLabels.Clear();
        _treeFilterApplied = "\0";
        _tabNames.Clear();
        if (Map is { } map) _title = work.MapLabel(map.Id);
        _mapFactsOf = null;
        _areaFactsOf = 0;
        DropLostMoves();
    }

    private void DrawTreeMenu(Game game)
    {
        if (!ImGui.BeginPopup("##tree_menu")) return;
        var tree = game.Tree;
        tree.Maps.TryGetValue(_menuNode, out var info);
        bool node = info != null && info.Id != 0;
        if (node) ColoredText(Gray, Label(info!));
        bool area = node && info!.IsArea;
        if (area && ImGui.MenuItem("Area settings")) Pick(game, info!);
        if (node && info!.IsMap)
        {
            if (ImGui.MenuItem("Open in new tab")) OpenTab(game, info.Id);
            ImGui.Separator();
        }
        if (!area && ImGui.MenuItem(node ? "New map under this one..." : "New map...", "", false, !Locked)) AskNewMap(game, node ? info!.Id : 0);
        if (node)
        {
            var parent = tree.ParentOf(info!.Id);
            var siblings = parent?.Children ?? [];
            int at = siblings.IndexOf(info.Id);
            if (info.IsMap && ImGui.MenuItem("New area...", "", false, !Locked)) AskNewArea(game, info.Id);
            if (ImGui.MenuItem("Rename...", "", false, !Locked)) (_renameNode, _renameText, _openRename) = (info.Id, info.Name, true);
            if (ImGui.MenuItem("Move up", "", false, at > 0 && !Locked)) MoveMap(game, info.Id, parent!.Id, siblings[at - 1]);
            if (ImGui.MenuItem("Move down", "", false, at >= 0 && at < siblings.Count - 1 && !Locked))
                MoveMap(game, info.Id, parent!.Id, siblings.ElementAtOrDefault(at + 2));
            ImGui.Separator();
            if (info.IsMap)
            {
                if (MenuItem("Cut", "Ctrl+X", false, !Locked)) CutMap(game, info);
                if (MenuItem("Copy", "Ctrl+C")) CopyMap(game, info);
                if (MenuItem("Paste", "Ctrl+V", false, CanPasteUnder(game, info.Id))) PasteUnder(game, info.Id);
            }
            if (ImGui.MenuItem("Delete...", "", false, !Locked)) (_deleteNode, _openDelete) = (info.Id, true);
            if (info.IsMap)
            {
                ImGui.Separator();
                if (ImGui.MenuItem("Shift...", "", false, !Locked)) AskShift(game, info.Id);
                if (ImGui.MenuItem("Generate dungeon...", "", false, !Locked)) AskDungeon(game, info.Id);
                ImGui.Separator();
                ExplorerMenu(info.Id, game.MapFiles.ContainsKey(info.Id));
            }
        }
        else if (MenuItem("Paste", "Ctrl+V", false, CanPasteUnder(game, 0))) PasteUnder(game, 0);
        ImGui.EndPopup();
    }

    private void ExplorerMenu(int map, bool enabled)
    {
        if (!ImGui.BeginMenu("Explorer", enabled)) return;
        bool show = ImGui.MenuItem("Show");
        if (ImGui.MenuItem("Route from here")) work.AskExplorer(from: map);
        bool to = ImGui.MenuItem("Route to here");
        var data = work.Data;
        bool center = data.IsCenter(map);
        if (ImGui.MenuItem("Start/Center", "", center, !center || map != work.Game?.Tree.StartMap)) data.SetCenter(map, !center);
        bool debugRoom = data.Marks.IsDebugRoom(map);
        if (ImGui.MenuItem("Debug room", "", debugRoom, !data.SharedLocked)) data.Marks.SetDebugRoom(map, !debugRoom);
        if (show || to) work.AskExplorer(select: map, onlyRoutes: to, show: true);
        ImGui.EndMenu();
    }

    private static MapClip? CopiedMap => Clips.Held(MapClip.Kind, MapClip.Of);

    private void CopyMap(Game game, MapInfo info)
    {
        (_cut, _cutClip) = (0, null);
        try
        {
            var doc = Edited(info.Id);
            byte[] file;
            if (doc is { Map.Dirty: true })
            {
                if (_stroking && ReferenceEquals(doc, _doc)) EndStroke(doc.Map);
                file = doc.Map.ToBytes();
                if (doc.Undo is [.., EventEdit typed]) typed.Open = false;
            }
            else file = game.ReadMapBytes(info.Id);
            Clips.Put(MapClip.Copy(game, info, file));
        }
        catch (Exception ex) when (LcfIO.Failed(ex))
        {
            work.Log.LogError($"Could not copy map {info.Id:0000}: {ex.Message}");
        }
    }

    private void PasteMap(Game game, int parent, bool force = false)
    {
        if (Locked || CopiedMap is not { } clip) return;
        if (work.Unpacked(game, "map", clip.For, out var lost, out var lacks) is not { } copy) return;
        work.TrySave("paste the map", force, () =>
        {
            var info = game.PasteMap(parent, copy.Name, copy.File, copy.Fields, work.Settings.SaveBackups, force);
            work.Log.Log($"Made map {Words.Numbered(info.Id, info.Name)} as a copy of map {clip.Id:0000}.");
            work.LogPasted("map", lost, lacks);
            TreeChanged();
            work.GameChanged();
            work.Reindex([info.Id]);
            OpenTab(game, info.Id);
        }, () =>
        {
            if (ReferenceEquals(work.Game, game)) PasteMap(game, parent, force: true);
        });
    }

    private void AskShift(Game game, int id)
    {
        if (Locked || !ShowMap(game, id)) return;
        _openShift = true;
    }
}
