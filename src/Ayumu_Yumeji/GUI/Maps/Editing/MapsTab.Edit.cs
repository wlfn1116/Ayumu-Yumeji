using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private EditLayer _layer = EditLayer.Events;
    private Tool _tool = Tool.Pencil;
    private bool _paletteUpper, _selectsEvents;
    private Brush _lowerBrush = new(1, 1, [Autotile.Plain(18)], 0, 3), _upperBrush = new(1, 1, [TileId.Upper], 0, 0);
    private readonly Dictionary<int, Doc> _unsaved = [];
    private readonly Dictionary<int, Doc> _kept = [];
    private Doc? _doc;
    private bool _reshaped;
    private readonly HashSet<(int X, int Y)> _rebake = [];

    private enum EditLayer { Lower, Upper, Events }
    private enum Tool { Select, Pencil, Line, Curve, Rectangle, Oval, Fill }

    private bool Locked => work.ReadOnly;

    private void SetLayer(EditLayer layer)
    {
        if (_layer == layer) return;
        FinishStroke();
        if (_layer == EditLayer.Events) (_selecting, _dragEvent, _collapse) = (false, 0, 0);
        _layer = layer;
        if (layer == EditLayer.Events)
        {
            Deselect();
            if (_tabShown == TilesTab) _tabAsked = EventTab;
        }
        else
        {
            _paletteUpper = layer == EditLayer.Upper;
            _tabAsked = TilesTab;
            if (work.Settings.OneLayer) Reselect();
        }
    }

    private void SetTool(Tool tool)
    {
        if (_tool == tool) return;
        FinishStroke();
        Deselect();
        _tool = tool;
    }

    private sealed record Brush(int Width, int Height, ushort[] Tiles, int Column, int Row, (int X, int Y)[]? Cells = null);

    private Brush Current => _layer == EditLayer.Upper ? _upperBrush : _lowerBrush;

    public int Unsaved => _unsaved.Count + (_doc is { Map.Dirty: true } doc && !_unsaved.ContainsKey(doc.Map.Id) ? 1 : 0) + (work.TreeUnsaved ? 1 : 0);

    public IEnumerable<string> UnsavedFiles
    {
        get
        {
            var maps = new SortedDictionary<int, string>();
            foreach (var (id, kept) in _unsaved) maps[id] = kept.Map.File.Name;
            if (_doc is { Map.Dirty: true } doc) maps[doc.Map.Id] = doc.Map.File.Name;
            return work.TreeUnsaved ? maps.Values.Append(work.Game!.Tree.File.Name) : maps.Values;
        }
    }

    private bool Changed(int id) => _unsaved.ContainsKey(id) || (_doc is { Map.Dirty: true } doc && doc.Map.Id == id);

    private Doc? Edited(int id) => _doc is { } open && open.Map.Id == id ? open : _unsaved.GetValueOrDefault(id);

    private void Shelve()
    {
        if (_doc != null) Keep(_doc);
    }

    private void Keep(Doc doc)
    {
        int id = doc.Map.Id;
        _unsaved.Remove(id);
        _kept.Remove(id);
        if (doc.Map.Dirty) _unsaved[id] = doc;
        else if (Keeps(doc)) _kept[id] = doc;
    }

    private void Drop(int id)
    {
        if (_doc is { } open && open.Map.Id == id) open.Unlink();
        if (_unsaved.Remove(id, out var doc)) doc.Unlink();
        if (_kept.Remove(id, out doc)) doc.Unlink();
    }

    private bool Keeps(Doc doc) =>
        doc.Undo.Exists(e => e is LinkedEdit) || doc.Redo.Exists(e => e is LinkedEdit) || (_tabs.Holds(doc.Map.Id) && (doc.Undo.Count > 0 || doc.Redo.Count > 0));

    public void Record(string name, IReadOnlyList<EventChange> changes, IReadOnlyList<RecordEdit>? records = null, bool merge = false)
    {
        var parts = new List<(Doc Doc, List<EventEdit> Edits)>();
        foreach (var change in changes)
        {
            var edit = new EventEdit(change.Id, change.Before, change.After) { Open = merge };
            if (parts.FindIndex(part => ReferenceEquals(part.Doc.Map, change.Map)) is >= 0 and int at) parts[at].Edits.Add(edit);
            else parts.Add((DocOf(change.Map) ?? new Doc(change.Map), [edit]));
        }
        if (Map is { } shown && parts.Exists(part => ReferenceEquals(part.Doc.Map, shown))) EventsChanged(shown);
        if (parts.Count == 0 && records is { Count: > 0 } && _doc is { } open) parts.Add((open, []));
        static EditStep One(List<EventEdit> edits) => edits.Count == 1 ? edits[0] : new GroupEdit(edits);
        if (parts.Count == 1 && records is not { Count: > 0 })
        {
            if (!merge || !Fold(parts[0].Doc, parts[0].Edits)) PushTo(parts[0].Doc, One(parts[0].Edits));
            return;
        }
        var linked = new Linked(name);
        linked.Records.AddRange(records ?? []);
        foreach (var (doc, edits) in parts)
        {
            var part = new LinkedEdit(linked, One(edits));
            linked.Maps.Add((doc, part));
            PushTo(doc, part);
        }
    }

    private void Relink(Linked change, bool again)
    {
        foreach (var (doc, _) in change.Maps.FindAll(part => _kept.ContainsValue(part.Doc) && !UpToDate(part.Doc))) Drop(doc.Map.Id);
        bool one = change.Without.Count == 1;
        string others = $"{(one ? "map" : "maps")} {Words.Listed(change.Without.Select(id => id.ToString("0000")))}";
        if (again && change.Without.Count > 0)
        {
            work.Log.LogWarning($"Can't redo {change.Name}: {others} {(one ? "has" : "have")} been changed since.");
            return;
        }
        foreach (var (doc, part) in change.Maps)
        {
            var from = again ? doc.Redo : doc.Undo;
            if (from.Count > 0 && ReferenceEquals(from[^1], part)) continue;
            work.Log.LogWarning(again ? $"Can't redo {change.Name}: map {doc.Map.Id:0000} has earlier changes to redo first."
                : $"Can't undo {change.Name}: map {doc.Map.Id:0000} has changes made after it. Undo those first.");
            return;
        }
        var db = work.Game?.Database;
        if (change.Records.Count > 0 && (db == null || !ApplyRecords(db, change, again)))
        {
            work.Log.LogWarning($"Can't {(again ? "redo" : "undo")} {change.Name}: the database was changed after it.");
            return;
        }
        foreach (var (doc, _) in change.Maps)
        {
            var (from, to) = again ? (doc.Redo, doc.Undo) : (doc.Undo, doc.Redo);
            Pass(from, to).Apply(this, doc.Map, again);
            if (doc.AtSaved) doc.Map.MarkUnchanged();
            if (!ReferenceEquals(doc, _doc)) Keep(doc);
        }
        if (db != null && change.Records.Count > 0)
        {
            db.Refresh();
            work.GameChanged();
        }
        Shelve();
        work.Log.Log($"{(again ? "Redid" : "Undid")} {change.Name}{(change.Without.Count > 0 ? $", but not on {others}" : "")}.");
    }

    private static bool ApplyRecords(Database db, Linked change, bool again)
    {
        if (!change.Records.TrueForAll(r => r.Holds(db, after: !again))) return false;
        foreach (var record in change.Records) record.Apply(db, again);
        return true;
    }

    private void Rebake()
    {
        if (_scene is { } scene)
            foreach (var (cx, cy) in _rebake) scene.InvalidateChunk(cx, cy);
        _rebake.Clear();
    }

    private void Push(EditStep edit)
    {
        if (_doc != null) PushTo(_doc, edit);
    }

    private void PushTo(Doc doc, EditStep edit)
    {
        doc.Undo.Add(edit);
        StartAnew(doc);
        int most = work.Settings.UndoSteps;
        while (most > 0 && doc.Undo.Count > most)
        {
            if (ReferenceEquals(doc.Undo[0], doc.SavedAt)) doc.SavedAt = null;
            else if (doc.SavedAt == null && Doc.Touches(doc.Undo[0])) doc.SavedLost = true;
            if (doc.Undo[0] is LinkedEdit part) part.Change.Exclude(doc);
            doc.Undo.RemoveAt(0);
        }
        if (!ReferenceEquals(doc, _doc)) Keep(doc);
    }

    private void TakeBack()
    {
        if (Locked || _stroking) return;
        bool undone = _selection is { Edit: null } || _bending != null;
        if (!undone && StepInTree(again: false)) return;
        Deselect();
        if (undone || _doc is not { Undo: [.., var edit] } doc) return;
        if (edit is LinkedEdit linked)
        {
            Relink(linked.Change, again: false);
            return;
        }
        Pass(doc.Undo, doc.Redo).Apply(this, doc.Map, again: false);
        Settle(doc);
    }

    private void MakeAgain()
    {
        if (Locked || _stroking || StepInTree(again: true) || _doc is not { Redo: [.., var edit] } doc) return;
        Deselect();
        if (edit is LinkedEdit linked)
        {
            Relink(linked.Change, again: true);
            return;
        }
        Pass(doc.Redo, doc.Undo).Apply(this, doc.Map, again: true);
        Settle(doc);
    }

    private void Settle(Doc doc)
    {
        if (doc.AtSaved) doc.Map.MarkUnchanged();
        Shelve();
    }

    private void EventsChanged(Map map)
    {
        if (!ReferenceEquals(map, Map)) return;
        _shownFor = default;
        _eventRows = null;
        _mapConditionsOf = default;
        _headEvent = _pagesOf = null;
        _factsOf = null;
        _linksMap = -1;
        _facts = Facts(map);
        foreach (int id in _chosen.Keys)
            if (!map.Events.ContainsKey(id)) _chosen.Remove(id);
        KeepSelected();
    }

    private static string Facts(Map map) => $"{map.Width} x {map.Height}, tileset {map.ChipsetId}, {Words.Counted(map.Events.Count, "event")}";

    private void Commit(Map map, MapEvent ev, MapEvent before, bool merge = true)
    {
        map.Touch(ev);
        var after = ev.Clone();
        var edit = new EventEdit(ev.Id, before, after) { Open = merge, Field = merge ? ImGuiP.GetActiveID() : 0 };
        bool folded = merge && _doc is { } doc && Fold(doc, [edit]);
        if (!folded && !before.Same(after)) Push(edit);
        else if (!folded && _doc is { } same) Settle(same);
        EventsChanged(map);
    }

    private bool Fold(Doc doc, List<EventEdit> edits)
    {
        if (doc.Undo.Count == 0 || ReferenceEquals(doc.Undo[^1], doc.SavedAt)) return false;
        List<EventEdit> last = doc.Undo[^1] switch { EventEdit one => [one], GroupEdit group => group.Edits, _ => [] };
        long now = Environment.TickCount64;
        if (last.Count != edits.Count) return false;
        for (int i = 0; i < edits.Count; i++)
            if (last[i] is not { Open: true } old || old.Id != edits[i].Id ||
                !(now - old.At < 1500 || (old.Field != 0 && (edits[i].Field == old.Field || edits[i].Field == 0)))) return false;
        for (int i = 0; i < edits.Count; i++) (last[i].After, last[i].At, last[i].Field) = (edits[i].After, now, edits[i].Field);
        StartAnew(doc);
        if (last.TrueForAll(old => old.Nothing))
        {
            doc.Undo.RemoveAt(doc.Undo.Count - 1);
            Settle(doc);
        }
        return true;
    }

    private void EndTyping()
    {
        if (_doc is { Undo: [.., TypedEdit { Field: not 0 } typed] } && typed.Field != ImGuiP.GetActiveID()) typed.Field = 0;
    }

    private void ChangeSettings(Map map, MapSettings to)
    {
        var before = map.Settings;
        if (Locked || to == before) return;
        if (to.ScrollType != before.ScrollType) Deselect();
        map.Set(to);
        _reshaped = true;
        uint field = ImGuiP.GetActiveID();
        if (field == 0 || _doc is not { AtSaved: false, Undo: [.., SettingsEdit last] } doc || last.Field != field)
        {
            Push(new SettingsEdit(before, to) { Field = field });
            return;
        }
        last.After = to;
        StartAnew(doc);
        if (!last.Nothing) return;
        doc.Undo.RemoveAt(doc.Undo.Count - 1);
        Settle(doc);
    }

    private void Resize(Map map, int width, int height)
    {
        if (Locked || width == map.Width && height == map.Height) return;
        Deselect();
        var (oldWidth, oldHeight, lower, upper) = (map.Width, map.Height, map.Lower, map.Upper);
        map.Resize(width, height, Ground());
        Push(new SizeEdit(oldWidth, oldHeight, lower, upper, map.Width, map.Height, [.. map.Lower], [.. map.Upper]));
        _reshaped = true;
    }

    private void GenerateDungeon(Map map, DungeonSettings settings)
    {
        if (Locked || _doc is not { } doc || !ReferenceEquals(doc.Map, map)) return;
        Deselect();
        var (lower, upper) = Dungeon.Generate(settings, map.Width, map.Height, new Random());
        var edit = new TileEdit();
        for (int i = 0; i < lower.Length; i++)
        {
            if (map.Lower[i] != lower[i]) edit.Cells.Add((i, false, map.Lower[i], lower[i]));
            if (map.Upper[i] != upper[i]) edit.Cells.Add((i, true, map.Upper[i], upper[i]));
        }
        var before = map.DungeonFields();
        map.SetDungeon(settings);
        edit.Apply(this, map, again: true);
        Push(new DungeonEdit(edit, before, map.DungeonFields()));
    }

    private void ShiftMap(Map map, int dx, int dy)
    {
        if (Locked || _doc is not { } doc || !ReferenceEquals(doc.Map, map)) return;
        Deselect();
        var outside = map.Events.Values.Where(e => !map.Holds(e.X, e.Y)).Select(e => (e.Id, e.X, e.Y)).ToArray();
        if (MoveStarts(map, dx, dy, shifted: map.Shift(dx, dy))) Push(new ShiftEdit(dx, dy, outside));
        Redraw(map);
    }

    private bool MoveStarts(Map map, int dx, int dy, bool shifted = true)
    {
        if (Locked || work.Game is not { } game || _doc is not { } doc || !ReferenceEquals(doc.Map, map)) return false;
        int edits = game.Tree.Edits;
        game.Tree.ShiftStarts(map.Id, dx, dy, map.Width, map.Height);
        shifted |= game.Tree.Edits != edits;
        if (shifted) doc.StartShifts.Add((game.Tree.Edits, dx, dy, map.Width, map.Height));
        return shifted;
    }

    private static void TakeBackStarts(Game game, Doc doc)
    {
        for (int i = doc.StartShifts.Count - 1; i >= 0; i--)
        {
            var (_, x, y, width, height) = doc.StartShifts[i];
            game.Tree.ShiftStarts(doc.Map.Id, -x, -y, width, height);
        }
        doc.StartShifts.Clear();
    }

    private void TakeBackRecords(Database db, Doc doc)
    {
        if (doc.SinceSaved(out bool again) is not { } steps) return;
        var own = steps.OfType<LinkedEdit>().Where(part => part.Change is { Records.Count: > 0, Maps.Count: 1, Without.Count: 0 }).SkipWhile(part => !part.Touches);
        bool changed = false;
        foreach (var change in own.Reverse().Select(part => part.Change))
            if (ApplyRecords(db, change, again)) changed = true;
            else work.Log.LogWarning($"The database keeps its part of {change.Name}: it was changed after it.");
        if (!changed) return;
        db.Refresh();
        work.GameChanged();
    }

    private void Redraw(Map map)
    {
        if (_scene is { } scene)
            for (int cy = 0; cy < scene.ChunksY; cy++)
                for (int cx = 0; cx < scene.ChunksX; cx++) scene.InvalidateChunk(cx, cy);
        EventsChanged(map);
    }

    private void Save(Map map)
    {
        if (!map.Dirty) return;
        if (SaveMap(map)) work.Reindex([map.Id]);
    }

    private void SaveShown(Game game)
    {
        work.WriteTree(game, again: true);
        if (Map is { } map) Save(map);
    }

    public void SaveAll()
    {
        if (work.Game is { } game) work.WriteTree(game, again: true);
        Shelve();
        Save([.. _unsaved.Values.Select(doc => doc.Map)]);
    }

    private void Save(IReadOnlyList<Map> maps)
    {
        var saved = new List<int>();
        foreach (var map in maps)
            if (SaveMap(map)) saved.Add(map.Id);
        if (saved.Count > 0) work.Reindex(saved);
    }

    public void Discard()
    {
        if (work.Game is { } game)
        {
            if (work.TreeUnsaved) DiscardTree(game.Tree.SavedEdits);
            foreach (int id in _unsaved.Keys.ToList()) DiscardMap(game, id);
            if (_doc is { Map.Dirty: true }) Revert(game);
            work.WriteTree(game);
        }
        foreach (var doc in _kept.Values)
            if (!ReferenceEquals(doc, _doc)) doc.Unlink();
        _unsaved.Clear();
        _kept.Clear();
    }

    private void DiscardTree(int savedEdits)
    {
        if (!work.ReloadTree()) return;
        foreach (var doc in _unsaved.Values.Append(_doc)) doc?.StartShifts.RemoveAll(shift => shift.TreeEdits > savedEdits);
    }

    private void DiscardMap(Game game, int id)
    {
        if (_doc is { Map.Dirty: true } open && open.Map.Id == id) Revert(game);
        else if (_unsaved.TryGetValue(id, out var doc)) GiveUp(game, doc);
    }

    private void GiveUp(Game game, Doc doc)
    {
        TakeBackRecords(game.Database, doc);
        Drop(doc.Map.Id);
        TakeBackStarts(game, doc);
    }

    private void Revert(Game game)
    {
        if (_doc is not { } doc) return;
        int id = doc.Map.Id;
        if (work.TryRead($"map {id:0000} again", () => game.LoadMap(id)) is not { } map) return;
        Replace(game, doc, map);
        work.Log.Log($"Map {id:0000} was reverted to its saved file.");
    }

    private void Replace(Game game, Doc doc, Map map)
    {
        GiveUp(game, doc);
        Deselect();
        _doc = new Doc(map);
        _stroking = false;
        _strokeOld.Clear();
        Rebuild(game, map);
    }

    public void Frame()
    {
        if (!work.Looking || work.Game is not { } game || !ReferenceEquals(_sceneGame, game)) return;
        foreach (var doc in _unsaved.Values)
            if (!ReferenceEquals(doc, _doc)) work.ChangedOutside(doc.Map.File, doc.Map.File.Now, dirty: true);
        if (_doc is not { } open || work.ReadChanged(open.Map.File, open.Map.File.Now, open.Map.Dirty, () => game.LoadMap(open.Map.Id)) is not { } map) return;
        Replace(game, open, map);
        work.Reindex([map.Id]);
    }

    private static bool UpToDate(Doc doc) => doc.Map.File.Now == doc.Map.File.Stamp;

    private void Rebuild(Game game, Map map)
    {
        _scene?.Dispose();
        _scene = new MapScene(game, map);
        _mapFactsOf = null;
        _settingsOf = null;
        EventsChanged(map);
    }
}
