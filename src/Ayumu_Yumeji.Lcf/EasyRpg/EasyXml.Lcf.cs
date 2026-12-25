using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static partial class EasyXml
{
    private const char RawMark = '\uF8FF', RawByte = '\uF700';

    private static string Decode(Encoding enc, ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) return "";
        string text = enc.GetString(bytes);
        if (!Ascii.IsValid(bytes) && !Encode(enc, text).AsSpan().SequenceEqual(bytes))
        {
            var sb = new StringBuilder(bytes.Length + 1).Append(RawMark);
            foreach (byte b in bytes) sb.Append((char)(RawByte + b));
            return sb.ToString();
        }
        return text;
    }

    private static byte[] Encode(Encoding enc, string text)
    {
        if (text.Length > 0 && text[0] == RawMark && text.AsSpan(1).IndexOfAnyExceptInRange(RawByte, (char)(RawByte + 255)) < 0)
            return [.. text.Skip(1).Select(c => (byte)(c - RawByte))];
        return enc.GetBytes(text);
    }

    private static SV ReadStruct(XStruct def, ReadOnlySpan<byte> data, ref int pos, bool k3, Encoding enc)
    {
        var v = NewStruct(def, k3);
        while (pos < data.Length)
        {
            int id = Ber.Read(data, ref pos);
            if (id == 0) break;
            int length = Ber.Read(data, ref pos);
            if (length < 0 || pos + length > data.Length) throw new InvalidDataException($"Field {id} of {def.Name} runs past the end of its data.");
            var chunk = data.Slice(pos, length);
            pos += length;
            if (def.ById.TryGetValue(id, out int at)) v.V[at] = ReadValue(def.Fields[at], chunk, k3, enc);
            else if (id == UnlistedField) v.Unlisted = LcfIO.ReadStruct(chunk.ToArray());
        }
        if (def.Name == "Actor") PadParameters(v, k3);
        return v;
    }

    private static object? ReadValue(XField f, ReadOnlySpan<byte> d, bool k3, Encoding enc)
    {
        int at = 0;
        return f.Kind switch
        {
            'I' => d.Length == 0 ? 0 : Ber.ReadInt(d),
            'B' => d.Length > 0 && Ber.ReadInt(d) > 0 ? 1 : 0,
            'T' => Decode(enc, d),
            'S' => ReadStruct(Structs[f.Of], d, ref at, k3, enc),
            'A' => ReadItems(Structs[f.Of], d, k3, enc),
            'V' => ReadNumbers(f.Of, d),
            'C' => ReadCommands(d, enc),
            'M' => ReadMoves(d, enc),
            'F' => ReadFlags(FlagSets[f.Of].Names.Length, d),
            'P' => ReadCurves(d),
            'Q' => d.Length == 10 ? LcfIO.Numbers(d, 2) : new int[5],
            'R' => d.Length == 16 ? LcfIO.Numbers(d, 4) : new int[4],
            _ => null,
        };
    }

    private static List<SV> ReadItems(XStruct def, ReadOnlySpan<byte> d, bool k3, Encoding enc)
    {
        var list = new List<SV>();
        int at = 0, count = d.Length == 0 ? 0 : Ber.Read(d, ref at);
        for (int i = 0; i < count && at < d.Length; i++)
        {
            int id = Ber.Read(d, ref at);
            var item = ReadStruct(def, d, ref at, k3, enc);
            item.Id = id;
            list.Add(item);
        }
        return list;
    }

    private static int WidthOf(string type) => type is "u8" or "b" ? 1 : type == "i16" ? 2 : 4;

    private static int[] ReadNumbers(string type, ReadOnlySpan<byte> d)
    {
        int[] numbers = LcfIO.Numbers(d, WidthOf(type));
        return type == "b" ? [.. numbers.Select(n => n > 0 ? 1 : 0)] : numbers;
    }

    private static bool[] ReadFlags(int count, ReadOnlySpan<byte> d)
    {
        bool[] flags = new bool[count];
        for (int i = 0; i < flags.Length && i / 8 < d.Length; i++) flags[i] = (d[i / 8] >> i % 8 & 1) != 0;
        return flags;
    }

    private static int[][] ReadCurves(ReadOnlySpan<byte> d)
    {
        int[][] curves = new int[6][];
        int size = d.Length / 12 * 2;
        for (int i = 0; i < curves.Length; i++) curves[i] = LcfIO.Numbers(d.Slice(i * size, size), 2);
        return curves;
    }

    private static List<XCommand> ReadCommands(ReadOnlySpan<byte> d, Encoding enc)
    {
        var commands = EventCommand.ReadList(d.ToArray());
        int count = commands is [.., { Code: Cmd.EmptyLine }] ? commands.Length - 1 : commands.Length;
        return [.. commands.Take(count).Select(c => new XCommand(c.Code, c.Indent, Decode(enc, c.RawText), enc is ProjectEncoding project ? project.InProject(c.Code, c.Args) : c.Args))];
    }

    private static List<MoveStep> ReadMoves(ReadOnlySpan<byte> d, Encoding enc) =>
        [.. MoveRoute.ParseSteps(d.ToArray(), Encoding.Latin1).Select(step => step with { Text = Decode(enc, Encoding.Latin1.GetBytes(step.Text)) })];

    private static void WriteStruct(XStruct def, SV v, Stream to, bool k3, Encoding enc, bool terminate = true)
    {
        var reference = DefaultStruct(def, k3);
        foreach (var f in def.Fields)
        {
            object? value = v.V[f.Index];
            byte[]? data = null;
            bool isDefault = Same(f, value, reference.V[f.Index]);
            if (f.Only2003 && !k3 && isDefault) continue;
            if (f.SizeId != 0)
            {
                int items = f.Kind switch { 'V' => ((int[])value!).Length, 'C' => ((List<XCommand>)value!).Count, _ => ((List<MoveStep>)value!).Count };
                int itemsDefault = f.Kind == 'V' ? ((int[])reference.V[f.Index]!).Length : 0;
                if (f.SizePersist || items != itemsDefault)
                {
                    int size = f.SizeCounts ? items : (data = Bytes(f, value, k3, enc)).Length;
                    Ber.Write(to, f.SizeId);
                    Ber.Write(to, Ber.Bytes(size).Length);
                    Ber.Write(to, size);
                }
            }
            if (isDefault && !PersistsWhenDefault(f, def, k3)) continue;
            data ??= Bytes(f, value, k3, enc);
            Ber.Write(to, f.Id);
            if (def.Name == "Database" && f.Name == "version" && (int)value! == 0) data = [];
            Ber.Write(to, data.Length);
            to.Write(data);
        }
        WriteUnlisted(v, to);
        if (terminate) to.WriteByte(0);
    }

    private static void WriteUnlisted(SV v, Stream to)
    {
        if (v.Unlisted.Count > 0) LcfIO.WriteStruct(to, [new Chunk(UnlistedField, LcfIO.StructBytes(v.Unlisted))], terminate: false);
    }

    private static byte[] Bytes(XField f, object? value, bool k3, Encoding enc)
    {
        using var ms = new MemoryStream();
        switch (f.Kind)
        {
            case 'I' or 'B': Ber.Write(ms, (int)value!); break;
            case 'T': ms.Write(Encode(enc, (string)value!)); break;
            case 'S': WriteStruct(Structs[f.Of], (SV)value!, ms, k3, enc); break;
            case 'A': WriteItems((List<SV>)value!, ms, k3, enc); break;
            case 'V': ms.Write(LcfIO.NumberBytes((int[])value!, WidthOf(f.Of))); break;
            case 'C': ms.Write(CommandBytes((List<XCommand>)value!, enc)); break;
            case 'M': ms.Write(MoveBytes((List<MoveStep>)value!, enc)); break;
            case 'F': WriteFlags(FlagSets[f.Of], (bool[])value!, ms, k3); break;
            case 'P':
                foreach (int[] curve in (int[][])value!) ms.Write(LcfIO.NumberBytes(curve, 2));
                break;
            case 'Q': ms.Write(LcfIO.NumberBytes((int[])value!, 2)); break;
            case 'R': ms.Write(LcfIO.NumberBytes((int[])value!, 4)); break;
        }
        return ms.ToArray();
    }

    private static void WriteItems(List<SV> items, Stream to, bool k3, Encoding enc)
    {
        Ber.Write(to, items.Count);
        foreach (var item in items)
        {
            Ber.Write(to, item.Id);
            WriteStruct(item.Def, item, to, k3, enc);
        }
    }

    private static byte[] CommandBytes(List<XCommand> commands, Encoding enc) => EventCommand.WriteList(
        commands.Select(c => new EventCommand(c.Code, c.Indent, Encode(enc, c.Text), enc is ProjectEncoding project ? project.InGame(c.Code, c.Args) : c.Args)).Append(new EventCommand(Cmd.EmptyLine, 0, [], [])));

    private static byte[] MoveBytes(List<MoveStep> steps, Encoding enc) =>
        MoveRoute.StepBytes(steps.Select(step => step with { Text = Encoding.Latin1.GetString(Encode(enc, step.Text)) }), Encoding.Latin1);

    private static void WriteFlags(XFlags set, bool[] flags, Stream to, bool k3)
    {
        int bit = 0;
        byte held = 0;
        for (int i = 0; i < flags.Length; i++)
        {
            if (set.Only2003[i] && !k3) continue;
            if (flags[i]) held |= (byte)(1 << bit);
            if (++bit < 8) continue;
            to.WriteByte(held);
            (bit, held) = (0, 0);
        }
        if (bit != 0) to.WriteByte(held);
    }

    private static SV ReadTree(byte[] lcf, int pos, bool k3, Encoding enc)
    {
        ReadOnlySpan<byte> data = lcf;
        int count = Ber.Read(data, ref pos);
        var info = Structs["MapInfo"];
        var maps = new List<SV>();
        for (int i = 0; i < count && pos < data.Length; i++)
        {
            int id = Ber.Read(data, ref pos);
            var map = ReadStruct(info, data, ref pos, k3, enc);
            map.Id = id;
            maps.Add(map);
        }
        int orders = pos < data.Length ? Ber.Read(data, ref pos) : 0;
        var order = new List<int>();
        for (int i = 0; i < orders && pos < data.Length; i++) order.Add(Ber.Read(data, ref pos));
        int active = pos < data.Length ? Ber.Read(data, ref pos) : 0;
        var start = pos < data.Length ? ReadStruct(Structs["Start"], data, ref pos, k3, enc) : NewStruct(Structs["Start"], k3);
        byte[] rest = lcf[pos..];
        return new SV(Structs["TreeMap"])
        {
            V = [maps, order.ToArray(), active, start],
            Unlisted = LcfIO.ReadStruct(LcfIO.Readable(() => LcfIO.ReadStruct(rest))?.Get(UnlistedField)),
        };
    }

    private static void WriteTree(SV tree, Stream to, bool k3, Encoding enc)
    {
        WriteItems((List<SV>)tree["maps"]!, to, k3, enc);
        int[] order = (int[])tree["tree_order"]!;
        Ber.Write(to, order.Length);
        foreach (int id in order) Ber.Write(to, id);
        Ber.Write(to, (int)tree["active_node"]!);
        var start = (SV)tree["start"]!;
        WriteStruct(start.Def, start, to, k3, enc);
        WriteUnlisted(tree, to);
    }
}
