namespace Ayumu_Yumeji.Lcf;

public static class MapText
{
    private const string AsParent = "Same as parent map";

    public static readonly string[] MusicTypes = [AsParent, "Event setting", "Specify"];
    public static readonly string[] BackgroundTypes = [AsParent, "Terrain based", "Specify"];
    public static readonly string[] Access = [AsParent, "Enable", "Disable"];
    public static readonly string[] ScrollTypes = ["No loop", "Loop vertically", "Loop horizontally", "Both loop"];

    public static string Name(MapField field) => field switch
    {
        MapField.Size => "Map size",
        MapField.Tileset => "Tileset",
        MapField.ScrollType => "Scroll type",
        MapField.Parallax => "Parallax background",
        MapField.ParallaxAcross => "Parallax, horizontal",
        MapField.ParallaxDown => "Parallax, vertical",
        MapField.Dungeon => "Dungeon settings",
        _ => "Other settings",
    };

    public static string Value(MapField field, Map map, Func<int, string> tileset)
    {
        return field switch
        {
            MapField.Size => $"{map.Width} x {map.Height}",
            MapField.Tileset => $"{map.ChipsetId:0000} {tileset(map.ChipsetId)}".TrimEnd(),
            MapField.ScrollType => Words.Named(ScrollTypes, map.ScrollType),
            MapField.Parallax => !map.HasParallax ? Words.None : map.ParallaxName.Length > 0 ? map.ParallaxName : Words.NoPicture,
            MapField.ParallaxAcross => Drift(map.ParallaxLoopX, map.ParallaxAutoX, map.ParallaxSpeedX),
            MapField.ParallaxDown => Drift(map.ParallaxLoopY, map.ParallaxAutoY, map.ParallaxSpeedY),
            _ => "",
        };

        string Drift(bool loops, bool scrolls, int speed) => !map.HasParallax ? Words.None : !loops ? "No loop" : scrolls ? $"Loops, auto scroll at speed {speed}" : "Loops";
    }

    internal static string Changed(MapField field, Map was, Map now, Func<int, string> old, Func<int, string> made) => Words.Small(
        Value(field, was, old) is { Length: > 0 } said ? Words.Changed(Name(field), said, Value(field, now, made)) : $"{Name(field)} changed");
}
