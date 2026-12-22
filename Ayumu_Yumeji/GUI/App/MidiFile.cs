namespace Ayumu_Yumeji.GUI;

internal readonly record struct MidiMessage(long Micros, uint Short, byte[]? Long);

internal static class MidiFile
{
    public static bool Resets(byte[] bytes) =>
        bytes is [0xF0, 0x7E, _, 0x09, 0x01 or 0x03, 0xF7] or [0xF0, 0x41, _, 0x42, 0x12, 0x40, 0x00, 0x7F, 0x00, _, 0xF7] or
                 [0xF0, 0x43, _, 0x4C, 0x00, 0x00, 0x7E, 0x00, 0xF7];

    public static int Placed(int balance, int pan) =>
        balance < 50 ? pan * balance / 50 : balance > 50 ? 127 - (127 - pan) * (100 - balance) / 50 : pan;

    private static int Big16(byte[] file, int at) => file[at] << 8 | file[at + 1];

    private static long Big32(byte[] file, int at) => (long)file[at] << 24 | (long)file[at + 1] << 16 | (long)file[at + 2] << 8 | file[at + 3];

    private static long Variable(byte[] file, ref int at, int end)
    {
        long value = 0;
        for (int count = 0; at < end && count < 4; count++)
        {
            byte part = file[at++];
            value = value << 7 | (uint)(part & 0x7F);
            if (part < 0x80) break;
        }
        return value;
    }

    public static (MidiMessage[] Messages, long Length)? Read(byte[] file)
    {
        if (file.Length < 14 || !file.AsSpan(0, 4).SequenceEqual("MThd"u8) || Big32(file, 4) < 6) return null;
        int division = Big16(file, 12);
        bool film = (division & 0x8000) != 0;
        double perTick = film ? 1e6 / (Math.Max(1, 256 - (division >> 8)) * Math.Max(1, division & 0xFF)) : 0;
        if (!film && division == 0) return null;

        var events = new List<(long Tick, int Order, uint Short, byte[]? Long, int Tempo)>();
        long last = 0;
        int at = 8 + (int)Math.Min(Big32(file, 4), int.MaxValue - 8);
        while (at > 0 && at + 8 <= file.Length)
        {
            bool track = file.AsSpan(at, 4).SequenceEqual("MTrk"u8);
            int start = at + 8, end = (int)Math.Min(start + Big32(file, at + 4), file.Length);
            at = end;
            if (!track) continue;
            long tick = 0;
            int status = 0, p = start;
            while (p < end)
            {
                tick += Variable(file, ref p, end);
                if (p >= end) break;
                int lead = file[p];
                if (lead == 0xFF)
                {
                    if (p + 2 > end) break;
                    int type = file[p + 1];
                    p += 2;
                    int length = (int)Variable(file, ref p, end);
                    if (p + length > end) break;
                    if (type == 0x51 && length >= 3) events.Add((tick, events.Count, 0, null, file[p] << 16 | file[p + 1] << 8 | file[p + 2]));
                    p += length;
                    status = 0;
                }
                else if (lead is 0xF0 or 0xF7)
                {
                    p++;
                    int length = (int)Variable(file, ref p, end);
                    if (p + length > end) break;
                    byte[] bytes = lead == 0xF0 ? [0xF0, .. file.AsSpan(p, length)] : file.AsSpan(p, length).ToArray();
                    if (bytes.Length > 0) events.Add((tick, events.Count, 0, bytes, 0));
                    p += length;
                    status = 0;
                }
                else
                {
                    if (lead >= 0x80)
                    {
                        status = lead;
                        p++;
                    }
                    if (status is < 0x80 or >= 0xF0) break;
                    int count = (status & 0xF0) is 0xC0 or 0xD0 ? 1 : 2;
                    if (p + count > end) break;
                    uint packed = (uint)status | (uint)(file[p] & 0x7F) << 8 | (count == 2 ? (uint)(file[p + 1] & 0x7F) << 16 : 0u);
                    events.Add((tick, events.Count, packed, null, 0));
                    p += count;
                }
            }
            last = Math.Max(last, tick);
        }
        if (events.Count == 0) return null;

        events.Sort(static (a, b) => a.Tick != b.Tick ? a.Tick.CompareTo(b.Tick) : a.Order.CompareTo(b.Order));
        var messages = new List<MidiMessage>(events.Count);
        long micros = 0, from = 0;
        int tempo = 500000;
        long Span(long ticks) => film ? (long)(ticks * perTick) : ticks * tempo / division;
        foreach (var e in events)
        {
            micros += Span(e.Tick - from);
            from = e.Tick;
            if (e.Tempo > 0) tempo = e.Tempo;
            else messages.Add(new MidiMessage(micros, e.Short, e.Long));
        }
        return ([.. messages], micros + Span(last - from));
    }
}
