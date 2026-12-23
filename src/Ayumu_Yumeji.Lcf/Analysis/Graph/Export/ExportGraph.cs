namespace Ayumu_Yumeji.Lcf;

public enum ExportDash : byte { Solid, Dotted, Dashed, Wavy }

public readonly record struct ExportPlace(int Map, int Event, int Page, int Line, int X, int Y, int Through);

public sealed record ExportWay(int Count, WayKind Kind, ExportPlace? First)
{
    public static readonly ExportWay None = new(0, WayKind.Free, null);

    public static ExportWay Of(MapWay way)
    {
        if (!way.Any || way.Teleports.Length == 0) return None;
        var first = way.First;
        return new ExportWay(way.Count, way.Kind, new ExportPlace(first.At.Map, first.At.Event, first.At.Page, first.At.Line, first.X, first.Y, first.Through));
    }

    public string KindName => Count == 0 ? "none" : WayWords.Kind(Kind);

    public static ExportDash DashOf(WayKind kind, bool withSave) => kind == WayKind.Uncertain ? ExportDash.Wavy
        : withSave || kind == WayKind.Conditional ? ExportDash.Dashed
        : kind == WayKind.Chance ? ExportDash.Dotted : ExportDash.Solid;
}

public sealed record ExportMap(int Id, string Name, string Caption, float X, float Y, int Distance, int World, bool NoWayIn, int Colour, bool Faint);

public sealed record ExportLink(int A, int B, ExportWay Forth, ExportWay Back, ExportDash Dash, bool Dim, bool ArrowForth, bool ArrowBack, float Opacity);

public sealed record ExportRoute(int Colour, int[] Maps, ExportDash[] Dashes, bool[] Dims);

public sealed record ExportLine(int From, int To, int Colour, ExportDash Dash, bool Dim, bool Beside, bool Both, float Width);

public sealed record ExportRing(int Distance, float Radius);

public sealed record ExportGraph(int Center, IReadOnlyList<ExportMap> Maps, IReadOnlyList<ExportLink> Links, IReadOnlyList<ExportRoute> Routes, IReadOnlyList<ExportLine> Lines,
                                 IReadOnlyList<ExportRing> Rings, bool DrawLinks = true);
