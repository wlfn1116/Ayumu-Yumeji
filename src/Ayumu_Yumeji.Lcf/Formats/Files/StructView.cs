using System.Runtime.CompilerServices;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

internal readonly ref struct StructView
{
    private const int Most = 64;

    [InlineArray(Most)]
    private struct Places
    {
        private (int At, int End) _first;
    }

    private readonly ReadOnlyMemory<byte> _data;
    private readonly Places _places;

    public StructView(ReadOnlyMemory<byte> data, ref int pos)
    {
        _data = data;
        var span = data.Span;
        while (LcfIO.NextField(span, ref pos, out int id, out int length))
        {
            if ((uint)id < Most) _places[id] = (pos, pos + length);
            pos += length;
        }
    }

    public ReadOnlyMemory<byte>? Get(int id) => _places[id] is (> 0 and var at, var end) ? _data[at..end] : null;

    public int Int(int id, int fallback = 0)
    {
        var (at, end) = _places[id];
        return end > at ? Ber.ReadInt(_data.Span[at..end]) : fallback;
    }

    public bool Flag(int id) => Int(id) != 0;

    public ReadOnlySpan<byte> Bytes(int id)
    {
        var (at, end) = _places[id];
        return _data.Span[at..end];
    }

    public string Str(int id, Encoding encoding) => encoding.GetString(Bytes(id));
}
