namespace Ayumu_Yumeji.Lcf;

public sealed record TileBlock(int Width, int Height, ushort[]? Lower, ushort[]? Upper)
{
    public const string Kind = "tiles";

    private const string OnlyLower = "lower", OnlyUpper = "upper";

    public Clip ToClip(Game game)
    {
        List<string> fields = [$"width: {Width}", $"height: {Height}"];
        if (Lower == null || Upper == null) fields.Add($"layer: {(Upper == null ? OnlyLower : OnlyUpper)}");
        return Clip.From(game, Kind, [.. new[] { Lower, Upper }.OfType<ushort[]>().Select(Bytes)], [.. fields]);
    }

    public static TileBlock? Of(Clip clip)
    {
        int width = clip.Number("width"), height = clip.Number("height");
        string? layer = clip.Field("layer");
        if (clip.Kind != Kind || layer is not (null or OnlyLower or OnlyUpper) || clip.Items.Count != (layer == null ? 2 : 1) || width <= 0 || height <= 0 ||
            clip.Items.Any(item => item.Length != (long)width * height * 2)) return null;
        return new TileBlock(width, height, layer == OnlyUpper ? null : Tiles(clip.Items[0]), layer == OnlyLower ? null : Tiles(clip.Items[^1]));
    }

    public TileBlock Cut(int width, int height)
    {
        if (width >= Width && height >= Height) return this;
        (width, height) = (Math.Min(width, Width), Math.Min(height, Height));
        return new TileBlock(width, height, Rows(Lower), Rows(Upper));

        ushort[]? Rows(ushort[]? tiles) => tiles == null ? null : [.. Enumerable.Range(0, height).SelectMany(y => tiles.Skip(y * Width).Take(width))];
    }

    private static byte[] Bytes(ushort[] tiles)
    {
        var bytes = new byte[tiles.Length * 2];
        for (int i = 0; i < tiles.Length; i++) (bytes[i * 2], bytes[i * 2 + 1]) = ((byte)tiles[i], (byte)(tiles[i] >> 8));
        return bytes;
    }

    private static ushort[] Tiles(byte[] bytes)
    {
        var tiles = new ushort[bytes.Length / 2];
        for (int i = 0; i < tiles.Length; i++) tiles[i] = (ushort)(bytes[i * 2] | bytes[i * 2 + 1] << 8);
        return tiles;
    }
}
