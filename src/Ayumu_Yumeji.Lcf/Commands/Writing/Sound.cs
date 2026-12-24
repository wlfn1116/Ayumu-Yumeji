using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record Sound(string Name, int Volume = 100, int Tempo = 100, int Balance = 50, int FadeIn = 0)
{
    public static readonly Sound None = new(Words.Silence);

    private static readonly StructDef Def = LcfSchema.Struct("Music");

    public bool Plays => !ResourceUses.IsNone(Name);

    internal Sound Turned() => this with { Name = $"{Name}+" };

    public static Sound Of(EventCommand command, Encoding encoding) => Of(command.Code, command.Args, command.Text(encoding));

    public static Sound Of(int code, IReadOnlyList<int> args, string name)
    {
        var (at, modes, fades) = code switch
        {
            Cmd.PlayBgm => (0, 4, true),
            Cmd.SystemBgm => (1, 5, true),
            Cmd.SystemSe => (1, 4, false),
            Cmd.AddMoveRoute => (2, 0, false),
            _ => (0, 3, false),
        };
        int read = 0, fade = fades ? Next(0) : 0;
        return new Sound(name, Next(100), Next(100), Next(50), fade);

        int Next(int usual)
        {
            int index = at + read++;
            return index < args.Count && new Slot(modes, read).Read(args) == 0 ? args[index] : usual;
        }
    }

    public static Sound Of(ChunkList record, Database db)
    {
        int Value(string key) => LcfValue.Int(record, Def.Field(key)!, db.Is2003);
        return new Sound(record.Str(Def.Field("name")!.Id, db.Encoding), Value("volume"), Value("tempo"), Value("balance"), Value("fadein"));
    }

    internal static Sound Buzzer(Database db) =>
        Of(LcfIO.ReadStruct(db.Single(DbSections.System).Get(LcfSchema.Struct("System").Field("buzzer_se")!.Id)), db);

    public ChunkList ToRecord(Database db)
    {
        var record = new ChunkList();
        LcfValue.SetText(record, Def.Field("name")!, Name, db.Encoding);
        foreach (var (key, value) in (ReadOnlySpan<(string, int)>)[("volume", Volume), ("tempo", Tempo), ("balance", Balance), ("fadein", FadeIn)]) LcfValue.SetInt(record, Def.Field(key)!, value);
        return record;
    }
}
