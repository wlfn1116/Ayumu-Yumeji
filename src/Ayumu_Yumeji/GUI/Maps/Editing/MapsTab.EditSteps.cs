using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private interface IEdit
    {
        void Apply(MapsTab tab, Map map, bool again);
    }

    private sealed class TileEdit : IEdit
    {
        public readonly List<(int Index, bool Upper, ushort Old, ushort New)> Cells = [];

        public void Apply(MapsTab tab, Map map, bool again)
        {
            foreach (var (index, upper, old, now) in Cells)
            {
                int x = index % map.Width, y = index / map.Width;
                if (upper) map.SetUpper(x, y, again ? now : old);
                else map.SetLower(x, y, again ? now : old);
                tab._rebake.Add((x / MapScene.ChunkTiles, y / MapScene.ChunkTiles));
            }
            tab.Rebake();
        }
    }

    private abstract class TypedEdit : IEdit
    {
        public uint Field;

        public abstract void Apply(MapsTab tab, Map map, bool again);
    }

    private sealed class EventEdit(int id, MapEvent? before, MapEvent? after) : TypedEdit
    {
        public int Id => id;
        public MapEvent? After = after;
        public long At = Environment.TickCount64;
        public bool Open = true;

        public bool Nothing => before != null && After != null && before.Same(After);

        public override void Apply(MapsTab tab, Map map, bool again)
        {
            Open = false;
            map.Restore(id, again ? After : before);
            tab.EventsChanged(map);
        }
    }

    private sealed class GroupEdit(List<EventEdit> edits) : IEdit
    {
        public readonly List<EventEdit> Edits = edits;

        public void Apply(MapsTab tab, Map map, bool again)
        {
            if (again)
                foreach (var edit in Edits) edit.Apply(tab, map, again);
            else
                for (int i = Edits.Count - 1; i >= 0; i--) Edits[i].Apply(tab, map, again);
        }
    }

    private sealed class SizeEdit(int width, int height, ushort[] lower, ushort[] upper, int newWidth, int newHeight, ushort[] newLower, ushort[] newUpper) : IEdit
    {
        public void Apply(MapsTab tab, Map map, bool again)
        {
            if (again) map.SetLayers(newWidth, newHeight, [.. newLower], [.. newUpper]);
            else map.SetLayers(width, height, [.. lower], [.. upper]);
            tab._reshaped = true;
        }
    }

    private sealed class SettingsEdit(MapSettings before, MapSettings after) : TypedEdit
    {
        public MapSettings After = after;

        public bool Nothing => before == After;

        public override void Apply(MapsTab tab, Map map, bool again)
        {
            map.Set(again ? After : before);
            tab._reshaped = true;
        }
    }

    private sealed class ShiftEdit(int dx, int dy, (int Id, int X, int Y)[] outside) : IEdit
    {
        public void Apply(MapsTab tab, Map map, bool again)
        {
            int x = again ? dx : -dx, y = again ? dy : -dy;
            map.Shift(x, y);
            if (!again)
                foreach (var (id, wasX, wasY) in outside)
                    if (map.Events.TryGetValue(id, out var ev)) map.MoveEvent(ev, wasX, wasY);
            tab.MoveStarts(map, x, y);
            tab.Redraw(map);
        }
    }

    private sealed class DungeonEdit(TileEdit tiles, (int Id, ReadOnlyMemory<byte>? Data)[] before, (int Id, ReadOnlyMemory<byte>? Data)[] after) : IEdit
    {
        public void Apply(MapsTab tab, Map map, bool again)
        {
            tiles.Apply(tab, map, again);
            map.SetDungeonFields(again ? after : before);
        }
    }

    private sealed class Linked(string name)
    {
        public readonly string Name = name;
        public readonly List<(Doc Doc, LinkedEdit Edit)> Maps = [];
        public readonly SortedSet<int> Without = [];
        public readonly List<RecordEdit> Records = [];

        public void Exclude(Doc doc)
        {
            Maps.RemoveAll(part => ReferenceEquals(part.Doc, doc));
            Without.Add(doc.Map.Id);
        }
    }

    private sealed class LinkedEdit(Linked change, IEdit inner) : IEdit
    {
        public readonly Linked Change = change;

        public bool Touches => inner is not GroupEdit { Edits.Count: 0 };

        public void Apply(MapsTab tab, Map map, bool again) => inner.Apply(tab, map, again);
    }

    private sealed class Doc(Map map)
    {
        public readonly Map Map = map;
        public readonly List<IEdit> Undo = [], Redo = [];
        public IEdit? SavedAt;
        public bool SavedLost;
        public readonly List<(int X, int Y, int Width, int Height)> StartShifts = [];

        public bool AtSaved => !SavedLost && SinceSaved(out _)?.Exists(Touches) == false;

        public static bool Touches(IEdit edit) => edit is not LinkedEdit { Touches: false };

        public List<IEdit>? SinceSaved(out bool undone)
        {
            undone = SavedAt != null && Redo.Contains(SavedAt);
            return undone ? Redo[Redo.IndexOf(SavedAt!)..] : SavedAt == null || Undo.Contains(SavedAt) ? Undo[(Undo.IndexOf(SavedAt!) + 1)..] : null;
        }

        public void ClearRedo()
        {
            Unlink(Redo);
            Redo.Clear();
        }

        public void Unlink()
        {
            Unlink(Undo);
            Unlink(Redo);
        }

        private void Unlink(List<IEdit> edits)
        {
            foreach (var part in edits.OfType<LinkedEdit>()) part.Change.Exclude(this);
        }

        public void MarkSaved()
        {
            (SavedAt, SavedLost) = (Undo.Count > 0 ? Undo[^1] : null, false);
            if (SavedAt is EventEdit last) last.Open = false;
            StartShifts.Clear();
        }
    }
}
