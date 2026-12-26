using System.IO.Compression;
using System.Text.Json.Serialization;

namespace Ayumu_Yumeji.Lcf;

public sealed record EventPrint(int Id, int X, int Y, string Name, List<string> Pages,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Rest = null)
{
    internal static EventPrint Of(MapEvent ev) =>
        new(ev.Id, ev.X, ev.Y, ev.Name, [.. ev.Pages.Select(page => DeltaFolder.Hash(page.Contents()))], ev.Rest is { Count: > 0 } rest ? DeltaFolder.Hash(LcfIO.StructBytes(rest)) : null);

    internal bool SamePlace(EventPrint other) => (X, Y) == (other.X, other.Y);

    internal bool SameContents(EventPrint other) => (Name, Rest) == (other.Name, other.Rest) && Pages.SequenceEqual(other.Pages);
}

public sealed record MapFingerprint(int Map, int Width, int Height, string Settings, string Tiles, List<int> Added, List<EventPrint> Events)
{
    internal static bool IsSound(MapFingerprint? print) => print is { Settings: not null, Tiles: not null, Added: not null, Events: not null } &&
        print.Events.TrueForAll(ev => ev is { Name: not null, Pages: not null } && !ev.Pages.Contains(null!));

    internal static MapFingerprint Of(Map was, Map now)
    {
        var tiles = MapOriginal.Against(now, was.Width, was.Height, [.. was.Lower, .. was.Upper]);
        return new MapFingerprint(was.Id, was.Width, was.Height, Convert.ToBase64String(LcfIO.StructBytes(was.Raw.Except(MapOriginal.NotSettings))),
            tiles.AsSpan().ContainsAnyExcept((ushort)0) ? Packed(LcfIO.NumberBytes<ushort>(tiles)) : "",
            [.. now.Events.Keys.Where(id => !was.Events.ContainsKey(id))],
            [.. was.Events.Values.Where(ev => !now.Events.TryGetValue(ev.Id, out var made) || !ev.Same(made)).Select(EventPrint.Of)]);
    }

    private static string Packed(byte[] bytes)
    {
        using var ms = new MemoryStream();
        using (var packing = new DeflateStream(ms, CompressionLevel.Optimal)) packing.Write(bytes);
        return Convert.ToBase64String(ms.ToArray());
    }

    internal ushort[]? Unpacked()
    {
        if (Width < 1 || Height < 1 || (long)Width * Height > FileLimits.MostSquares) return null;
        var bytes = new byte[Width * Height * 2 * sizeof(ushort)];
        if (Tiles.Length > 0)
        {
            using var packed = new DeflateStream(new MemoryStream(Convert.FromBase64String(Tiles)), CompressionMode.Decompress);
            packed.ReadExactly(bytes);
        }
        return LcfIO.Numbers<ushort>(bytes);
    }
}
