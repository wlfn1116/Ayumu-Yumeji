using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class Game
{
    private void FindMapFiles()
    {
        var found = new Dictionary<int, string>();
        foreach (string place in Layers.Reverse())
            foreach (string file in Directory.EnumerateFiles(place, IsEasyRpg ? "*.emu" : "*.lmu", OnDisk.AnyCase))
                if (MapFileName().Match(Path.GetFileName(file)) is { Success: true } m) found.TryAdd(int.Parse(m.Groups[1].Value), file);
        _mapFiles.Found(found);
    }

    internal void WriteMap(int id, byte[] lcf, int keep)
    {
        string name = _mapFiles.TryGetValue(id, out string? path) ? Path.GetFileName(path) : FileNameOf(id);
        Put(name, ProjectFiles.ForFile(name, lcf, LcfPart.Map, Encoding, Database.Is2003), keep);
        if (!_mapFiles.ContainsKey(id)) _mapFiles.Put(id, Path.Combine(WriteFolder, name));
        FilesVersion = Versions.Next();
    }

    private sealed class MapPaths : IReadOnlyDictionary<int, string>
    {
        private Dictionary<int, string> _paths = [];
        public IReadOnlyList<string> Layers { get; set; } = [];

        public void Found(Dictionary<int, string> paths) => _paths = paths;
        public void Set(int map, string path) => _paths.TryAdd(map, path);
        public void Put(int map, string path) => _paths[map] = path;
        public void Remove(int map) => _paths.Remove(map);

        private string Resolve(string path)
        {
            if (Layers.Count < 2) return path;
            foreach (string layer in Layers)
                if (OnDisk.Place(layer, Path.GetFileName(path)) is var over && File.Exists(over)) return over;
            return path;
        }

        public string this[int map] => Resolve(_paths[map]);
        public IEnumerable<int> Keys => _paths.Keys;
        public IEnumerable<string> Values => _paths.Values.Select(Resolve);
        public int Count => _paths.Count;
        public bool ContainsKey(int map) => _paths.ContainsKey(map);

        public bool TryGetValue(int map, [MaybeNullWhen(false)] out string path)
        {
            if (!_paths.TryGetValue(map, out path)) return false;
            path = Resolve(path);
            return true;
        }

        public IEnumerator<KeyValuePair<int, string>> GetEnumerator() =>
            _paths.Select(pair => KeyValuePair.Create(pair.Key, Resolve(pair.Value))).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [GeneratedRegex(@"^map(\d{4})\.(?:lmu|emu)$", RegexOptions.IgnoreCase)]
    internal static partial Regex MapFileName();

    public MapInfo CreateMap(int parent, string name, int chipset, int width, int height, int keep, bool force = false) =>
        AddMap(parent, name, Map.NewFile(chipset, width, height), null, keep, force);

    public MapInfo PasteMap(int parent, string name, byte[] file, ChunkList fields, int keep, bool force = false)
    {
        if (name.Length == 7 && name.StartsWith("MAP", StringComparison.Ordinal) && name.AsSpan(3).IndexOfAnyExceptInRange('0', '9') < 0)
            name = $"MAP{Tree.FreeId():0000}";
        return AddMap(parent, name, file, fields, keep, force);
    }

    private MapInfo AddMap(int parent, string name, byte[] file, ChunkList? fields, int keep, bool force) =>
        ChangeMaps(files =>
        {
            var info = Tree.Add(parent, name, fields);
            files.Create(info.Id, file);
            return info;
        }, keep, force);

    public List<int> DeleteMaps(int id, int keep, bool keepDeleted, bool force = false) =>
        ChangeMaps(files =>
        {
            var gone = Tree.Remove(id);
            foreach (int map in gone) files.Delete(map);
            return gone;
        }, keep, force, keepDeleted);

    public sealed class MapFileChange
    {
        private readonly Game _game;
        internal readonly List<(int Map, string Path)> Created = [];
        internal readonly List<int> Deleted = [];
        internal readonly List<(string From, string To)> SetAside = [];

        internal MapFileChange(Game game) => _game = game;

        public void Create(int map, byte[] lcf)
        {
            string name = _game.FileNameOf(map), path = Path.Combine(_game.WriteFolder, name);
            if (_game.FileOf(name) != null) throw new IOException($"{name} already exists in the game folder, though the map tree doesn't list it.");
            SafeWrite.Write(path, ProjectFiles.ForFile(path, lcf, LcfPart.Map, _game.Encoding, _game.Database.Is2003), keep: 0, FileStamp.None);
            Created.Add((map, path));
        }

        public void Delete(int map) => Deleted.Add(map);

        internal void SetAsideAll()
        {
            foreach (int map in Deleted)
                if (_game._mapFiles.TryGetValue(map, out string? path) && File.Exists(path) && !_game.IsBaseFile(path))
                    SetAside.Add((path, SafeWrite.SetAside(path)));
        }

        internal void Undo()
        {
            for (int i = SetAside.Count - 1; i >= 0; i--)
                try { File.Move(SetAside[i].To, SetAside[i].From, overwrite: false); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            foreach (var (_, path) in Created)
                try { File.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    public T ChangeMaps<T>(Func<MapFileChange, T> change, int keep, bool force = false, bool keepDeleted = false)
    {
        if (ReadOnly) throw new ReadOnlyGameException();
        var before = Tree.Take();
        var files = new MapFileChange(this);
        T result;
        try
        {
            result = change(files);
            if (Tree.Dirty) Tree.Save(keep, force);
        }
        catch
        {
            files.Undo();
            Tree.Restore(before);
            throw;
        }
        try { files.SetAsideAll(); }
        catch
        {
            files.Undo();
            Tree.Restore(before);
            try { Tree.Save(0, force: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Tree.MarkChanged(); }
            throw;
        }
        foreach (var (map, path) in files.Created) _mapFiles.Put(map, path);
        foreach (int map in files.Deleted) _mapFiles.Remove(map);
        FilesVersion = Versions.Next();
        if (!keepDeleted || Delta != null)
            foreach (var (_, aside) in files.SetAside)
                try { File.Delete(aside); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return result;
    }

    public Map LoadMap(int id)
    {
        var map = _mapFiles.TryGetValue(id, out string? path)
            ? Map.Load(path, id, _stored ?? Encoding, Database.Is2003)
            : Map.FromBytes(EmptyMap(id), Path.Combine(WriteFolder, FileNameOf(id)), id, Encoding, Database.Is2003);
        if (_stored != null)
        {
            var lost = new List<string>();
            map.Reencode(Encoding, lost);
            lock (_lost) _lost.UnionWith(lost);
        }
        if (Delta != null && path != null) map.File = InWriteFolder(map.File);
        return map;
    }

    public byte[] ReadMapBytes(int id) =>
        _mapFiles.TryGetValue(id, out string? path) ? _stored == null ? ProjectFiles.Read(path, LcfPart.Map, Encoding, Database.Is2003) : LoadMap(id).ToBytes() : EmptyMap(id);

    public bool HasMap(int id) => _mapFiles.ContainsKey(id) || (Tree.Maps.TryGetValue(id, out var info) && info.IsMap);

    public string? SaveMap(Map map, int keep, bool force = false)
    {
        if (ReadOnly) throw new ReadOnlyGameException();
        string? backup = map.Save(keep, force);
        _mapFiles.Set(map.Id, map.File.Path);
        FilesVersion = Versions.Next();
        return backup;
    }

    private byte[] EmptyMap(int id) =>
        HasMap(id) ? Map.NewFile(1, 20, 15) : throw new FileNotFoundException($"Map {id:0000} has no file in the game folder.");

    internal string MapTarget(int map) => Path.Combine(WriteFolder, _mapFiles.TryGetValue(map, out string? path) ? Path.GetFileName(path) : FileNameOf(map));

    internal string FileNameOf(int map) => $"Map{map:0000}.{(IsEasyRpg ? "emu" : "lmu")}";
}
