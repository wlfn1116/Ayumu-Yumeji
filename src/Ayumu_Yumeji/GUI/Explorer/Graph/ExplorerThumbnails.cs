using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;

using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal readonly record struct Thumbnail(Texture Texture, int Sheet, Vector2 Uv0, Vector2 Uv1, int Width, int Height);

internal sealed class ExplorerThumbnails : IDisposable
{
    private const int SmallAcross = 32, SmallDown = 32, LargeAcross = 8, LargeDown = 8;
    private const int IdleFrames = 300;
    private const int SmallAFrame = 320, LargeAFrame = 12;

    private readonly Game _game;
    private readonly bool _whole;
    private readonly string _path;
    private readonly Logger _log;
    private readonly MapThumbnails _renderer;

    private readonly record struct Made(int Map, Picture? Small, Picture? Large, bool Asked, int Drawn = 0, double Seconds = 0);
    private readonly ConcurrentQueue<Made> _made = new();

    private readonly Sheet _smallSheet = new(MapThumbnails.SmallWidth, MapThumbnails.SmallHeight, SmallAcross, SmallDown, 0);
    private readonly Sheet _largeSheet = new(MapThumbnails.Width, MapThumbnails.Height, LargeAcross, LargeDown, 64);
    private readonly Dictionary<int, (int Slot, int Width, int Height)> _small = [];
    private readonly Stack<int> _freeSmall = new();
    private int _smallSlots;
    private readonly Dictionary<int, (int Slot, int Width, int Height)> _large = [];
    private readonly List<int> _largeMap = [];
    private readonly List<long> _largeUsed = [];
    private readonly HashSet<int> _asked = [];
    private (MapGraph? Graph, int Files) _follows;
    private long _frame;
    private int _largeKept = 320;

    private readonly Lock _gate = new();
    private Dictionary<int, ThumbnailKey> _wanted = [];
    private readonly Dictionary<int, (ThumbnailKey Key, string Shows)> _have = [];
    private readonly SortedSet<int> _needs = [];
    private int[] _first = [];
    private readonly Stack<int> _loads = new();
    private (int[] Ids, string[] Files, (int X, int Y)[] Squares, int[] Tilesets)? _sync;
    private int _total, _done, _drawing;
    private long _began;
    private bool _stop, _opened, _taking;
    private ThumbnailFile? _file;
    private readonly Thread[] _workers;
    private readonly SemaphoreSlim _work = new(0);
    private int _failed;

    public ExplorerThumbnails(Game game, bool whole, string folder, Logger log)
    {
        (_game, _whole, _log) = (game, whole, log);
        _path = Path.Combine(folder, whole ? "whole.thumbs" : "arrival.thumbs");
        _renderer = new MapThumbnails(game);
        _workers = new Thread[Workers.Count];
        for (int i = 0; i < _workers.Length; i++)
        {
            _workers[i] = new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Explorer thumbnails" };
            _workers[i].Start();
        }
    }

    public bool Whole => _whole;

    public (int Done, int Total) Progress
    {
        get { lock (_gate) return (_done, _total); }
    }

    public void Follow(MapGraph graph)
    {
        if (_follows == (graph, _game.FilesVersion)) return;
        _follows = (graph, _game.FilesVersion);
        _asked.Clear();
        var ids = (int[])graph.Ids.Clone();
        var files = new string[ids.Length];
        for (int i = 0; i < ids.Length; i++) files[i] = _game.MapFiles.GetValueOrDefault(ids[i], "");
        var gone = new List<int>();
        foreach (int map in _small.Keys)
            if (graph.NodeOf(map) < 0) gone.Add(map);
        foreach (int map in gone)
        {
            _freeSmall.Push(_small[map].Slot);
            _small.Remove(map);
            Drop(map);
        }
        lock (_gate) _sync = (ids, files, _whole ? new (int, int)[ids.Length] : ((int X, int Y)[])graph.Arrivals.Clone(), (int[])graph.Chipsets.Clone());
        _work.Release();
    }

