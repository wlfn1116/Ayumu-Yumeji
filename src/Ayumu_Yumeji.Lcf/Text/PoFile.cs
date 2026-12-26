using System.Buffers;
using System.Diagnostics.CodeAnalysis;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class PoFile
{
    public StoredFile File { get; internal set; } = null!;
    public List<PoEntry> Entries { get; } = [];
    private ReadOnlyMemory<byte> _header;
    private bool _returns, _spaced = true;
    private readonly List<(int Before, ReadOnlyMemory<byte> Block)> _kept = [];
    private Lazy<Dictionary<string, string>> _translated;

    private static readonly byte[] NewHeader = Replaced("""
        msgid ""
        msgstr ""
        "Project-Id-Version: GAME_NAME 1.0\n"
        "Language-Team: YOUR NAME <mail@your.address>\n"
        "Language: \n"
        "MIME-Version: 1.0\n"
        "Content-Type: text/plain; charset=UTF-8\n"
        "Content-Transfer-Encoding: 8bit\n"
        "X-CreatedBy: LcfTrans"
        """u8, "\r\n"u8, "\n"u8);

    private PoFile() => Forget();

    public bool Dirty => _shorter || Entries.Any(e => e.Edited);
    public int Wanted => Entries.Count(e => e.Wanted);
    public int Done => Entries.Count(e => e.Done);

    internal static PoFile Fresh(string name, IEnumerable<PoEntry> entries)
    {
        var file = new PoFile { File = new StoredFile(name, null, FileStamp.None) };
        file.Entries.AddRange(entries);
        return file;
    }

    internal byte[] ToBytes()
    {
        var text = new ArrayBufferWriter<byte>();
        int kept = 0;
        for (int i = -1; i <= Entries.Count; i++)
        {
            for (; kept < _kept.Count && (_kept[kept].Before <= i || i == Entries.Count); kept++) Add(_kept[kept].Block.Span);
            if (i < Entries.Count) Add(i >= 0 ? Entries[i].Stored() : _header.IsEmpty ? NewHeader : _header.Span);
        }
        byte[] body = [.. text.WrittenSpan.TrimEnd((byte)'\n'), .. _spaced ? "\n\n"u8 : "\n"u8];
        return _returns ? Replaced(body, "\n"u8, "\r\n"u8) : body;

        void Add(ReadOnlySpan<byte> block)
        {
            text.Write(block);
            text.Write("\n\n"u8);
        }
    }

    private static byte[] Replaced(ReadOnlySpan<byte> text, ReadOnlySpan<byte> what, ReadOnlySpan<byte> with)
    {
        var result = new ArrayBufferWriter<byte>(text.Length + text.Length / 16 + 1);
        while (text.IndexOf(what) is >= 0 and var at)
        {
            result.Write(text[..at]);
            result.Write(with);
            text = text[(at + what.Length)..];
        }
        result.Write(text);
        return result.WrittenSpan.ToArray();
    }

    public void Save(bool force = false)
    {
        byte[] bytes = ToBytes();
        if (File.Under == null)
        {
            string game = Translation.GameFolder(File);
            SafeWrite.CheckThere(game);
            SafeWrite.KeepOriginal(File.Path, game);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(File.Path))!);
        }
        File.Write(bytes, keep: 0, force);
        foreach (var entry in Entries)
            if (entry.Edited || entry.Raw.IsEmpty) entry.Written();
        _shorter = false;
        Forget();
    }

    internal static string StaleName(string name) => Path.ChangeExtension(name, ".stale.po");

    internal void Reheader(PoFile from)
    {
        if (!from._header.IsEmpty) _header = from._header;
        (_returns, _spaced) = (from._returns, from._spaced);
    }

    internal void Keep(PoFile from) => _kept.AddRange(from._kept.Select(kept => (Math.Min(kept.Before, Entries.Count), kept.Block)));

    private Dictionary<string, string> Translated()
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in Shown)
            if (entry.Translated) texts.TryAdd(entry.Original, entry.Text);
        return texts;
    }

    public string? Lookup(string original, string context = "") =>
        _terms.Value.GetValueOrDefault((context, original)) is { } entry ? entry.Translated ? entry.Text : null : _translated.Value.GetValueOrDefault(original);

    [MemberNotNull(nameof(_translated), nameof(_terms))]
    public void Forget() => (_translated, _terms) = (new(Translated), new(ByPlace));
}
