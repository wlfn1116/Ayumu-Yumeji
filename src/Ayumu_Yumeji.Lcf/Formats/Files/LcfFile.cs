namespace Ayumu_Yumeji.Lcf;

public sealed class LcfFile
{
    public string Header { get; private init; } = "";
    public ChunkList Top { get; private init; } = [];
    private bool _terminated;
    private byte[] _tail = [];

    public static LcfFile Read(ReadOnlyMemory<byte> data, string expected, string fileName)
    {
        int pos = 0;
        string header = LcfIO.ReadHeader(data.Span, ref pos);
        if (header != expected) throw new InvalidDataException($"{fileName} does not start with {expected}.");
        int bodyStart = pos;
        var top = LcfIO.ReadStruct(data, ref pos);
        int written = LcfIO.StructSize(top);
        return new LcfFile
        {
            Header = header,
            Top = top,
            _terminated = pos - bodyStart == written + 1,
            _tail = data[Math.Min(pos, data.Length)..].ToArray(),
        };
    }

    internal static LcfFile New(string header) => new() { Header = header };

    internal LcfFile Copy() => new() { Header = Header, Top = [.. Top], _terminated = _terminated, _tail = _tail };

    public byte[] ToBytes()
    {
        using var ms = new MemoryStream();
        LcfIO.WriteHeader(ms, Header);
        LcfIO.WriteStruct(ms, Top, _terminated);
        ms.Write(_tail);
        return ms.ToArray();
    }
}
