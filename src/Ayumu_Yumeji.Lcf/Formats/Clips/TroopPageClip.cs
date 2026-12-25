namespace Ayumu_Yumeji.Lcf;

public sealed record TroopPageClip(Clip Source, ChunkList Page)
{
    public const string Kind = "troop page";
    private const string Struct = "TroopPage";

    public static Clip Copy(Game game, ChunkList page) => Clip.From(game, Kind, [LcfIO.StructBytes(page)]);

    public static TroopPageClip? Of(Clip clip)
    {
        if (clip.Kind != Kind || clip.Items.Count != 1) return null;
        try { return new TroopPageClip(clip, Clip.Whole(LcfValue.Checked(Struct, clip.Items[0]))); }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }

    public ChunkList? For(Game game, ICollection<string> lost, ICollection<string> lacks)
    {
        try
        {
            var page = Transcode.Record(Page, Struct, Source.Encoding, game.Encoding, lost);
            var (found, newer) = (Lacking.Set(), Lacking.Set());
            Lacking.Fields(game, page, LcfSchema.Struct(Struct), found, newer);
            Lacking.Newer(newer, found);
            Lacking.Add(found, lacks);
            return page;
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }
}
