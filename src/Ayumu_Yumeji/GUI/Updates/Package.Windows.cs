using System.Buffers.Binary;
using System.Text;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class Package
{
    private const int StartSize = 32;

    private enum Part : byte
    {
        End = 0, Header = 1, Streams = 4, Files = 5, Packed = 6, Blocks = 7, Contents = 8, Sizes = 9, Checksums = 10,
        Block = 11, CoderSizes = 12, Counts = 13, Empty = 14, EmptyFiles = 15, Names = 17, PackedHeader = 23,
    }

    private enum Method { Arm = 0x0A, LzmaChunks = 0x21, Lzma = 0x030101, Intel = 0x0303011B }

    private sealed record Coder(Method Method, byte[] Properties, int FirstInput, int Inputs)
    {
        public int Size;
    }

    private sealed record Block(Coder[] Coders, (int Input, int Coder)[] Links, int[] Packed)
    {
        public ArraySegment<byte>[] Streams = [];
        public (int Size, uint? Checksum)[] Files = [];

        public int Last => Enumerable.Range(0, Coders.Length).First(coder => !Links.Any(link => link.Coder == coder));
    }

    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        public ReadOnlySpan<byte> Rest = data;

        public ReadOnlySpan<byte> Bytes(int count)
        {
            var taken = Rest[..count];
            Rest = Rest[count..];
            return taken;
        }

        public byte Byte() => Bytes(1)[0];

        public Part Part() => (Part)Byte();

        public void Expect(Part part)
        {
            if (Part() != part) throw new InvalidDataException(PackedFile.Damaged);
        }

        public int Whole()
        {
            byte first = Byte();
            long value = 0;
            for (int i = 0; i < 8; i++)
            {
                int mask = 0x80 >> i;
                if ((first & mask) == 0) return checked((int)(value | (long)(first & mask - 1) << 8 * i));
                value |= (long)Byte() << 8 * i;
            }
            return checked((int)value);
        }

        public bool[] Bits(int count)
        {
            var bits = new bool[count];
            var data = Bytes((count + 7) / 8);
            for (int i = 0; i < count; i++) bits[i] = (data[i / 8] & 0x80 >> i % 8) != 0;
            return bits;
        }

        public uint?[] Checksums(int count)
        {
            bool[] known = Byte() == 0 ? Bits(count) : [.. Enumerable.Repeat(true, count)];
            var checksums = new uint?[count];
            for (int i = 0; i < count; i++)
                if (known[i]) checksums[i] = BinaryPrimitives.ReadUInt32LittleEndian(Bytes(4));
            return checksums;
        }
    }

    public static List<PackedFile> Read(byte[] archive)
    {
        try
        {
            if (archive is not [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C, ..]) throw new InvalidDataException(PackedFile.Damaged);
            long at = StartSize + BinaryPrimitives.ReadInt64LittleEndian(archive.AsSpan(12)), size = BinaryPrimitives.ReadInt64LittleEndian(archive.AsSpan(20));
            byte[] held = Checked(archive.AsSpan(checked((int)at), checked((int)size)).ToArray(), BinaryPrimitives.ReadUInt32LittleEndian(archive.AsSpan(28)));
            var header = new Reader(held);
            Part kind;
            while ((kind = header.Part()) == Part.PackedHeader) header = new Reader(Contents(ReadBlocks(ref header, archive)).First());
            if (kind != Part.Header) throw new InvalidDataException(PackedFile.Damaged);
            header.Expect(Part.Streams);
            var blocks = ReadBlocks(ref header, archive);
            header.Expect(Part.Files);
            return ReadFiles(ref header, blocks);
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException or OverflowException or InvalidOperationException) { throw new InvalidDataException(PackedFile.Damaged, ex); }
    }

    private static List<Block> ReadBlocks(ref Reader header, byte[] archive)
    {
        var streams = new Queue<ArraySegment<byte>>();
        var blocks = new List<Block>();
        for (Part part; (part = header.Part()) != Part.End;)
            switch (part)
            {
                case Part.Packed: ReadStreams(ref header, archive, streams); break;
                case Part.Blocks: ReadBlocks(ref header, streams, blocks); break;
                case Part.Contents: ReadContents(ref header, blocks); break;
                default: throw new InvalidDataException(PackedFile.Damaged);
            }
        return blocks;
    }

    private static void ReadStreams(ref Reader header, byte[] archive, Queue<ArraySegment<byte>> streams)
    {
        int at = StartSize + header.Whole(), count = header.Whole();
        header.Expect(Part.Sizes);
        for (int i = 0; i < count; i++)
        {
            int size = header.Whole();
            streams.Enqueue(new ArraySegment<byte>(archive, at, size));
            at += size;
        }
        if (header.Part() != Part.Checksums) return;
        header.Checksums(count);
        header.Expect(Part.End);
    }

    private static void ReadBlocks(ref Reader header, Queue<ArraySegment<byte>> streams, List<Block> blocks)
    {
        header.Expect(Part.Block);
        int count = header.Whole();
        header.Byte();
        for (int i = 0; i < count; i++)
        {
            var block = ReadBlock(ref header);
            block.Streams = [.. block.Packed.Select(_ => streams.Dequeue())];
            blocks.Add(block);
        }
        header.Expect(Part.CoderSizes);
        foreach (var block in blocks)
            foreach (var coder in block.Coders) coder.Size = header.Whole();
        uint?[]? checksums = header.Part() == Part.Checksums ? header.Checksums(count) : null;
        for (int i = 0; i < count; i++) blocks[i].Files = [(blocks[i].Coders[blocks[i].Last].Size, checksums?[i])];
        if (checksums != null) header.Expect(Part.End);
    }

    private static Block ReadBlock(ref Reader header)
    {
        var coders = new Coder[header.Whole()];
        int inputs = 0;
        for (int i = 0; i < coders.Length; i++)
        {
            byte form = header.Byte();
            int method = 0, takes = 1;
            foreach (byte part in header.Bytes(form & 0x0F)) method = method << 8 | part;
            if ((form & 0x10) != 0) (takes, _) = (header.Whole(), header.Whole());
            coders[i] = new Coder((Method)method, (form & 0x20) != 0 ? header.Bytes(header.Whole()).ToArray() : [], inputs, takes);
            inputs += takes;
        }
        var links = new (int Input, int Coder)[coders.Length - 1];
        for (int i = 0; i < links.Length; i++) links[i] = (header.Whole(), header.Whole());
        int[] packed = [.. Enumerable.Range(0, inputs).Where(input => !links.Any(link => link.Input == input))];
        if (packed.Length > 1)
            for (int i = 0; i < packed.Length; i++) packed[i] = header.Whole();
        return new Block(coders, links, packed);
    }

    private static void ReadContents(ref Reader header, List<Block> blocks)
    {
        for (Part part; (part = header.Part()) != Part.End;)
            switch (part)
            {
                case Part.Counts:
                    foreach (var block in blocks)
                    {
                        int count = header.Whole();
                        if (count != 1) block.Files = [.. Enumerable.Repeat((0, (uint?)null), Math.Max(0, count - 1)), .. block.Files.Take(count).Select(whole => (whole.Size, (uint?)null))];
                    }
                    break;
                case Part.Sizes:
                    foreach (var block in blocks)
                        for (int i = 0; i < block.Files.Length - 1; i++)
                        {
                            block.Files[i].Size = header.Whole();
                            block.Files[^1].Size -= block.Files[i].Size;
                        }
                    break;
                case Part.Checksums:
                    var checksums = new Queue<uint?>(header.Checksums(blocks.Sum(block => block.Files.Count(file => file.Checksum == null))));
                    foreach (var block in blocks)
                        for (int i = 0; i < block.Files.Length; i++) block.Files[i].Checksum ??= checksums.Dequeue();
                    break;
                default: throw new InvalidDataException(PackedFile.Damaged);
            }
    }

    private static List<PackedFile> ReadFiles(ref Reader header, List<Block> blocks)
    {
        int count = header.Whole();
        string[] names = [];
        bool[] empty = new bool[count], emptyFiles = new bool[count];
        for (Part part; (part = header.Part()) != Part.End;)
        {
            var data = new Reader(header.Bytes(header.Whole()));
            if (part == Part.Empty) empty = data.Bits(count);
            else if (part == Part.EmptyFiles) emptyFiles = data.Bits(empty.Count(none => none));
            else if (part == Part.Names) names = Encoding.Unicode.GetString(data.Rest[1..]).Replace('\\', '/').Split('\0');
        }
        var files = new List<PackedFile>();
        using var contents = Contents(blocks).GetEnumerator();
        for (int i = 0, passed = 0; i < count; i++)
        {
            if (!empty[i] && contents.MoveNext()) files.Add(new PackedFile(names[i], contents.Current));
            else if (emptyFiles[passed++]) files.Add(new PackedFile(names[i], []));
        }
        return files;
    }

    private static IEnumerable<byte[]> Contents(List<Block> blocks)
    {
        foreach (var block in blocks)
        {
            byte[] unpacked = Unpack(block);
            int at = 0;
            foreach (var (size, checksum) in block.Files)
            {
                yield return Checked(size == unpacked.Length ? unpacked : unpacked.AsSpan(at, size).ToArray(), checksum);
                at += size;
            }
        }
    }

    private static byte[] Checked(byte[] data, uint? checksum) =>
        checksum is { } right && Crc32.Of(data) != right ? throw new InvalidDataException(PackedFile.Damaged) : data;

    private static byte[] Unpack(Block block)
    {
        return Output(block.Last);

        byte[] Output(int number)
        {
            var coder = block.Coders[number];
            var inputs = new ArraySegment<byte>[coder.Inputs];
            for (int i = 0; i < inputs.Length; i++)
            {
                int input = coder.FirstInput + i, link = Array.FindIndex(block.Links, link => link.Input == input);
                inputs[i] = link >= 0 ? Output(block.Links[link].Coder) : block.Streams[Array.IndexOf(block.Packed, input)];
            }
            return coder.Method switch
            {
                Method.Lzma => Lzma.Unpack(inputs[0], coder.Properties, coder.Size),
                Method.LzmaChunks => Lzma.UnpackChunks(inputs[0], coder.Size),
                Method.Intel => BranchFilters.Intel(inputs[0], inputs[1], inputs[2], inputs[3], coder.Size),
                Method.Arm => BranchFilters.Arm(inputs[0].Array!),
                _ => throw new InvalidDataException($"The download is packed in a way this version can't unpack ({(int)coder.Method:X})."),
            };
        }
    }
}
