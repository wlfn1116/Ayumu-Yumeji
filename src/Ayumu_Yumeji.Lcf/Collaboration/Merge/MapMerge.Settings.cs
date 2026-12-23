namespace Ayumu_Yumeji.Lcf;

public sealed partial class MapMerge
{
    public bool BackgroundAsOne => Here.HasParallax != There.HasParallax;

    private void AddSettings()
    {
        foreach (var field in Differing(Here, There))
        {
            var side = MergeSide.Unknown;
            if (_original != null)
            {
                object was = Value(_original.Shape, field);
                side = SideOf(!was.Equals(Value(Here, field)), !was.Equals(Value(There, field)));
            }
            bool again = side == MergeSide.Both && Left.Contains(field.ToString());
            Add(by => new MapSettingChange(field, by, Conflicting(by), by == MergeSide.Both ? Why("Both sides changed it.", again) : "") { AsksAgain = again }, side);
        }
    }

    private static readonly int[] KnownSettings =
        [1, 0x0B, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, .. Dungeon.Fields, .. MapOriginal.NotSettings];

    internal static List<MapField> Differing(Map here, Map there)
    {
        bool asOne = here.HasParallax != there.HasParallax;
        return [.. Enum.GetValues<MapField>().Where(field => !(asOne && field is MapField.ParallaxAcross or MapField.ParallaxDown) &&
                                                             !Value(here, field, asOne).Equals(Value(there, field, asOne)))];
    }

    private object Value(Map map, MapField field) => Value(map, field, BackgroundAsOne);

    private static object Value(Map map, MapField field, bool backgroundAsOne) => field switch
    {
        MapField.Parallax when backgroundAsOne => (map.HasParallax, Background(map), Across(map), Down(map)),
        MapField.Size => (map.Width, map.Height),
        MapField.Tileset => map.ChipsetId,
        MapField.ScrollType => map.ScrollType,
        MapField.Parallax => Background(map),
        MapField.ParallaxAcross => Across(map),
        MapField.ParallaxDown => Down(map),
        MapField.Dungeon => Generator(map),
        _ => Convert.ToBase64String(LcfIO.StructBytes(map.Raw.Except(KnownSettings))),
    };

    private static string Background(Map map) => map.HasParallax ? map.ParallaxName : "";

    private static (bool Loops, bool Scrolls, int Speed) Across(Map map) => Drift(map.HasParallax && map.ParallaxLoopX, map.ParallaxAutoX, map.ParallaxSpeedX);

    private static (bool Loops, bool Scrolls, int Speed) Down(Map map) => Drift(map.HasParallax && map.ParallaxLoopY, map.ParallaxAutoY, map.ParallaxSpeedY);

    private static (bool Loops, bool Scrolls, int Speed) Drift(bool loops, bool scrolls, int speed) =>
        (loops, loops && scrolls, loops && scrolls ? speed : 0);

    private static string Generator(Map map)
    {
        var settings = Dungeon.Read(map.Raw, out bool made);
        if (!made) return "";
        var fields = new ChunkList();
        Dungeon.Write(fields, settings);
        return Convert.ToBase64String(LcfIO.StructBytes(fields));
    }

    private void Set(Map map, Map from, MapField field)
    {
        var (to, take) = (map.Settings, from.Settings);
        switch (field)
        {
            case MapField.Tileset: to = to with { ChipsetId = take.ChipsetId }; break;
            case MapField.ScrollType: to = to with { ScrollType = take.ScrollType }; break;
            case MapField.Parallax when BackgroundAsOne: to = take with { ChipsetId = to.ChipsetId, ScrollType = to.ScrollType }; break;
            case MapField.Parallax: to = to with { HasParallax = take.HasParallax, ParallaxName = take.ParallaxName }; break;
            case MapField.ParallaxAcross:
                to = to with { ParallaxLoopX = take.ParallaxLoopX, ParallaxAutoX = take.ParallaxAutoX, ParallaxSpeedX = take.ParallaxSpeedX };
                break;
            case MapField.ParallaxDown:
                to = to with { ParallaxLoopY = take.ParallaxLoopY, ParallaxAutoY = take.ParallaxAutoY, ParallaxSpeedY = take.ParallaxSpeedY };
                break;
            case MapField.Dungeon: map.SetDungeonFields(from.DungeonFields()); break;
            case MapField.Other: map.SetRaw(KnownSettings, from.Raw); break;
        }
        map.Set(to);
    }
}
