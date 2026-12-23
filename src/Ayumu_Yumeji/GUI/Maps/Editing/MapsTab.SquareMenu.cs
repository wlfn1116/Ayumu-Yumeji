using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private static readonly string[]? Facings = Array.Find(CommandForms.Of(Cmd.Teleport)?.Params ?? [], static param => param.Kind == ParamKind.Options)?.Choices;

    private (int X, int Y) _menuTile;
    private string[] _templates = [];

    private void OpenSquareMenu(Map map, (int X, int Y) square, (Vector2 At, Vector2 Pivot)? at)
    {
        var here = EventsAt(map, square).ToList();
        if (here.Find(e => _chosen.ContainsKey(e.Id)) is { } chosen)
        {
            if (!here.Exists(e => e.Id == _selected)) SetSelected(chosen.Id);
        }
        else if (here.Count > 0) Select(here[0].Id, square);
        (_menuTile, _menuAt, _templates) = (Own(map, square), at, Templates());
        ImGui.OpenPopup("##square_menu");
    }

    private void DrawSquareMenu(Game game, Map map)
    {
        if (_menuAt is { } at) ImGui.SetNextWindowPos(at.At, ImGuiCond.Appearing, at.Pivot);
        if (!ImGui.BeginPopup("##square_menu")) return;
        ColoredText(Gray, $"Square ({_menuTile.X}, {_menuTile.Y})");
        ImGui.Separator();
        var here = EventsAt(map, _menuTile).ToList();
        var onSquare = here.Find(e => e.Id == _selected) ?? here.Find(e => _chosen.ContainsKey(e.Id)) ?? here.FirstOrDefault();
        foreach (var ev in here)
            if (ev != onSquare && ImGui.MenuItem($"Select {EventLabel(ev)}##select{ev.Id}")) Select(ev.Id);
        bool free = onSquare == null;
        string chosen = !free && _chosen.Count > 1 ? Words.Counted(_chosen.Count, "event") : "event";
        CopyItems(map, chosen, free);
        TemplateItems(map, free);
        if (onSquare != null) MakeItems(game, map, onSquare);
        SelectionItems(map, chosen, free);
        ImGui.Separator();
        TransferItems(game, map, free);
        ImGui.Separator();
        PlaceItems(game, map);
        if (work.Save is { } save) SaveItems(map, save);
        ImGui.Separator();
        if (ImGui.MenuItem("Save the map as a picture...")) ExportPicture(game, map);
        ExplorerMenu(map.Id, game.MapFiles.ContainsKey(map.Id));
        ImGui.EndPopup();
    }

    private void CopyItems(Map map, string chosen, bool free)
    {
        var (x, y) = _menuTile;
        var clipped = CopiedEvents?.Events ?? [];
        bool several = clipped.Length > 1;
        if (ImGui.MenuItem("New event", "", false, free && !Locked)) NewEvent(map, x, y);
        if (MenuItem($"Cut {chosen}###cut_events", "Ctrl+X", false, !free && !Locked)) CutEvents(map);
        if (MenuItem($"Copy {chosen}###copy_events", "Ctrl+C", false, !free)) CopyEvents(map);
        if (MenuItem($"Paste {(several ? Words.Counted(clipped.Length, "event") : "event")}###paste_events", "Ctrl+V", false, !Locked && MapEdits.Pastes(map, clipped, x, y, Around)))
            PasteEvents(map, (x, y));
        if (ImGui.MenuItem(several ? "Scatter copies of the copied events...###scatter" : "Scatter copies of the copied event...###scatter", "", false,
                clipped.Length > 0 && !Locked))
            (_scatterAt, _openScatter) = ((x, y), true);
        Tip(several ? "Places copies of the copied events on random free squares around this one. Each copy is one of them, picked at random."
            : "Places copies of the copied event on random free squares around this one.", disabled: true);
    }

    private void TemplateItems(Map map, bool free)
    {
        if (!ImGui.BeginMenu("Place a template", free && _templates.Length > 0 && !Locked)) return;
        foreach (string path in _templates)
            if (ImGui.MenuItem(Path.GetFileNameWithoutExtension(path))) PlaceTemplate(map, path, _menuTile.X, _menuTile.Y);
        ImGui.EndMenu();
    }

    private void MakeItems(Game game, Map map, MapEvent ev)
    {
        if (ImGui.MenuItem("Save the event as a template...")) (_templateOf, _templateName, _openTemplate) = (ev.Id, ev.Name, true);
        if (!work.Settings.Experiment("rare_and_chaser")) return;
        var index = work.FullIndex;
        if (ImGui.MenuItem("Make the event rare...", "", false, !Locked && index != null))
            (_rareOf, _rareVariable, _rareCommons, _openRare) = (ev.Id, FreeVariable(game, index!), null, true);
        Tip(index == null ? work.MapsUnread : "The event appears only 1 time in N when the player enters the map.", disabled: index == null);
        if (ImGui.MenuItem("Make the event a chaser...", "", false, !Locked))
        {
            _chaserOf = ev.Id;
            _transferTo.Ask(ChaserField, "Chaser sends the player to", map.Id, _menuTile.X, _menuTile.Y);
        }
        Tip("The event chases the player and, when it touches them, sends them to a place you pick.");
    }

    private void SelectionItems(Map map, string chosen, bool free)
    {
        if (MenuItem($"Delete {chosen}###delete_events", "Del", false, !free && !Locked)) DeleteEvents(map, Chosen(map));
        if (MenuItem("Select all", "Ctrl+A", false, map.Events.Count > 0)) SelectAll(map);
        if (!free || Chosen(map) is not { Count: > 0 } moving) return;
        var (dx, dy) = MapEdits.Offset([.. moving.Select(ev => ChosenAt(map, ev))], _menuTile.X, _menuTile.Y);
        if (ImGui.MenuItem(moving.Count == 1 ? $"Move EV{moving[0].Id:0000} here###move_here" : $"Move {Words.Counted(moving.Count, "event")} here###move_here", "", false,
                !Locked && MapEdits.Fits(map, moving, dx, dy, Around)))
            MoveEvents(map, moving, dx, dy);
    }

    private void TransferItems(Game game, Map map, bool free)
    {
        var (x, y) = _menuTile;
        void Ask(uint field, string title, string[]? directions = null)
        {
            _transferFrom = (x, y);
            _transferTo.Ask(field, title, map.Id, x, y, directions: directions);
        }
        var facings = game.Database.Is2003 ? Facings : null;
        if (ImGui.MenuItem("Create transfer event...", "", false, free && !Locked)) Ask(TransferField, CommandEdit.Name(Cmd.Teleport), facings);
        if (ImGui.MenuItem("Create transfer events both ways...", "", false, free && !Locked)) Ask(PairField, CommandEdit.Name(Cmd.Teleport), facings);
        Tip("Makes a transfer event here and a matching one at the destination that leads back.", disabled: true);
        bool edge = x == 0 || y == 0 || x == map.Width - 1 || y == map.Height - 1;
        if (ImGui.MenuItem("Create exits along this edge...", "", false, edge && !Locked)) Ask(EdgeField, "Exits along the edge");
        Tip("Fills this edge with transfer events to another map, and that map's facing edge with ones back. Pick where this square leads; the rest of the edge follows.", disabled: true);
    }

    private void PlaceItems(Game game, Map map)
    {
        var (x, y) = _menuTile;
        foreach (var link in _links.Where(l => l.X == x && l.Y == y).DistinctBy(l => (l.ToMap, l.ToX, l.ToY)))
            if (ImGui.MenuItem($"Go to {work.Text!.MapName(link.ToMap)} ({link.ToX}, {link.ToY})"))
                work.Asks.Put(new MapTarget(link.ToMap, link.ToX, link.ToY));
        if (ImGui.MenuItem("Copy coordinates")) ImGui.SetClipboardText($"{map.Id}, {x}, {y}");
        if (ImGui.MenuItem("Set player starting position", "", false, game.Tree.StartOf(0) != (map.Id, x, y) && !Locked)) work.SetStart(0, map.Id, x, y);
        if (ImGui.MenuItem("Set vehicle starting position...", "", false, !Locked)) (_vehicleAt, _openVehicle) = ((x, y), true);
        if (ImGui.MenuItem("Play from here")) work.Play((map.Id, x, y), testMode: false);
        if (ImGui.MenuItem("Play from here in test mode")) work.Play((map.Id, x, y), testMode: true);
    }

    private void SaveItems(Map map, SaveFile save)
    {
        var (x, y) = _menuTile;
        ImGui.Separator();
        if (ImGui.MenuItem("Move the party here", "", false, !Locked))
        {
            save.MoveParty(map.Id, x, y, map.Width, map.Height);
            work.SaveChanged();
            work.Log.Log($"Moved the party to map {map.Id:0000} ({x}, {y}) in the open save. Save it on the Save tab to keep this.");
        }
        Tip("Changes where the open save starts. If the save was made during an event, that event is lost.");
        if (!IsYume2kki || !ImGui.MenuItem("Set the phone shortcut here", "", false, !Locked)) return;
        var shortcut = work.Profile.ShortcutVariables;
        save.SetVariable(shortcut.Map, map.Id);
        save.SetVariable(shortcut.X, x);
        save.SetVariable(shortcut.Y, y);
        work.SaveChanged();
        work.Log.Log($"The phone in Urotsuki's Dream Apartments leads to map {map.Id:0000} at ({x}, {y}) in the open save.");
    }

    private void ExportPicture(Game game, Map map)
    {
        if (!NativeDialogs.SavePngFile($"Map{map.Id:0000}.png", out string path)) return;
        var pages = work.Pages;
        var log = work.Log;
        _ = Task.Run(() =>
        {
            try
            {
                var picture = MapPicture.Render(game, map, pages);
                PngWriter.Save(path, picture.Pixels, picture.Width, picture.Height);
                log.Log($"Saved map {map.Id:0000} as {path} ({picture.Width} x {picture.Height}).");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or OutOfMemoryException)
            {
                log.LogError($"Could not save the picture: {ex.Message}");
            }
        });
    }
}
