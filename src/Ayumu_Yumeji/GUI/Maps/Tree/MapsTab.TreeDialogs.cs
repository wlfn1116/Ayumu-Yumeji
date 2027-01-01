using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private const float NameWidth = 26f;

    private bool _openNew, _openNewArea, _openRename, _openDelete, _openShift;
    private int _newParent, _newChipset = 1, _newWidth = 20, _newHeight = 15, _renameNode, _deleteNode;
    private string _newName = "", _renameText = "", _deleteText = "";
    private int _newAreaMap;
    private string _newAreaOn = "", _newAreaName = "";
    private bool _renameArea, _deleteArea, _deleteFiles;
    // Direction: 0 up, 1 left, 2 right, 3 down.
    private int _shiftDirection, _shiftCount = 1;
    private readonly List<int> _parents = [];
    private Func<int, string>? _parentName;

    private void AskNewMap(Game game, int parent)
    {
        if (Locked) return;
        parent = game.Tree.MapOf(parent);
        (_newParent, _newName, _openNew) = (parent, $"MAP{game.Tree.FreeId():0000}", true);
        if (Map is { } map) _newChipset = map.ChipsetId;
        _parents.Clear();
        _parents.Add(0);
        foreach (int id in game.Tree.Order)
            if (id != 0 && game.Tree.Maps.TryGetValue(id, out var info) && info.IsMap) _parents.Add(id);
        var text = work.Text!;
        _parentName = i => _parents[i] == 0 ? "(the top of the tree)" : text.MapName(_parents[i]);
    }

    private void AskNewArea(Game game, int map)
    {
        if (Locked) return;
        if (!game.Tree.Maps.TryGetValue(map, out var info) || !info.IsMap) return;
        (_newAreaMap, _newAreaOn, _newAreaName, _openNewArea) = (map, work.Text!.MapName(map), $"AREA{game.Tree.FreeId():0000}", true);
    }

    private void CreateArea(Game game)
    {
        if (Locked || !ShowMap(game, _newAreaMap)) return;
        if (Map is not { } map || game.Tree.AddArea(map.Id, _newAreaName.Trim(), 0, 0, map.Width, map.Height) is not { } area) return;
        work.Log.Log($"Made area {area.Id:0000} {area.Name} on map {map.Id:0000}.");
        TreeChanged();
        ShowArea(area, reveal: false);
        _scrollTreeToMap = true;
    }

    private void DrawTreeDialogs(Game game)
    {
        DrawNewMap(game, OpenAsked("New map", ref _openNew));
        DrawNewArea(game, OpenAsked("New area", ref _openNewArea));
        DrawRename(game, OpenAsked("###rename_node", ref _openRename));
        DrawDelete(game, OpenAsked("###delete_node", ref _openDelete));
        DrawShift(OpenAsked("Shift map", ref _openShift));
    }

    private void DescribeDelete(Game game)
    {
        _deleteArea = game.Tree.Maps.TryGetValue(_deleteNode, out var deleted) && deleted.IsArea;
        var under = game.Tree.Subtree(_deleteNode).Skip(1).Select(id => game.Tree.Maps[id]).ToList();
        int maps = under.Count(n => n.IsMap), areas = under.Count - maps;
        string with = (maps, areas) switch
        {
            (0, 0) => "",
            (_, 0) => maps == 1 ? ", with the map under it" : $", with the {maps} maps under it",
            (0, _) => areas == 1 ? ", with its area" : $", with its {areas} areas",
            _ => $", with the {Words.Counted(maps, "map")} and {Words.Counted(areas, "area")} under it",
        };
        _deleteText = $"Delete {(_deleteArea ? "area" : "map")} {work.Text!.MapName(_deleteNode)}{with}?";
        _deleteFiles = under.Append(deleted).Any(node => node is { IsArea: false } && game.MapFiles.ContainsKey(node.Id));
    }

    private void DrawNewMap(Game game, bool appearing)
    {
        if (!BeginDialog("New map")) return;
        float label = LabelWidth("Tileset", "Under", "Name", "Size"), field = Em(NameWidth), inner = InnerGap;
        FormLabel("Name", label);
        ImGui.SetNextItemWidth(field);
        if (appearing) ImGui.SetKeyboardFocusHere();
        Input("##new_name", ref _newName);
        StoredNote("name", _newName, game.Encoding, field, label);

        FormLabel("Under", label);
        ImGui.SetNextItemWidth(field);
        int parentAt = Math.Max(0, _parents.IndexOf(_newParent));
        int picked = NamePicker.Pick("##new_parent", _parentName!(parentAt), _parents.Count, _parentName!, parentAt);
        if (picked >= 0) _newParent = _parents[picked];

        FormLabel("Tileset", label);
        TilesetPicker("##new_chipset", ref _newChipset, field - NumberWidth - inner);

        FormLabel("Size", label);
        SizeInputs(ref _newWidth, ref _newHeight);
        ImGui.SameLine();
        ColoredText(Gray, "squares; a screen is 20 x 15");

        if (DialogButtons("Create", ready: _newName.Trim().Length > 0)) CreateMap(game);
        ImGui.EndPopup();
    }

    private void DrawNewArea(Game game, bool appearing)
    {
        if (!BeginDialog("New area")) return;
        float label = LabelWidth("Name", "Map");
        FormLabel("Name", label);
        ImGui.SetNextItemWidth(Em(NameWidth));
        if (appearing) ImGui.SetKeyboardFocusHere();
        Input("##new_area_name", ref _newAreaName);
        StoredNote("name", _newAreaName, game.Encoding, Em(NameWidth), label);
        FormLabel("Map", label);
        ImGui.TextUnformatted(_newAreaOn);

        if (DialogButtons("Create", ready: _newAreaName.Trim().Length > 0)) CreateArea(game);
        ImGui.EndPopup();
    }

    private void DrawRename(Game game, bool appearing)
    {
        if (appearing) _renameArea = game.Tree.Maps.TryGetValue(_renameNode, out var renamed) && renamed.IsArea;
        if (!BeginDialog(_renameArea ? "Rename area###rename_node" : "Rename map###rename_node")) return;
        ImGui.SetNextItemWidth(Em(NameWidth));
        if (appearing) ImGui.SetKeyboardFocusHere();
        Input("##rename", ref _renameText);
        StoredNote("name", _renameText, game.Encoding, Em(NameWidth));
        if (DialogButtons("Rename"))
        {
            game.Tree.Rename(_renameNode, Transcode.Stored(_renameText, game.Encoding));
            TreeChanged();
        }
        ImGui.EndPopup();
    }

    private void DrawDelete(Game game, bool appearing)
    {
        if (appearing) DescribeDelete(game);
        if (!BeginDialog(_deleteArea ? "Delete area###delete_node" : "Delete map###delete_node")) return;
        ImGui.TextUnformatted(_deleteText);
        if (_deleteFiles && (game.Delta != null || work.Settings.KeepDeleted))
            ColoredText(Gray, game.Delta != null ? $"The map files in the {Words.Delta} folder are deleted. The game folder keeps its own."
                                                 : "The map files are kept in the game folder with \".deleted\" added to their names.");
        if (DangerButtons("Delete")) DeleteMaps(game, _deleteNode);
        ImGui.EndPopup();
    }

    private void DrawShift(bool appearing)
    {
        if (!BeginDialog("Shift map")) return;
        float label = LabelWidth("Shift direction", "Tile count");
        float across = OptionRow.ControlWidth("Left", null) + OptionGap + OptionRow.ControlWidth("Right", null);
        float between = Whole((across - MathF.Max(OptionRow.ControlWidth("Up", null), OptionRow.ControlWidth("Down", null))) * 0.5f);
        FormLabel("Shift direction", label);
        float start = ImGui.GetCursorPosX();
        ImGui.SetCursorPosX(start + between);
        if (ImGui.RadioButton("Up", _shiftDirection == 0)) _shiftDirection = 0;
        ImGui.SetCursorPosX(start);
        if (ImGui.RadioButton("Left", _shiftDirection == 1)) _shiftDirection = 1;
        ImGui.SameLine(0, OptionGap);
        if (ImGui.RadioButton("Right", _shiftDirection == 2)) _shiftDirection = 2;
        ImGui.SetCursorPosX(start + between);
        if (ImGui.RadioButton("Down", _shiftDirection == 3)) _shiftDirection = 3;

        FormLabel("Tile count", label);
        ImGui.SetNextItemWidth(ShortNumberWidth);
        if (appearing) ImGui.SetKeyboardFocusHere();
        WholeNumber("##shift_count", ref _shiftCount);
        bool sideways = _shiftDirection is 1 or 2;
        _shiftCount = Math.Clamp(_shiftCount, 1, Map is { } open ? sideways ? open.Width : open.Height : 1);

        if (DialogButtons() && Map is { } map)
        {
            int by = _shiftDirection is 0 or 1 ? -_shiftCount : _shiftCount;
            ShiftMap(map, sideways ? by : 0, sideways ? 0 : by);
        }
        ImGui.EndPopup();
    }

    private void CreateMap(Game game, bool force = false)
    {
        if (Locked) return;
        work.TrySave("make the map", force, () =>
        {
            var info = game.CreateMap(_newParent, _newName.Trim(), _newChipset, _newWidth, _newHeight, work.Settings.SaveBackups, force: force);
            work.Log.Log($"Made map {info.Id:0000} {info.Name}, {_newWidth} x {_newHeight}.");
            TreeChanged();
            work.GameChanged();
            work.Reindex([info.Id]);
            OpenTab(game, info.Id);
        }, () =>
        {
            if (ReferenceEquals(work.Game, game)) CreateMap(game, force: true);
        });
    }

    private void DeleteMaps(Game game, int id, bool force = false)
    {
        if (Locked) return;
        work.TrySave("delete the map", force, () =>
        {
            int parent = game.Tree.Maps.TryGetValue(id, out var info) ? info.Parent : 0;
            bool area = info is { IsArea: true };
            var gone = game.DeleteMaps(id, work.Settings.SaveBackups, work.Settings.KeepDeleted, force);
            foreach (int map in gone)
            {
                Drop(map);
                _tabs.Close(_tabs.IndexOf(map));
            }
            work.Log.Log(area ? $"Deleted area {id:0000}."
                : gone.Count == 1 ? $"Deleted map {id:0000}." : $"Deleted map {id:0000} and the {gone.Count - 1} under it.");
            TreeChanged();
            work.GameChanged();
            if (gone.Contains(_area)) _area = 0;
            if (!area) work.Reindex(gone);
            if (Map is not { } open || !gone.Contains(open.Id))
            {
                TabsChanged();
                return;
            }
            (_doc, _stroking) = (null, false);
            Deselect();
            _scene?.Dispose();
            _scene = null;
            if (_tabs.Current == null && game.HasMap(parent)) _tabs.Open(parent);
            Follow(game);
        }, () =>
        {
            if (ReferenceEquals(work.Game, game)) DeleteMaps(game, id, force: true);
        });
    }
}
