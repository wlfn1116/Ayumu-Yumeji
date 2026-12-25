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
            FitFlags(page, game.Database.Is2003);
            var (found, newer) = (Lacking.Set(), Lacking.Set());
            Lacking.Fields(game, page, LcfSchema.Struct(Struct), found, newer);
            Lacking.Newer(newer, found);
            Lacking.Add(found, lacks);
            return page;
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }

    internal static void FitFlags(ChunkList page, bool is2003)
    {
        int needs = LcfSchema.Struct(Struct).Field("condition")!.Id, flags = LcfSchema.Struct("TroopPageCondition").Field("flags")!.Id;
        var condition = LcfIO.ReadStruct(page.Get(needs));
        if (condition.Get(flags) is not { } data) return;
        byte[] bits = data.ToArray();
        int bytes = is2003 ? 2 : 1;
        Array.Resize(ref bits, bytes);
        condition.Set(flags, bits);
        page.Set(needs, LcfIO.StructBytes(condition));
    }
}
