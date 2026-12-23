using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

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
        var held = open ?? (path == null && game.HasMap(id) ? game.LoadMap(id) : null);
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
        return _scene;
    }

    public void Draw(Game game, int mapId, int x, int y, Func<int, Map?>? inMemory, IPageState pages)
    {
        Want(game, mapId, inMemory, (x, y));
        if (Scene() is not { } scene) return;
        var map = scene.Map;
        bool known = x >= 0 && y >= 0;
        var (left, top, wide, high) = MapScene.Screen(map, x, y);
        Vector2 at = Snap(ImGui.GetCursorScreenPos()), size = new(wide * 16f, high * 16f);
        var view = new MapOnScreen(at, size, at - new Vector2(left, top) * 16f, 1f);
        ImGui.Dummy(size);
        var dl = ImGui.GetWindowDrawList();
        dl.PushClipRect(at, view.End, true);
        dl.AddRectFilled(at, view.End, 0xFF000000);
        scene.NextFrame();
        Sampling.Pixel(dl);
        if (scene.Parallax is { } back) MapCanvas.Parallax(dl, back, map, view, Vector2.Zero);
        if (_shown == null || !ReferenceEquals(_shownBy, pages)) (_shown, _shownBy) = (MapCanvas.Shown(map, pages, editor: false, game.Database.Is2003), pages);
        int budget = MapScene.FrameBudget;
        MapCanvas.Layers(dl, scene, _shown, [view], default, 255, ref budget);
        Sampling.Smooth(dl);
        if (known)
        {
            Vector2 square = view.At(x, y);
            dl.AddPicked(square - new Vector2(2f), square + new Vector2(18f));
        }
        dl.PopClipRect();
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
