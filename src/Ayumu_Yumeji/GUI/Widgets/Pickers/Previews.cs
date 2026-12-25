using System.Numerics;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class Previews
{
    public int Most { get; set; } = 96;

    private static readonly HashSet<string> AlwaysSolid = ["Backdrop", "GameOver", "Panorama", "Title"];

    private readonly FrameKept<(string Path, bool Keyed, bool Own, int Hue), (Texture? Texture, SeenFile File)> _kept = new();
    private readonly Dictionary<(string Path, bool Keyed, bool Own, int Hue), Loading> _loading = [];
    private long _swept = -1;

    public Texture? Get(Game game, string folder, string name, bool keyed = false, int hue = 0, bool solid = false) =>
        game.Asset(folder, name) is { } path ? File(game, folder, path, keyed, hue, solid) : null;

    public string? CharSetNote(Game game, string name) => CharSetGrid.AnySize(name) && Get(game, "CharSet", name) is { } sheet
        ? game.Runtime.Uses(RuntimeSupport.CharSet(name, sheet.Width, sheet.Height)) : null;

    private sealed class Loading
    {
        public long Asked;
        public volatile bool Dropped;
        public required SeenFile File;
        public Task<Picture?> Task = null!;
    }

    public Texture? File(Game game, string folder, string path, bool keyed = false, int hue = 0, bool solid = false)
    {
        long frame = ImGui.GetFrameCount();
        bool ownAlpha = !keyed && !solid && !AlwaysSolid.Contains(folder);
        var key = (path, keyed, ownAlpha, hue);
        if (_kept.TryGet(key, frame, out var kept) && kept.File.Still(game, path)) return kept.Texture;
        if (frame != _swept) Sweep(frame);
        if (_loading.TryGetValue(key, out var load))
        {
            load.Asked = frame;
            if (!load.Task.IsCompleted) return kept.Texture;
            _loading.Remove(key);
            var picture = load.Task.Result;
            var texture = picture != null ? new Texture(picture) : null;
            _kept.Add(key, (texture, load.File), frame, Most, old => old.Texture?.Release());
            return texture;
        }
        _loading[key] = Load(game, path, keyed, ownAlpha, hue, frame);
        return kept.Texture;
    }

    private static Loading Load(Game game, string path, bool keyed, bool ownAlpha, int hue, long frame)
    {
        var load = new Loading { Asked = frame, File = new SeenFile(game, path) };
        load.Task = Task.Run(() =>
        {
            if (load.Dropped) return null;
            var picture = PictureFile.Load(path, keyed, ownAlpha);
            return picture != null && hue != 0 ? picture.HueShifted(hue) : picture;
        });
        return load;
    }

    private void Sweep(long frame)
    {
        _swept = frame;
        List<(string, bool, bool, int)>? stale = null;
        foreach (var (key, load) in _loading)
            if (load.Asked < frame - 1) (stale ??= []).Add(key);
        if (stale == null) return;
        foreach (var key in stale)
        {
            _loading[key].Dropped = true;
            _loading.Remove(key);
        }
    }

    public void Clear()
    {
        foreach (var load in _loading.Values) load.Dropped = true;
        _loading.Clear();
        _kept.Clear(kept => kept.Texture?.Release());
    }

    public static void DrawFitted(ImDrawListPtr dl, Texture texture, Vector2 at, Vector2 box) =>
        GameArt.Fit(dl, GameArt.Frame(texture, GraphicKind.Whole), at - Vector2.One, box + new Vector2(2f), 4f);
}
