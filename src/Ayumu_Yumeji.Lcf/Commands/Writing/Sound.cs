using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record Sound(string Name, int Volume = 100, int Tempo = 100, int Balance = 50, int FadeIn = 0)
{
    public static readonly Sound None = new(Words.Silence);

    private static readonly StructDef Def = LcfSchema.Struct("Music");

    public bool Plays => !ResourceUses.IsNone(Name);

    public static Sound Of(EventCommand command, Encoding encoding) => new(command.Text(encoding), command.Arg(0), command.Arg(1), command.Arg(2));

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
