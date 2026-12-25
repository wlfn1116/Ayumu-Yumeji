using System.Runtime.CompilerServices;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static class LcfValue
{
    public static int Int(ChunkList c, FieldDef f, bool is2003) => f.Kind == FieldKind.Flags
        ? LcfSchema.Flags(f.Of).Select((_, bit) => Bit(c, f, bit) ? 1 << bit : 0).Sum()
        : Own(f, c.Int(f.Id, f.DefaultFor(is2003)));

    // RPG Maker's battle test writes the item of the next slot into the upper half of a number and reads it back from there.
    internal static int Own(FieldDef f, int number) => f.IsWorn && number > 0xFFFF ? number & 0xFFFF : number;

    public static bool IsDefault(FieldDef f, ReadOnlyMemory<byte> data, Encoding encoding, bool is2003) => f.Kind switch
    {
        FieldKind.Number or FieldKind.Flag or FieldKind.Choice or FieldKind.Reference => data.Length > 0 && Ber.ReadInt(data.Span) == f.DefaultFor(is2003),
        FieldKind.Text => encoding.GetString(data.Span) == f.DefaultText,
        _ => false,
    };

    public static void SetInt(ChunkList c, FieldDef f, int value) => c.SetInt(f.Id, value);

    public static void SetText(ChunkList c, FieldDef f, string value, Encoding encoding) => c.Set(f.Id, encoding.GetBytes(value));

    public static int Width(FieldDef f) => f.Kind switch
    {
        FieldKind.Bits => 1,
        FieldKind.Parameters or FieldKind.Equipment => 2,
        _ => f.Of switch { "UInt8" or "Int8" or "Boolean" => 1, "Int16" or "UInt16" => 2, _ => 4 },
    };

    public static int[] Numbers(ChunkList c, FieldDef f)
    {
        if (c.Get(f.Id) is not { } data)
            return f.DefaultText.Length > 2 ? [.. f.DefaultText[1..^1].Split(',').Select(int.Parse)] : [];
        int[] values = LcfIO.Numbers(data.Span, Width(f));
        return f.Of == "Int8" ? [.. values.Select(value => (int)(sbyte)value)] : values;
    }

    public static void SetNumbers(ChunkList c, FieldDef f, ReadOnlySpan<int> values)
    {
        int usual = Numbers([], f).Length;
        if (f.CountId > 0 && values.Length == usual) c.Drop(f.CountId);
        else if (f.CountId > 0) c.SetInt(f.CountId, values.Length);
        c.Set(f.Id, LcfIO.NumberBytes(values, Width(f)));
    }

    public static void SetCommands(ChunkList c, FieldDef f, EventCommand[] commands)
    {
        byte[] list = EventCommand.WriteList(EventCommand.Ended(commands));
        if (f.CountId > 0) c.SetInt(f.CountId, list.Length);
        c.Set(f.Id, list);
    }

    internal static EventCommand[] Commands(ReadOnlyMemory<byte>? data)
    {
        CheckCommands(data.GetValueOrDefault().Span);
        return EventCommand.ReadList(data);
    }

    private static void CheckCommands(ReadOnlySpan<byte> commands)
    {
        if (!AreWhole(commands)) throw new InvalidDataException("A list of event commands is damaged.");
    }

    private static bool AreWhole(ReadOnlySpan<byte> commands)
    {
        int pos = 0;
        while (pos < commands.Length)
            if (!SkipNumbers(commands, ref pos, 2) || !SkipText(commands, ref pos) || !Skip(commands, ref pos, out int numbers) || !SkipNumbers(commands, ref pos, numbers)) return false;
        return true;
    }

    internal static void CheckSteps(ReadOnlySpan<byte> steps)
    {
        int pos = 0;
        while (pos < steps.Length)
            if (!SkipStep(steps, ref pos)) throw new InvalidDataException("A move route is damaged.");
    }

    private static bool SkipStep(ReadOnlySpan<byte> steps, ref int pos)
    {
        if (!Skip(steps, ref pos, out int code)) return false;
        var shape = new MoveStep(code);
        return (!shape.HasText || SkipText(steps, ref pos)) && SkipNumbers(steps, ref pos, shape.Values.Length);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool SkipText(ReadOnlySpan<byte> data, ref int pos)
    {
        if (!Skip(data, ref pos, out int length) || (uint)length > (uint)(data.Length - pos)) return false;
        pos += length;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool SkipNumbers(ReadOnlySpan<byte> data, ref int pos, int count)
    {
        for (; count > 0; count--)
            if (!Skip(data, ref pos, out _)) return false;
        return count == 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Skip(ReadOnlySpan<byte> data, ref int pos, out int number)
    {
        int first = pos;
        return Ber.TryRead(data, ref pos, out number) && data[first] != Ber.LeadingZeros;
    }

    internal static ReadOnlyMemory<byte>? Checked(string of, ReadOnlyMemory<byte>? data, bool isTable = false)
    {
        var def = LcfSchema.Struct(of);
        int pos = 0;
        if (isTable) LcfIO.ReadItems(data, Item, static id => id);
        else if (data is { } single)
        {
            Check(def, single, ref pos);
            LcfIO.CheckEnd(single, pos);
        }
        return data;

        int Item(int id, ReadOnlyMemory<byte> items, ref int at)
        {
            Check(def, items, ref at);
            return id;
        }
    }

    private static void Check(StructDef def, ReadOnlyMemory<byte> data, ref int pos)
    {
        while (LcfIO.NextField(data.Span, ref pos, out int id, out int length))
        {
            if (length > 0 && def.Field(id) is { } field) Check(field, data.Slice(pos, length));
            else if (length > 0 && def.IsSize(id)) Ber.ReadInt(data.Span.Slice(pos, length));
            pos += length;
        }
    }

    private static void Check(FieldDef f, ReadOnlyMemory<byte> data)
    {
        switch (f.Kind)
        {
            case FieldKind.Number or FieldKind.Flag or FieldKind.Choice or FieldKind.Reference: Ber.ReadInt(data.Span); break;
            case FieldKind.Struct or FieldKind.Records: Checked(f.Of, data, f.Kind == FieldKind.Records); break;
            case FieldKind.Commands: CheckCommands(data.Span); break;
            case FieldKind.Numbers or FieldKind.Parameters or FieldKind.Equipment when data.Length % Width(f) != 0: throw LcfIO.Damaged;
        }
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
