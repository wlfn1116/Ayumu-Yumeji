namespace Ayumu_Yumeji.Lcf;

public sealed record MapClip(Clip Source, byte[] File, ChunkList Fields, int Id)
{
    public const string Kind = "map";

    public static Clip Copy(Game game, MapInfo info, byte[] file) => Clip.From(game, Kind, [file, LcfIO.StructBytes(info.Raw)], $"map: {info.Id}");

    public static MapClip? Of(Clip clip)
    {
        if (clip.Kind != Kind || clip.Items.Count != 2) return null;
        try { return new MapClip(clip, clip.Items[0], LcfIO.ReadStruct(clip.Items[1]), clip.Number("map")); }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }

    public (byte[] File, ChunkList Fields, string Name)? For(Game game, ICollection<string> lost, ICollection<string> lacks)
    {
        try
        {
            var (from, to) = (Source.Encoding, game.Encoding);
            var map = Map.FromBytes(File, "", Id, from, Source.Is2003);
            byte[] file = File;
            if (!Transcode.Same(from, to))
            {
                map.Reencode(to, lost);
                file = map.ToBytes();
            }
            string name = Fields.Str(1, from);
            if (!Transcode.Fits(name, to)) lost.Add(name);
            var fields = Transcode.TreeFields(Fields, from, to, lost);
            var found = Lacking.Set();
            Lacking.Map(game, map, MapTree.Info(fields, to), found);
            Lacking.Add(found, lacks);
            return (file, fields, name);
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }
}