    public Dictionary<int, ThumbnailKey> Keys(IEnumerable<int> maps)
    {
        lock (_gate) return maps.Where(_have.ContainsKey).ToDictionary(map => map, map => _have[map].Key);
    }

    public void First(ReadOnlySpan<int> maps)
    {
        lock (_gate)
        {
            if (_needs.Count == 0) return;
            _first = maps.ToArray();
        }
    }

    public bool Small(int map, out Thumbnail thumbnail)
    {
        if (_small.TryGetValue(map, out var held))
        {
            thumbnail = _smallSheet.At(held.Slot, held.Width, held.Height);
            return true;
        }
        thumbnail = default;
        return false;
    }

    public bool Large(int map, out Thumbnail thumbnail)
    {
        if (_large.TryGetValue(map, out var held))
        {
            _largeUsed[held.Slot] = _frame;
            thumbnail = _largeSheet.At(held.Slot, held.Width, held.Height);
            return true;
        }
        thumbnail = default;
        if (_small.ContainsKey(map) && _asked.Add(map))
        {
            lock (_gate) _loads.Push(map);
            _work.Release();
        }
        return false;
    }

    public void Frame(int largeKept)
    {
        _frame++;
        _largeKept = largeKept;
        if ((_frame & 63) == 0) ShrinkLarge();
        int small = 0, large = 0;
        while (small < SmallAFrame && large < LargeAFrame && _made.TryDequeue(out var made))
        {
            if (made.Drawn > 0)
            {
                _log.Log($"Drew the thumbnails of {Words.Counted(made.Drawn, "map")} in {made.Seconds:0.0} s.");
                continue;
            }
            if (made.Small is { } picture)
            {
                if (!_small.TryGetValue(made.Map, out var held)) held.Slot = _freeSmall.Count > 0 ? _freeSmall.Pop() : _smallSlots++;
                _small[made.Map] = (held.Slot, picture.Width, picture.Height);
                _smallSheet.Write(held.Slot, picture);
                small++;
            }
            else if (!made.Asked && _small.Remove(made.Map, out var none))
            {
                _freeSmall.Push(none.Slot);
                Drop(made.Map);
            }
            if (!made.Asked || made.Large != null) _asked.Remove(made.Map);
            if (made.Large is { } larger && (made.Asked || _large.ContainsKey(made.Map)))
            {
                int slot = _large.TryGetValue(made.Map, out var held) ? held.Slot : LargeSlot();
                _large[made.Map] = (slot, larger.Width, larger.Height);
                (_largeMap[slot], _largeUsed[slot]) = (made.Map, _frame);
                _largeSheet.Write(slot, larger);
                large++;
            }
        }
    }

    private int LargeSlot()
    {
        int slot = -1;
        if (_largeMap.Count >= _largeKept)
            for (int i = 0; i < _largeUsed.Count; i++)
                if (_largeUsed[i] < _frame - 1 && (slot < 0 || _largeUsed[i] < _largeUsed[slot])) slot = i;
        if (slot >= 0)
        {
            if (_large.TryGetValue(_largeMap[slot], out var held) && held.Slot == slot) _large.Remove(_largeMap[slot]);
            return slot;
        }
        _largeMap.Add(0);
        _largeUsed.Add(0);
        return _largeMap.Count - 1;
    }

    private void ShrinkLarge()
    {
        const int sheet = LargeAcross * LargeDown;
        while (_largeMap.Count > _largeKept)
        {
            int first = (_largeMap.Count - 1) / sheet * sheet;
            if (first < _largeKept) return;
            for (int i = first; i < _largeMap.Count; i++)
                if (_largeUsed[i] >= _frame - IdleFrames) return;
            for (int i = first; i < _largeMap.Count; i++)
                if (_large.TryGetValue(_largeMap[i], out var held) && held.Slot == i) _large.Remove(_largeMap[i]);
            _largeMap.RemoveRange(first, _largeMap.Count - first);
            _largeUsed.RemoveRange(first, _largeUsed.Count - first);
            _largeSheet.ReleaseFrom(first / sheet);
        }
    }

