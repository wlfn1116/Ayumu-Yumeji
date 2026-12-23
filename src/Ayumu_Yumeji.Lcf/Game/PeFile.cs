using System.Text;

namespace Ayumu_Yumeji.Lcf;

internal sealed class PeFile
{
    private readonly byte[] _data;
    private int _codeAt, _resources = -1, _resourcesAt, _infoAt, _infoSize;

    public int Code { get; private set; }
    public int Cherry { get; private set; }
    public int Geep { get; private set; }
    public int Logos { get; private set; }
    public ReadOnlySpan<byte> Info => _data.AsSpan(_infoAt, _infoSize);

    private PeFile(byte[] data) => _data = data;

    public static PeFile? Read(byte[] data)
    {
        var file = new PeFile(data);
        int start = file.Int(0x3C);
        if (file.Int(start) != 0x4550 || file.Short(start + 4) is not (0x14C or 0x8664)) return null;
        file.ReadSections(start);
        if (file._resources >= 0) file.ReadResources();
        return file;
    }

    public bool HoldsCode(int offset, string text) =>
        _codeAt + offset + text.Length <= _data.Length && _data.AsSpan(_codeAt + offset, text.Length).SequenceEqual(Encoding.ASCII.GetBytes(text));

    private int Short(long at) => at >= 0 && at + 2 <= _data.Length ? BitConverter.ToUInt16(_data, (int)at) : 0;

    private int Int(long at) => at >= 0 && at + 4 <= _data.Length ? BitConverter.ToInt32(_data, (int)at) : 0;

    private void ReadSections(int start)
    {
        int table = start + 24 + Short(start + 20);
        for (int i = 0; i < Short(start + 6) && table + i * 40 + 40 <= _data.Length; i++)
        {
            int at = table + i * 40, size = Math.Max(Int(at + 8), Int(at + 16));
            string name = Encoding.ASCII.GetString(_data, at, 8).TrimEnd('\0');
            if (name == "CODE") (Code, _codeAt) = (size, Int(at + 20));
            else if (name.StartsWith("CHER", StringComparison.Ordinal)) Cherry = size;
            else if (name == "GEEP") Geep = size;
            else if (name == ".rsrc") (_resources, _resourcesAt) = (Int(at + 20), Int(at + 12));
        }
    }

    private void ReadResources()
    {
        foreach (var (id, name, data) in Entries(0))
        {
            if (name == "XYZ" && Into(data) is >= 0 and var logos) Logos = Entries(logos).Count();
            if (id != 16 || Into(data) is not (>= 0 and var kind) || Entries(kind).FirstOrDefault() is not { Data: < 0 } language) continue;
            if (Entries(Into(language.Data)).FirstOrDefault() is not { Data: >= 0 } leaf) continue;
            int at = Int(_resources + leaf.Data) - _resourcesAt + _resources, size = Int(_resources + leaf.Data + 4);
            if (at >= 0 && size > 0 && (long)at + size <= _data.Length) (_infoAt, _infoSize) = (at, size);
        }
    }

    private static int Into(int data) => data < 0 ? data & 0x7FFFFFFF : -1;

    private IEnumerable<(int Id, string Name, int Data)> Entries(int directory)
    {
        int at = _resources + directory, count = Short(at + 12) + Short(at + 14);
        for (int i = 0; i < count && at + 24 + i * 8 <= _data.Length; i++)
        {
            int id = Int(at + 16 + i * 8);
            yield return (id, id < 0 ? Name(_resources + (id & 0x7FFFFFFF)) : "", Int(at + 20 + i * 8));
        }
    }

    private string Name(int at) =>
        at >= 0 && at + 2 <= _data.Length ? Encoding.Unicode.GetString(_data, at + 2, Math.Min(Short(at) * 2, _data.Length - at - 2) & ~1) : "";
}
