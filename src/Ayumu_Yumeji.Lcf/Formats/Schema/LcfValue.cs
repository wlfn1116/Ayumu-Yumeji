using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static class LcfValue
{
    public static int Int(ChunkList c, FieldDef f, bool is2003) => c.Int(f.Id, f.DefaultFor(is2003));

    public static bool IsDefault(FieldDef f, ReadOnlyMemory<byte> data, Encoding encoding, bool is2003) => f.Kind switch
    {
        FieldKind.Number or FieldKind.Flag or FieldKind.Choice or FieldKind.Reference => data.Length > 0 && Ber.ReadInt(data.Span) == f.DefaultFor(is2003),
        FieldKind.Text => encoding.GetString(data.Span) == f.DefaultText,
        _ => false,
    };

    public static void SetInt(ChunkList c, FieldDef f, int value) => c.SetInt(f.Id, value);

    public static void SetText(ChunkList c, FieldDef f, string value, Encoding encoding) => c.Set(f.Id, encoding.GetBytes(value));

    public static int Width(FieldDef f) => f.Kind == FieldKind.Bits ? 1 : f.Of switch { "UInt8" or "Int8" or "Boolean" => 1, "Int16" or "UInt16" => 2, _ => 4 };

    public static int[] Numbers(ChunkList c, FieldDef f)
    {
        if (c.Get(f.Id) is not { } data)
            return f.DefaultText.Length > 2 ? [.. f.DefaultText[1..^1].Split(',').Select(int.Parse)] : [];
        int[] values = LcfIO.Numbers(data.Span, Width(f));
        return f.Of == "Int8" ? [.. values.Select(value => (int)(sbyte)value)] : values;
    }

    public static void SetNumbers(ChunkList c, FieldDef f, ReadOnlySpan<int> values)
    {
        if (f.CountId > 0) c.SetInt(f.CountId, values.Length);
        c.Set(f.Id, LcfIO.NumberBytes(values, Width(f)));
    }

    public static void SetCommands(ChunkList c, FieldDef f, EventCommand[] commands)
    {
        byte[] list = EventCommand.WriteList(EventCommand.Ended(commands));
        if (f.CountId > 0) c.SetInt(f.CountId, list.Length);
        c.Set(f.Id, list);
    }

    public static bool Bit(ChunkList c, FieldDef f, int bit) => c.Get(f.Id) is { } data && bit / 8 < data.Length && (data.Span[bit / 8] >> bit % 8 & 1) != 0;

    public static void SetBit(ChunkList c, FieldDef f, int bit, bool on, int bits)
    {
        var data = new byte[Math.Max((bits + 7) / 8, c.Get(f.Id)?.Length ?? 0)];
        if (c.Get(f.Id) is { } was) was.Span.CopyTo(data);
        if (on) data[bit / 8] |= (byte)(1 << bit % 8);
        else data[bit / 8] &= (byte)~(1 << bit % 8);
        c.Set(f.Id, data);
    }
}
