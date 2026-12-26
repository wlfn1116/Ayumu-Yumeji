using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Workspace
{
    private readonly Background<GameIndex> _indexer = new();

    public bool IndexBuilding => _indexer.Running;

    public GameIndex? FullIndex => IndexBuilding ? null : Index;

    public string MapsUnread => IndexBuilding ? "The game's maps are still being read." : "The game's maps could not be read.";

    public string LeftOut(string done, List<int> maps, IEnumerable<DbSection> damaged)
    {
        var said = new List<string>();
        if (maps.Count == 1) said.Add($"Map {MapLabel(maps[0])} could not be read, so it isn't {done}.");
        else if (maps.Count > 1) said.Add($"{maps.Count} maps could not be read, so they aren't {done}: {Words.Listed(maps.Select(MapLabel))}.");
        foreach (var section in damaged) said.Add($"The {section.Label} data in the database is damaged, so it isn't {done}.");
        return string.Join(" ", said);
    }

    private readonly Background<MapGraph> _grapher = new();
    private (GameIndex Index, int Version)? _graphFor;
    private object? _progressBy;
    private readonly HashSet<int> _changedMaps = [];
    private bool _readAll = true, _maniacLoops;
    private int _databaseVersion;

    public void Frame(bool look)
    {
        Looking = look && Game != null;
        if (Looking) FollowOutside(Game!);
        Data.Frame();
        if (!ImGui.IsAnyItemActive() && Game is { Database: var db })
        {
            db.Refresh();
            if (_databaseVersion != db.Version) GameChanged();
        }
        if (Game is { Tree.Dirty: true } edited && !UI.Editing) WriteTree(edited);
        if (_indexer.TryTake(out var index, out var error)) IndexBuilt(index, error);
        else if (_indexer.Progress is var (done, total)) ShowProgress(_indexer, done, total, "Reading maps");
        if (Game is not { } game || Index is not { } indexed) return;
        if (!_indexer.Running && _maniacLoops != game.Runtime.ManiacLoops) Reindex([]);
        MakeGraph(game, indexed);
    }

    private void MakeGraph(Game game, GameIndex index)
    {
        int version = GameVersion;
        if (_graphFor is not { } making || !ReferenceEquals(making.Index, index) || making.Version != version)
        {
            var snapshot = GameSnapshot.Take(game);
            (_graphFor, making, GraphProblem) = ((index, version), (index, version), null);
            _grapher.Start((cancel, _) => MapGraph.Build(snapshot, index, cancel));
        }
        if (!_grapher.TryTake(out var graph, out var error)) return;
        if (graph != null) (Graph, GraphIndex) = (graph, making.Index);
        else
        {
            GraphProblem = $"The map graph could not be made: {error?.Message}";
            Log.LogError($"Could not make the map graph: {error?.Message}\n{error}");
        }
    }

    public WorkProgress? Progress { get; private set; }

    public void ShowProgress(object by, int done, int total, string label) => (_progressBy, Progress) = (by, new WorkProgress(done, total, label));

    public void EndProgress(object by)
    {
        if (ReferenceEquals(_progressBy, by)) (_progressBy, Progress) = (null, null);
    }

    public void Reindex()
    {
        _readAll = true;
        if (Game is { } game) BuildIndex(GameSnapshot.Take(game));
    }

    public void Reindex(IEnumerable<int> maps)
    {
        _changedMaps.UnionWith(maps);
        if (Game is { } game) BuildIndex(GameSnapshot.Take(game));
    }

    private void BuildIndex(GameSnapshot snapshot)
    {
        var before = _readAll ? null : Index;
        int[] changed = [.. _changedMaps];
        _maniacLoops = snapshot.ManiacLoops;
        _indexer.Start((cancel, progress) => GameIndex.Update(snapshot, before, changed, progress, cancel));
    }

    private void IndexBuilt(GameIndex? index, Exception? error)
    {
        EndProgress(_indexer);
        if (error != null)
        {
            GameChanged();
            Log.LogError($"Could not read the maps: {error.Message}\n{error}");
            return;
        }
        if (index == null || Game == null) return;
        (_readAll, Index) = (false, index);
        _changedMaps.Clear();
        GameChanged();
        Log.Log($"Read {Words.Counted(index.MapCount, "map")}: {Words.Counted(index.EventCount, "event")}, {Words.Counted(index.CommandCount, "command")}.");
        if (index.Failed.Count > 0)
            Log.LogWarning($"{Words.Counted(index.Failed.Count, "map")} could not be read: {string.Join(", ", index.Failed.Take(8).Select(f => f.ToString("0000")))}" +
                           (index.Failed.Count > 8 ? "..." : ""));
    }
}