    private void Drop(int map)
    {
        if (_large.Remove(map, out var held)) (_largeMap[held.Slot], _largeUsed[held.Slot]) = (0, 0);
    }

    private sealed class Sheet(int wide, int tall, int across, int down, int number)
    {
        private readonly List<Texture> _textures = [];

        public void Write(int slot, Picture picture)
        {
            int texture = slot / (across * down), place = slot % (across * down);
            while (_textures.Count <= texture) _textures.Add(new Texture(across * wide, down * tall));
            _textures[texture].Write(place % across * wide, place / across * tall, picture.Width, picture.Height, picture.Pixels);
        }

        public Thumbnail At(int slot, int width, int height)
        {
            int texture = slot / (across * down), place = slot % (across * down);
            float x = place % across * wide, y = place / across * tall, fullWidth = across * wide, fullHeight = down * tall;
            return new Thumbnail(_textures[texture], number + texture, new Vector2((x + 0.5f) / fullWidth, (y + 0.5f) / fullHeight),
                                 new Vector2((x + width - 0.5f) / fullWidth, (y + height - 0.5f) / fullHeight), width, height);
        }

        public void Release() => ReleaseFrom(0);

        public void ReleaseFrom(int first)
        {
            for (int i = first; i < _textures.Count; i++) _textures[i].Release();
            if (first < _textures.Count) _textures.RemoveRange(first, _textures.Count - first);
        }
    }

    private void Work()
    {
        while (true)
        {
            _work.Wait();
            for (bool more = true; more;)
            {
                try { more = Next(); }
                catch (Exception ex)
                {
                    if (Interlocked.Exchange(ref _failed, 1) == 0) _log.LogError("Could not draw a thumbnail: " + ex.Message);
                }
            }
            lock (_gate)
                if (_stop) return;
        }
    }

    private bool Next()
    {
        (int[] Ids, string[] Files, (int X, int Y)[] Squares, int[] Tilesets)? sync = null;
        int load = 0, map = 0;
        ThumbnailKey key = default;
        lock (_gate)
        {
            if (_stop) return false;
            if (_sync != null && !_taking) (sync, _sync, _taking) = (_sync, null, true);
            else if (_loads.Count > 0)
            {
                load = _loads.Pop();
                key = _wanted.GetValueOrDefault(load);
            }
            else if (_opened && _needs.Count > 0)
            {
                foreach (int wanted in _first)
                    if (_needs.Contains(wanted))
                    {
                        map = wanted;
                        break;
                    }
                if (map == 0) map = _needs.Min;
                _needs.Remove(map);
                key = _wanted[map];
            }
            else return false;
            _drawing++;
        }

        if (sync is { } graph)
        {
            try { Take(graph.Ids, graph.Files, graph.Squares, graph.Tilesets); }
            finally
            {
                lock (_gate) _taking = false;
                Finished(0);
                _work.Release(_workers.Length);
            }
        }
        else if (load != 0)
        {
            Picture? large = null;
            try { large = _file?.Large(load) ?? Render(load, key)?.Large; }
            finally
            {
                _made.Enqueue(new Made(load, null, large, Asked: true));
                Finished(0);
            }
        }
        else
        {
            try
            {
                var made = Render(map, key);
                var drawn = key with { Pictures = made?.Pictures ?? key.Pictures };
                try
                {
                    if (made is { } pictures) _file?.Add(map, drawn, pictures.Shows, pictures.Large, pictures.Small);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                lock (_gate)
                    if (_wanted.TryGetValue(map, out var now) && now == key) _have[map] = (drawn, made?.Shows ?? "");
                _made.Enqueue(new Made(map, made?.Small, made?.Large, Asked: false));
            }
            catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or IOException or UnauthorizedAccessException) { }
            finally { Finished(1); }
        }
        return true;
    }

