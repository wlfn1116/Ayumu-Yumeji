using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed record TileArt(Chipset? Tileset, SeenFile? File, TileSet? Tiles, string? Problem)
{
    public static TileArt Load(Game game, Map map)
    {
        if (!game.Database.Chipsets.TryGetValue(map.ChipsetId, out var tileset))
            return new(null, null, null, $"The database has no tileset {map.ChipsetId}.");
        string? path = game.Asset("ChipSet", tileset.File);
        var file = new SeenFile(game, path);
        if (path == null)
            return new(tileset, file, null, tileset.File.Length == 0 ? $"Tileset {tileset.Id} has no picture yet. Pick one on the Database tab, under Tilesets." : $"ChipSet\\{tileset.File} is not in the game folder.");
        if (file.Load(keyed: true, picture => new TileSet(picture, tileset)) is not { } tiles)
            return new(tileset, file, null, $"ChipSet\\{Path.GetFileName(path)} could not be read.");
        return new(tileset, file, tiles, null);
    }

    public bool Still(Game game, Map map) => game.Database.Chipsets.GetValueOrDefault(map.ChipsetId) is { } now
        ? Tileset?.Same(now) == true && File!.Still(game, game.Asset("ChipSet", now.File))
        : Tileset == null;
}
