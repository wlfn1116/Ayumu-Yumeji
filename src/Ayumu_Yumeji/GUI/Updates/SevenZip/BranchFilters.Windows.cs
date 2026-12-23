using System.Buffers.Binary;

namespace Ayumu_Yumeji.GUI;

internal static class BranchFilters
{
    private const byte Call = 0xE8, Jump = 0xE9;

    public static byte[] Intel(ArraySegment<byte> code, ArraySegment<byte> calls, ArraySegment<byte> jumps, ArraySegment<byte> choices, int size)
    {
        var output = new byte[size];
        ushort[] odds = RangeDecoder.Even(258);
        var range = new RangeDecoder(choices);
        int from = 0, called = 0, jumped = 0, to = 0;
        byte before = 0;
        while (to < size)
        {
            byte now = code[from++];
            output[to++] = now;
            bool branches = now is Call or Jump || before == 0x0F && (now & 0xF0) == 0x80;
            if (!branches || to == size || range.Bit(ref odds[now == Call ? before : now == Jump ? 256 : 257]) == 0)
            {
                before = now;
                continue;
            }
            uint target = (now == Call ? Next(calls, ref called) : Next(jumps, ref jumped)) - (uint)(to + 4);
            for (int i = 0; i < 4 && to < size; i++) output[to++] = (byte)(target >> 8 * i);
            before = (byte)(target >> 24);
        }
        return output;
    }

    private static uint Next(ArraySegment<byte> targets, ref int at) => BinaryPrimitives.ReadUInt32BigEndian(targets.AsSpan((at += 4) - 4));

    public static byte[] Arm(byte[] code)
    {
        const uint call = 0x94000000, page = 0x90000000, near = 1 << 20;
        for (int at = 0; at + 4 <= code.Length; at += 4)
        {
            var word = code.AsSpan(at, 4);
            uint read = BinaryPrimitives.ReadUInt32LittleEndian(word), moved = read - page + near;
            if ((read & 0xFC000000) == call) read = call | read - (uint)(at >> 2) & 0x03FFFFFF;
            else if ((read & 0x9F000000) == page && (moved & 0xE00000) == 0)
            {
                uint target = (moved & 0xFFFFFFE0 | moved >> 26) - ((uint)at >> 9 & ~7u);
                read = moved & 0x1F | page | target << 26 | 0x00FFFFE0 & (target & 2 * near - 1) - near;
            }
            else continue;
            BinaryPrimitives.WriteUInt32LittleEndian(word, read);
        }
        return code;
    }
}