    private (Picture Large, Picture Small, string Shows, long Pictures)? Render(int map, ThumbnailKey key)
    {
        Workers.Enter();
        try { return _renderer.Render(map, _whole, key.X, key.Y); }
        finally { Workers.Leave(); }
    }

    private void Finished(int drawn)
    {
        int all;
        lock (_gate)
        {
            _done += drawn;
            if (--_drawing > 0 || _needs.Count > 0 || _sync != null) return;
            all = _done;
            if (all >= 50)
                _made.Enqueue(new Made(0, null, null, false, all, (Stopwatch.GetTimestamp() - _began) / (double)Stopwatch.Frequency));
            (_done, _total) = (0, 0);
        }
        _renderer.Forget();
        MemoryReclaim.Ask();
    }

    private void Take(int[] ids, string[] files, (int X, int Y)[] squares, int[] tilesets)
    {
        Dictionary<int, (ThumbnailKey Key, string Shows, Picture Picture)>? stored = null;
        if (!_opened)
        {
            stored = [];
            Action<int, ThumbnailKey, string, Picture> found = (map, key, shows, picture) => stored[map] = (key, shows, picture);
            for (int attempt = 0; _file == null; attempt++)
            {
                try { _file = ThumbnailFile.Open(_path, found); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt < 20 && ex is IOException)
                    {
                        Thread.Sleep(100);
                        continue;
                    }
                    if (ex is IOException && ThumbnailFile.Read(_path, found)) break;
                    _log.LogWarning($"Could not open {_path}: {ex.Message} Thumbnails will be redrawn each time the game is opened.");
                    break;
                }
            }
        }

        Dictionary<int, string> shown;
        lock (_gate) shown = _have.ToDictionary(have => have.Key, have => have.Value.Shows);
        foreach (var (map, kept) in stored ?? []) shown[map] = kept.Shows;
        _renderer.Forget();
        var wanted = new Dictionary<int, ThumbnailKey>(ids.Length);
        var looks = new Dictionary<int, long>();
        for (int i = 0; i < ids.Length; i++)
        {
            if (files[i].Length == 0) continue;
            try
            {
                var info = new FileInfo(files[i]);
                if (!info.Exists) continue;
                if (!looks.TryGetValue(tilesets[i], out long look)) looks[tilesets[i]] = look = _renderer.Records(tilesets[i]);
                wanted[ids[i]] = new ThumbnailKey(info.Length, info.LastWriteTimeUtc.Ticks, squares[i].X, squares[i].Y, look,
                                                  _renderer.Pictures(shown.GetValueOrDefault(ids[i], "")));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        lock (_gate)
        {
            _wanted = wanted;
            _opened = true;
            foreach (int map in _have.Keys)
                if (!wanted.ContainsKey(map))
                {
                    _have.Remove(map);
                    _made.Enqueue(new Made(map, null, null, Asked: false));
                }
            int before = _needs.Count;
            _needs.Clear();
            foreach (var (map, from) in wanted)
            {
                if (_have.TryGetValue(map, out var have) && have.Key == from) continue;
                if (stored != null && stored.TryGetValue(map, out var kept) && kept.Key == from)
                {
                    _have[map] = (from, kept.Shows);
                    _made.Enqueue(new Made(map, kept.Picture, null, Asked: false));
                }
                else _needs.Add(map);
            }
            if (_total == 0) _began = Stopwatch.GetTimestamp();
            _total = Math.Max(0, _total - before) + _needs.Count;
            if (_total == _needs.Count) _done = 0;
        }
        try { _file?.Tidy((map, key) => wanted.TryGetValue(map, out var now) && now == key with { Pictures = now.Pictures }); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_stop) return;
            _stop = true;
        }
        _work.Release(_workers.Length);
        _smallSheet.Release();
        _largeSheet.Release();
        _ = Task.Run(() =>
        {
            foreach (var worker in _workers) worker.Join();
            _file?.Dispose();
            _renderer.Forget();
        });
    }
}
