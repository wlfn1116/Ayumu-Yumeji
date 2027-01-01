using System.Numerics;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class SceneLoader : IDisposable
{
    private readonly Background<Read> _work = new();
    private MapScene? _scene;
    private string? _problem;
    private (MapEvent Event, EventPage? Page)[]? _shown;
    private IPageState? _shownBy;
    private (Game? Game, int Map, Map? Open, int Edits, int Database, int Files) _from;

    private sealed record Read(MapScene? Scene, string? Problem);

    public bool Loading => _work.Running;

    public string? Problem => _problem;

    public void Want(Game game, int id, Func<int, Map?>? inMemory, (int X, int Y)? around = null)
    {
        var open = id > 0 ? inMemory?.Invoke(id) : null;
        var from = (game, id, open, open?.Version ?? 0, game.Database.Version, game.FilesVersion);
        if (from == _from) return;
        if (!ReferenceEquals(_from.Game, game) || _from.Map != id) Clear();
        _from = from;
        if (id <= 0) return;
        _ = game.MapFiles.TryGetValue(id, out string? path);
        var held = open ?? (path == null && game.HasMap(id) ? LcfIO.Readable(() => game.LoadMap(id)) : null);
        var (encoding, is2003) = (game.Encoding, game.Database.Is2003);
        _work.Start((cancel, _) =>
        {
            try
            {
                var map = held;
                if (map == null)
                {
                    if (path == null) return new Read(null, $"Map {id:0000} has no file in the game folder.");
                    map = Lcf.Map.Load(path, id, encoding, is2003);
                }
                cancel.ThrowIfCancellationRequested();
                var scene = new MapScene(game, map);
                if (around is { } square)
                {
                    var (left, top, wide, high) = MapScene.Screen(map, square.X, square.Y);
                    try { scene.Prepare(left, top, wide, high, cancel); }
                    catch (IndexOutOfRangeException) { }
                }
                return new Read(scene, null);
            }
            catch (Exception ex) when (LcfIO.Failed(ex))
            {
                return new Read(null, ex.Message);
            }
        });
    }

    public MapScene? Scene()
    {
        if (_work.TryTake(out var read, out var error))
        {
            _scene?.Dispose();
            (_scene, _problem, _shown) = (read?.Scene, read?.Problem ?? error?.Message, null);
        }
        else if (Loading) UI.DrawAgain();
        return _scene;
    }

    public void Draw(ImDrawListPtr dl, int x, int y, IPageState pages, Vector2 at, Vector2 size)
    {
        dl.AddRectFilled(at, at + size, 0xFF000000);
        if (Scene() is not { } scene) return;
        var map = scene.Map;
        bool known = x >= 0 && y >= 0;
        if (known) (x, y) = map.Square(x, y);
        var (left, top, _, _) = MapScene.Screen(map, x, y);
        float zoom = size.X / GameArt.Screen.X;
        var view = new MapOnScreen(at, size, at - new Vector2(left, top) * 16f * zoom, zoom, Loops: true);
        var copies = Copies(map, view);
        dl.PushClipRect(at, view.End, true);
        scene.NextFrame();
        Sampling.Pixel(dl);
        if (scene.Parallax is { } back)
            foreach (ref readonly var copy in copies.AsSpan()) MapCanvas.Parallax(dl, back, map, copy, Vector2.Zero, tiledFrom: view.TopLeft);
        if (_shown == null || !ReferenceEquals(_shownBy, pages)) (_shown, _shownBy) = (MapCanvas.Shown(map, pages, editor: false, _from.Game!.Database.Is2003), pages);
        int budget = MapScene.FrameBudget;
        MapCanvas.Layers(dl, scene, _shown, copies, default, 255, ref budget);
        Sampling.Smooth(dl);
        if (known)
        {
            var (min, max) = view.Box(x, y);
            dl.AddPicked(min - new Vector2(2f), max + new Vector2(2f));
        }
        dl.PopClipRect();
    }

    private static MapOnScreen[] Copies(Map map, MapOnScreen view)
    {
        int across = map.LoopsHorizontally ? 1 : 0, down = map.LoopsVertically ? 1 : 0;
        var copies = new MapOnScreen[(2 * across + 1) * (2 * down + 1)];
        int count = 0;
        for (int y = -down; y <= down; y++)
            for (int x = -across; x <= across; x++) copies[count++] = view with { TopLeft = view.At(x * map.Width, y * map.Height) };
        return copies;
    }

    private void Clear()
    {
        _work.Cancel();
        _scene?.Dispose();
        (_scene, _problem, _shown) = (null, null, null);
    }

    public void Dispose()
    {
        Clear();
        _from = default;
    }
}
