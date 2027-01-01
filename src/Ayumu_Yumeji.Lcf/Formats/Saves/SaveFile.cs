using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class SaveFile : IPageState
{
    private const string Header = "LcfSaveData";
    private const int TitleChunk = 0x64, SystemChunk = 0x65, PicturesChunk = 0x67, LocationChunk = 0x68, ActorsChunk = 0x6C,
                      InventoryChunk = 0x6D, MapInfoChunk = 0x6F, EventStateChunk = 0x71, CommonEventsChunk = 0x72, EasyRpgChunk = 0xC8;

    private Parts _parts = null!;
    private Encoding _gameEncoding = Encoding.UTF8, _names = Encoding.UTF8;
    private readonly Dictionary<int, byte> _itemUses = [];

    public StoredFile File { get; private set; } = null!;
    public bool[] Switches { get; private set; } = [false];
    public int[] Variables { get; private set; } = [0];
    public SortedDictionary<int, int> Items { get; } = [];
    public List<int> Party { get; private set; } = [];
    public SortedDictionary<int, SaveActor> Actors { get; } = [];
    public int Gold { get; private set; }
    public int Steps { get; private set; }
    public int MapId { get; private set; }
    public int X { get; private set; }
    public int Y { get; private set; }
    public int SaveCount { get; private set; }
    public string HeroName => _hero.Name;
    public int HeroLevel => _hero.Level;
    public DateTime? Written { get; private set; }

    public int SwitchCount => Switches.Length - 1;
    public int VariableCount => Variables.Length - 1;

    public static SaveFile Load(string path, Encoding gameEncoding)
    {
        byte[] data = FileStamp.Read(path, out var stamp);
        var save = new SaveFile { File = new StoredFile(path, null, stamp), _gameEncoding = gameEncoding };
        var file = LcfFile.Read(data, Header, Path.GetFileName(path));
        file.RequireUpTo(file.Top.Has(TitleChunk) ? CommonEventsChunk : LastOfNewGame, path);
        save.Read(file);
        return save;
    }

    private void Read(LcfFile file)
    {
        var top = file.Top;
        ChunkList title = LcfIO.ReadStruct(top.Get(TitleChunk)), system = LcfIO.ReadStruct(top.Get(SystemChunk)),
                  inventory = LcfIO.ReadStruct(top.Get(InventoryChunk)), location = LcfIO.ReadStruct(top.Get(LocationChunk));
        var actors = LcfIO.ReadArray(top.Get(ActorsChunk));
        _parts = new Parts(file, system, inventory, location, actors);
        system.RequireNumbers(0x1F, 0x21);
        inventory.RequireNumbers(0x01, 0x0B, TimerField(1), TimerField(2));
        location.RequireNumbers(0x6F, 0x70, 0x71, 0x72, 0x73, 0x83);
        foreach (var c in actors.Values) c.RequireNumbers(0x33, ClassField);

        var switches = system.Get(0x20) is { } on ? on.Span : [];
        Switches = new bool[switches.Length + 1];
        for (int i = 0; i < switches.Length; i++) Switches[i + 1] = switches[i] != 0;
        int[] variables = LcfIO.Numbers<int>(system.Get(0x22));
        Variables = new int[variables.Length + 1];
        variables.CopyTo(Variables, 1);
        SaveCount = system.Int(0x83);

        short[] ids = LcfIO.Numbers<short>(inventory.Get(0x0C));
        var counts = inventory.Get(0x0D) is { } held ? held.Span : [];
        var uses = inventory.Get(0x0E) is { } used ? used.Span : [];
        if (counts.Length > ids.Length || uses.Length > ids.Length) throw LcfIO.Damaged;
        for (int i = 0; i < ids.Length; i++)
        {
            Items[ids[i]] = i < counts.Length ? counts[i] : 0;
            _itemUses[ids[i]] = i < uses.Length ? uses[i] : (byte)0;
        }
        Party = [.. LcfIO.Numbers<short>(inventory.Get(0x02)).Select(id => (int)id)];
        Gold = inventory.Int(0x15);
        Steps = inventory.Int(0x2A);

        MapId = location.Int(0x0B);
        X = location.Int(0x0C);
        Y = location.Int(0x0D);

        _names = NameEncoding(LcfIO.ReadStruct(top.Get(EasyRpgChunk)).Int(2), actors.Values.SelectMany(c => new[] { c.Get(1), c.Get(2) }).Append(title.Get(0x0B)));
        foreach (var (id, c) in actors)
            Actors[id] = new SaveActor
            {
                Name = Name(c.Get(1)),
                Level = c.Int(0x1F, 1),
                Exp = c.Int(0x20),
                HpBonus = c.Int(0x21, -1),
                Hp = c.Int(0x47),
                Skills = [.. LcfIO.Numbers<short>(c.Get(0x34))],
                Equipment = LcfIO.Numbers<short>(c.Get(0x3D)),
            };

        _hero = (title.Get(0x0B) is { } hero ? Decode(hero.Span) : "", title.Int(0x0C), title.Int(0x0D));
        if (title.Get(1) is { Length: 8 } stamp)
        {
            double days = BitConverter.ToDouble(stamp.Span);
            if (double.IsFinite(days) && days is > 1 and < 2958465) Written = DateTime.FromOADate(days);
        }
        Keep();
    }

    private static readonly byte[] DefaultMark = [1];

    private static bool IsDefaultMark(ReadOnlySpan<byte> raw) => raw.Length == 1 && raw[0] == 1;

    private string? Name(ReadOnlyMemory<byte>? raw) => raw is not { } bytes || IsDefaultMark(bytes.Span) ? null : Decode(bytes.Span);

    private Encoding NameEncoding(int stated, IEnumerable<ReadOnlyMemory<byte>?> names)
    {
        if (stated > 0 && Transcode.Known(stated) is { } known) return known;
        var telling = names.OfType<ReadOnlyMemory<byte>>().Where(name => !Ascii.IsValid(name.Span)).ToList();
        return telling.Count > 0 && telling.TrueForAll(name => ValidUtf8(name.Span)) ? Encoding.UTF8 : _gameEncoding;
    }

    private string Decode(ReadOnlySpan<byte> raw) => (_names.CodePage == Encoding.UTF8.CodePage && !ValidUtf8(raw) ? _gameEncoding : _names).GetString(raw);

    private byte[] Encode(string text) => _names.GetBytes(text);

    private static bool ValidUtf8(ReadOnlySpan<byte> raw)
    {
        try
        {
            new UTF8Encoding(false, throwOnInvalidBytes: true).GetCharCount(raw);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    public bool Switch(int id) => Switches.At(id, false);

    public int Variable(int id) => Variables.At(id, 0);

    public int ItemCount(int id) => Items.GetValueOrDefault(id);

    public bool Held(int item) => Held(item, Party);

    public bool Held(int item, IReadOnlyList<int> party) =>
        Carries(item) || (item > 0 && party.Any(id => Actors.TryGetValue(id, out var actor) && Array.Exists(actor.Equipment, worn => worn == item)));

    public bool Carries(int item) => ItemCount(item) > 0;

    public bool InParty(int actor) => Party.Contains(actor);

    SaveFile IPageState.Save => this;

    IReadOnlyList<int> IPageState.Party => Party;

    public int TimerSeconds(int timer) => _timers.TryGetValue(timer, out int seconds) ? seconds : _parts.Inventory.Int(TimerField(timer)) / Fps;

    private static int TimerField(int timer) => timer == 2 ? 0x1B : 0x17;
}
