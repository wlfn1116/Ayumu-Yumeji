using System.Text;

namespace Ayumu_Yumeji.Lcf;

internal sealed class MapOriginal
{
    public static readonly int[] NotSettings = [2, 3, 0x47, 0x48, 0x51, 0x5A, 0x5B];

    private readonly Map _events;
    private readonly Dictionary<int, EventPrint?> _prints = [];

    private MapOriginal(Map shape, Map events) => (Shape, _events) = (shape, events);

    public Map Shape { get; }
    public Map? Map => ReferenceEquals(Shape, _events) ? Shape : null;
    public IEnumerable<int> Ids => _events.Events.Keys.Concat(_prints.Keys);

    public static MapOriginal Of(Map map) => new(map, map);

    public static MapOriginal? Of(MapFingerprint print, Map made, Encoding encoding, bool is2003)
    {
        try
        {
            if (print.Unpacked() is not { } mixed) return null;
            var tiles = Against(made, print.Width, print.Height, mixed);
            int squares = print.Width * print.Height;
            var top = LcfIO.ReadStruct(Convert.FromBase64String(print.Settings));
            top.SetInt(2, print.Width);
            top.SetInt(3, print.Height);
            top.Set(0x47, LcfIO.NumberBytes<ushort>(tiles.AsSpan(0, squares)));
            top.Set(0x48, LcfIO.NumberBytes<ushort>(tiles.AsSpan(squares)));
            top.Set(0x51, [0]);
            var original = new MapOriginal(Lcf.Map.FromBytes(Lcf.Map.FileOf(top), "", made.Id, encoding, is2003), made);
            foreach (int id in print.Added) original._prints[id] = null;
            foreach (var ev in print.Events) original._prints[ev.Id] = ev;
            return original;
        }
        catch (Exception ex) when (LcfIO.Failed(ex) || ex is FormatException or NullReferenceException) { return null; }
    }

    public EventPrint? Print(int id)
    {
        if (!_prints.TryGetValue(id, out var print)) _prints[id] = print = _events.Events.TryGetValue(id, out var ev) ? EventPrint.Of(ev) : null;
        return print;
    }

    public (int X, int Y)? Square(int id) => _prints.TryGetValue(id, out var print) ? print is { } was ? (was.X, was.Y) : null
        : _events.Events.TryGetValue(id, out var ev) ? (ev.X, ev.Y) : null;

    public MapOriginal Without(IEnumerable<int> events)
    {
        foreach (int id in events) _prints[id] = null;
        return this;
    }

    public string Plain => DeltaFolder.Hash(
    [
        .. LcfIO.StructBytes(Shape.Raw.Except(NotSettings)), .. LcfIO.NumberBytes<ushort>([(ushort)Shape.Width, (ushort)Shape.Height, .. Shape.Lower, .. Shape.Upper]),
        .. Encoding.UTF8.GetBytes(string.Join('\n', Ids.Distinct().Order().Select(Print).OfType<EventPrint>().Select(ev => $"{ev.Id} {ev.X} {ev.Y} {ev.Rest} {string.Join(' ', ev.Pages)} {ev.Name}"))),
    ]);

    public static ushort[] Against(Map map, int width, int height, ushort[] tiles)
    {
        ushort[] mixed = [.. tiles];
        for (int y = 0; y < Math.Min(height, map.Height); y++)
            for (int x = 0; x < Math.Min(width, map.Width); x++)
            {
                mixed[x + y * width] ^= map.LowerAt(x, y);
                mixed[width * height + x + y * width] ^= map.UpperAt(x, y);
            }
        return mixed;
    }
}
