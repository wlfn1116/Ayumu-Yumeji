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
                foreach (var field in LcfSchema.Struct(Section.Struct).Fields.Where(field => field.Default != field.Default2003))
                    foreach (var record in records)
                        if (record.Get(field.Id) == null) record.SetInt(field.Id, field.DefaultFor(Is2003));
            Lacking.Records(game, Section, records, lacks);
            return records;
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }
}
