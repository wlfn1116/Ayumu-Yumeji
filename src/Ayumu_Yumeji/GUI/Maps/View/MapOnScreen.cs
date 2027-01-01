using System.Numerics;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal readonly record struct MapOnScreen(Vector2 Origin, Vector2 Size, Vector2 TopLeft, float Zoom, bool Loops = false)
{
    public Vector2 End => Origin + Size;
    public float Tile => 16f * Zoom;

    public static MapOnScreen Around(Vector2 center, float zoom, Vector2 origin, Vector2 size)
    {
        Vector2 topLeft = origin + size * 0.5f - center * zoom;
        return new(origin, size, new Vector2(MathF.Round(topLeft.X), MathF.Round(topLeft.Y)), zoom);
    }

    public MapOnScreen Wider(float by) => this with { Origin = Origin - new Vector2(by), Size = Size + new Vector2(by * 2f) };

    public Vector2 At(float x, float y) => TopLeft + new Vector2(x, y) * Tile;

    public (Vector2 Min, Vector2 Max) Box(int x, int y) => (At(x, y), At(x + 1, y + 1));

    public Vector2 MapEnd(Map map) => At(map.Width, map.Height);

    public (int X, int Y) Under(Vector2 at) => ((int)MathF.Floor((at.X - TopLeft.X) / Tile), (int)MathF.Floor((at.Y - TopLeft.Y) / Tile));

    public (int X, int Y)? Under(Vector2 at, Map map)
    {
        var (x, y) = Under(at);
        return map.Holds(x, y) ? (x, y) : null;
    }

    public SquareRange Squares(Map map) => Squares(SquareRange.Of(map.Width, map.Height));

    public SquareRange Squares(in SquareRange among) => InSight(new Vector2(Tile), (among.X0, among.X1), (among.Y0, among.Y1));

    public SquareRange Chunks(MapScene scene) => InSight(new Vector2(MapScene.ChunkTiles * Tile), (0, scene.ChunksX - 1), (0, scene.ChunksY - 1));

    public SquareRange InSight(Vector2 cell, (int First, int Last) across, (int First, int Last) down) =>
        new(Math.Max(across.First, (int)MathF.Floor((Origin.X - TopLeft.X) / cell.X)), Math.Min(across.Last, (int)MathF.Floor((Origin.X + Size.X - TopLeft.X) / cell.X)),
            Math.Max(down.First, (int)MathF.Floor((Origin.Y - TopLeft.Y) / cell.Y)), Math.Min(down.Last, (int)MathF.Floor((Origin.Y + Size.Y - TopLeft.Y) / cell.Y)));
}
