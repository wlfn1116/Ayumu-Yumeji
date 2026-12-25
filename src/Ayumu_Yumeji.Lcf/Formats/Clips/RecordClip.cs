using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record RecordClip(DbSection Section, int CodePage, bool Is2003, IReadOnlyList<ChunkList> Records)
{
    public const string Kind = "records";

    public Clip ToClip() => new(Kind, [$"section: {Section.Key}"], CodePage, Is2003, [.. Records.Select(record => LcfIO.StructBytes(record))]);

    public static RecordClip? Of(Clip clip)
    {
        if (clip.Kind != Kind || clip.Items.Count == 0 || DbSections.All.FirstOrDefault(section => section.Key == clip.Field("section")) is not { IsTable: true } found) return null;
        try { return new RecordClip(found, clip.CodePage, clip.Is2003, [.. clip.Items.Select(item => Clip.Whole(LcfValue.Checked(found.Struct, item)))]); }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }

    public List<ChunkList>? For(Game game, ICollection<string> lost, ICollection<string> lacks)
    {
        var db = game.Database;
        try
        {
            List<ChunkList> records = [.. LcfIO.ReadArray(Transcode.DatabasePart(Section, LcfIO.ArrayBytes(Records), Encoding.GetEncoding(CodePage), db.Encoding, lost)).Values];
            if (Is2003 != db.Is2003)
                foreach (var record in records) Convert(record, db);
            Lacking.Records(game, Section, records, lacks);
            return records;
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }

    private void Convert(ChunkList record, Database to)
    {
        var def = LcfSchema.Struct(Section.Struct);
        foreach (var field in def.Fields.Where(field => field.Default != field.Default2003))
            if (record.Get(field.Id) == null) record.SetInt(field.Id, field.DefaultFor(Is2003));
        if (Section == DbSections.Actors) FitLevels(record, def, Experience.Levels(to.Is2003));
        if (Section == DbSections.Troops)
        {
            int field = def.Field("pages")!.Id;
            var pages = LcfIO.ReadArray(record.Get(field));
            foreach (var page in pages.Values) TroopPageClip.FitFlags(page, to.Is2003);
            record.Set(field, LcfIO.ArrayBytes(pages));
        }
        foreach (var chunk in BlankRecord.Of(Section, to.Is2003))
            if (!record.Has(chunk.Id)) record.Set(chunk.Id, chunk.Data);
    }

    private static void FitLevels(ChunkList actor, StructDef def, int levels)
    {
        int field = def.Field("parameters")!.Id, curves = RuntimeLimits.Curves.Length;
        short[] held = LcfIO.Numbers<short>(actor.Get(field));
        int had = held.Length / curves;
        if (had == 0) return;
        actor.Set(field, LcfIO.NumberBytes<short>([.. Enumerable.Range(0, levels * curves).Select(at => held[at / levels * had + Math.Min(at % levels, had - 1)])]));
        foreach (string key in (string[])["initial_level", "final_level"])
            if (actor.Int(def.Field(key)!.Id, 1) > levels) actor.SetInt(def.Field(key)!.Id, levels);
    }
}
