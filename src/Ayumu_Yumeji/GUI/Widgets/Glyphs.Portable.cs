using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static partial class Glyphs
{
    public const bool Drawn = true;

    private const float Grid = 24f, Stroke = 1f / 16f;
    private const int CurveSteps = 8;

    // The outlines are Lucide's (lucide.dev), as SVG paths on a 24 by 24 grid.
    private static readonly Dictionary<Glyph, string> Outlines = new()
    {
        [Glyph.Back] = "M12 19l-7-7 7-7M19 12H5",
        [Glyph.Forward] = "M5 12h14M12 5l7 7-7 7",
        [Glyph.ZoomOut] = "M3 11a8 8 0 1 0 16 0a8 8 0 1 0 -16 0zM21 21l-4.35-4.35M8 11h6",
        [Glyph.ZoomIn] = "M3 11a8 8 0 1 0 16 0a8 8 0 1 0 -16 0zM21 21l-4.35-4.35M8 11h6M11 8v6",
        [Glyph.GameView] = "M6 11h4M8 9v4M15 12h.01M18 10h.01M17.32 5H6.68a4 4 0 0 0-3.978 3.59C2.604 9.416 2 14.456 2 16a3 3 0 0 0 3 3c1 0 1.5-.5 2-1l1.414-1.414A2 2 0 0 1 9.828 16h4.344a2 2 0 0 1 1.414 .586L17 18c.5 .5 1 1 2 1a3 3 0 0 0 3-3c0-1.545-.604-6.584-.702-7.41A4 4 0 0 0 17.32 5z",
        [Glyph.EditorView] = "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1 -2 2h-14a2 2 0 0 1 -2 -2v-14a2 2 0 0 1 2 -2zM3 9h18M3 15h18M9 3v18M15 3v18",
        [Glyph.Show] = "M2.062 12.348a1 1 0 0 1 0-.696a10.75 10.75 0 0 1 19.876 0a1 1 0 0 1 0 .696a10.75 10.75 0 0 1-19.876 0M9 12a3 3 0 1 0 6 0a3 3 0 1 0 -6 0z",
        [Glyph.Events] = "M4 14a1 1 0 0 1-.78-1.63l9.9-10.2a.5 .5 0 0 1 .86 .46l-1.92 6.02A1 1 0 0 0 13 10h7a1 1 0 0 1 .78 1.63l-9.9 10.2a.5 .5 0 0 1-.86-.46l1.92-6.02A1 1 0 0 0 11 14z",
        [Glyph.Pencil] = "M21.174 6.812a1 1 0 0 0-3.986-3.987L3.842 16.174a2 2 0 0 0-.5 .83l-1.321 4.352a.5 .5 0 0 0 .623 .622l4.353-1.32a2 2 0 0 0 .83-.497zM15 5l4 4",
        [Glyph.Cut] = "M3 6a3 3 0 1 0 6 0a3 3 0 1 0 -6 0zM3 18a3 3 0 1 0 6 0a3 3 0 1 0 -6 0zM8.12 8.12L12 12M20 4L8.12 15.88M14.8 14.8L20 20",
        [Glyph.Copy] = "M10 8h10a2 2 0 0 1 2 2v10a2 2 0 0 1 -2 2h-10a2 2 0 0 1 -2 -2v-10a2 2 0 0 1 2 -2zM4 16c-1.1 0-2-.9-2-2V4c0-1.1 .9-2 2-2h10c1.1 0 2 .9 2 2",
        [Glyph.Paste] = "M9 2h6a1 1 0 0 1 1 1v2a1 1 0 0 1 -1 1h-6a1 1 0 0 1 -1 -1v-2a1 1 0 0 1 1 -1zM16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2",
        [Glyph.Clear] = "M7 21l-4.3-4.3c-1-1-1-2.5 0-3.4l9.6-9.6c1-1 2.5-1 3.4 0l5.6 5.6c1 1 1 2.5 0 3.4L13 21M22 21H7M5 11l9 9",
        [Glyph.Undo] = "M9 14L4 9l5-5M4 9h10.5a5.5 5.5 0 0 1 0 11H11",
        [Glyph.Redo] = "M15 14l5-5-5-5M20 9H9.5a5.5 5.5 0 0 0 0 11H13",
        [Glyph.Save] = "M15.2 3a2 2 0 0 1 1.4 .6l3.8 3.8a2 2 0 0 1 .6 1.4V19a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2zM17 21v-7a1 1 0 0 0-1-1H8a1 1 0 0 0-1 1v7M7 3v4a1 1 0 0 0 1 1h7",
        [Glyph.SaveAs] = "M10 2v3a1 1 0 0 0 1 1h5M18 18v-6a1 1 0 0 0-1-1h-6a1 1 0 0 0-1 1v6M18 22H4a2 2 0 0 1-2-2V6M8 18a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9.172a2 2 0 0 1 1.414 .586l2.828 2.828A2 2 0 0 1 22 6.828V16a2 2 0 0 1-2 2z",
        [Glyph.Revert] = "M3 12a9 9 0 1 0 9-9a9.75 9.75 0 0 0-6.74 2.74L3 8M3 3v5h5",
        [Glyph.Play] = "M6 3l14 9-14 9z",
        [Glyph.TestPlay] = "M8 2l1.88 1.88M14.12 3.88L16 2M9 7.13v-1a3 3 0 1 1 6 0v1M12 20c-3.3 0-6-2.7-6-6v-3a4 4 0 0 1 4-4h4a4 4 0 0 1 4 4v3c0 3.3-2.7 6-6 6M12 20v-9M6.53 9C4.6 8.8 3 7.1 3 5M6 13H2M3 21c0-2.1 1.7-3.9 3.8-4M20.97 5c0 2.1-1.6 3.8-3.5 4M22 13h-4M17.2 17c2.1 .1 3.8 1.9 3.8 4",
        [Glyph.Add] = "M5 12h14M12 5v14",
        [Glyph.Delete] = "M3 6h18M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2M10 11v6M14 11v6",
        [Glyph.Browse] = "M20 20a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.69-.9L9.6 3.9A2 2 0 0 0 7.93 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2z",
        [Glyph.Open] = "M6 14l1.5-2.9A2 2 0 0 1 9.24 10H20a2 2 0 0 1 1.94 2.5l-1.54 6a2 2 0 0 1-1.95 1.5H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h3.9a2 2 0 0 1 1.69 .9l.81 1.2a2 2 0 0 0 1.67 .9H18a2 2 0 0 1 2 2v2",
        [Glyph.Swap] = "M21 16l-4 4-4-4M17 20V4M3 8l4-4 4 4M7 4v16",
        [Glyph.Shuffle] = "M18 14l4 4-4 4M18 2l4 4-4 4M2 18h1.973a4 4 0 0 0 3.3-1.7l5.454-8.6a4 4 0 0 1 3.3-1.7H22M2 6h1.972a4 4 0 0 1 3.6 2.2M22 18h-6.041a4 4 0 0 1-3.3-1.8l-.359-.45",
        [Glyph.Note] = "M4 18a4 4 0 1 0 8 0a4 4 0 1 0 -8 0zM12 18V2l7 4",
        [Glyph.Refresh] = "M3 12a9 9 0 0 1 9-9a9.75 9.75 0 0 1 6.74 2.74L21 8M21 3v5h-5M21 12a9 9 0 0 1-9 9a9.75 9.75 0 0 1-6.74-2.74L3 16M8 16H3v5",
        [Glyph.Fit] = "M8 3H5a2 2 0 0 0-2 2v3M21 8V5a2 2 0 0 0-2-2h-3M3 16v3a2 2 0 0 0 2 2h3M16 21h3a2 2 0 0 0 2-2v-3",
        [Glyph.Home] = "M15 21v-8a1 1 0 0 0-1-1h-4a1 1 0 0 0-1 1v8M3 10a2 2 0 0 1 .709-1.528l7-5.999a2 2 0 0 1 2.582 0l7 5.999A2 2 0 0 1 21 10v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z",
        [Glyph.Export] = "M12 2v13M16 6l-4-4-4 4M4 12v8a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-8",
        [Glyph.Compare] = "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1 -2 2h-14a2 2 0 0 1 -2 -2v-14a2 2 0 0 1 2 -2zM12 3v18",
        [Glyph.Directions] = "M3 19a3 3 0 1 0 6 0a3 3 0 1 0 -6 0zM15 5a3 3 0 1 0 6 0a3 3 0 1 0 -6 0zM9 19h8.5a3.5 3.5 0 0 0 0-7h-11a3.5 3.5 0 0 1 0-7H15",
        [Glyph.Picture] = "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1 -2 2h-14a2 2 0 0 1 -2 -2v-14a2 2 0 0 1 2 -2zM7 9a2 2 0 1 0 4 0a2 2 0 1 0 -4 0zM21 15l-3.086-3.086a2 2 0 0 0-2.828 0L6 21",
        [Glyph.Flag] = "M4 22V4a1 1 0 0 1 .4-.8A6 6 0 0 1 8 2c3 0 5 2 7.333 2C16.889 4 17.911 3.733 18.4 3.2A1 1 0 0 1 20 4v10a1 1 0 0 1-.4 .8A6 6 0 0 1 16 16c-3 0-5-2-8-2a6 6 0 0 0-4 1.528",
        [Glyph.Area] = "M5 3a2 2 0 0 0-2 2M19 3a2 2 0 0 1 2 2M21 19a2 2 0 0 1-2 2M5 21a2 2 0 0 1-2-2M9 3h1M9 21h1M14 3h1M14 21h1M3 9v1M21 9v1M3 14v1M21 14v1",
        [Glyph.Link] = "M10 13a5 5 0 0 0 7.54 .54l3-3a5 5 0 0 0-7.07-7.07l-1.72 1.71M14 11a5 5 0 0 0-7.54-.54l-3 3a5 5 0 0 0 7.07 7.07l1.71-1.71",
        [Glyph.Upload] = "M12 3v12M17 8l-5-5-5 5M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4",
        [Glyph.Download] = "M12 15V3M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4M7 10l5 5 5-5",
        [Glyph.Unlock] = "M5 11h14a2 2 0 0 1 2 2v7a2 2 0 0 1 -2 2h-14a2 2 0 0 1 -2 -2v-7a2 2 0 0 1 2 -2zM7 11V7a5 5 0 0 1 9.9-1",
        [Glyph.Lock] = "M5 11h14a2 2 0 0 1 2 2v7a2 2 0 0 1 -2 2h-14a2 2 0 0 1 -2 -2v-7a2 2 0 0 1 2 -2zM7 11V7a5 5 0 0 1 10 0v4",
        [Glyph.Check] = "M20 6L9 17l-5-5",
        [Glyph.MapPin] = "M20 10c0 4.993-5.539 10.193-7.399 11.799a1 1 0 0 1-1.202 0C9.539 20.193 4 14.993 4 10a8 8 0 0 1 16 0M9 10a3 3 0 1 0 6 0a3 3 0 1 0 -6 0z",
        [Glyph.Code] = "M16 18l6-6-6-6M8 6l-6 6 6 6",
    };

    private readonly record struct Line(Vector2[] Points, bool Closed);

    private static readonly Dictionary<(Glyph Glyph, float Side), List<Line>> Lines = [];

    private static partial void Symbol(Glyph glyph, Vector2 corner, float side, uint color)
    {
        float thick = MathF.Max(1f, MathF.Round(side * Stroke));
        if (!Lines.TryGetValue((glyph, side), out var lines))
        {
            Lines[(glyph, side)] = lines = Traced(Outlines[glyph]);
            Sharpen(lines, side, thick);
        }
        var list = ImGui.GetWindowDrawList();
        foreach (var (points, closed) in lines)
        {
            foreach (var point in points) list.PathLineTo(corner + point);
            list.PathStroke(color, thick, closed ? ImDrawFlags.Closed : ImDrawFlags.None);
        }
    }

    private static void Sharpen(List<Line> lines, float side, float thick)
    {
        float unit = side / Grid, middle = (side + (side + thick) % 2f) * 0.5f;
        var ends = lines.ConvertAll(line => (First: Vector2.Normalize(line.Points[0] - line.Points[1]), Last: Vector2.Normalize(line.Points[^1] - line.Points[^2])));
        float[][] straight = [Straight(lines, 0), Straight(lines, 1)];
        float[][] whole = Array.ConvertAll(straight, all => Array.ConvertAll(all, at => MathF.Round((at - Grid * 0.5f) * unit, MidpointRounding.AwayFromZero) + middle));
        foreach (var ((points, closed), (first, last)) in lines.Zip(ends))
        {
            foreach (ref var point in points.AsSpan()) point = new Vector2(Placed(point.X, straight[0], whole[0]), Placed(point.Y, straight[1], whole[1]));
            if (closed) continue;
            points[0] += first * thick * 0.5f;
            points[^1] += last * thick * 0.5f;
        }

        float Placed(float at, float[] from, float[] to)
        {
            if (from.Length == 0) return at * unit;
            int next = Array.FindIndex(from, line => line >= at), last = next < 0 ? from.Length - 1 : Math.Max(next - 1, 0);
            if (next <= 0) return to[last] + (at - from[last]) * unit;
            return float.Lerp(to[last], to[next], (at - from[last]) / (from[next] - from[last]));
        }
    }

    private static float[] Straight(List<Line> lines, int axis)
    {
        var found = new SortedSet<float>();
        foreach (var (points, closed) in lines)
            for (int i = closed ? 0 : 1; i < points.Length; i++)
            {
                Vector2 from = points[i == 0 ? ^1 : i - 1], to = points[i];
                if (from[axis] == to[axis]) found.Add(to[axis]);
                if (closed || from[1 - axis] != to[1 - axis]) continue;
                if (i == 1) found.Add(from[axis]);
                if (i == points.Length - 1) found.Add(to[axis]);
            }
        return [.. found];
    }

    [GeneratedRegex(@"([MLHVCAZ])([^MLHVCAZ]*)", RegexOptions.IgnoreCase)]
    private static partial Regex Step();

    [GeneratedRegex(@"-?(?:\d+\.?\d*|\.\d+)")]
    private static partial Regex Number();

    private static List<Line> Traced(string outline)
    {
        var lines = new List<Line>();
        var line = new List<Vector2>();
        Vector2 at = default;
        void End(bool closed)
        {
            if (closed && Vector2.DistanceSquared(line[0], line[^1]) < 1e-4f) line.RemoveAt(line.Count - 1);
            if (line.Count > 1) lines.Add(new Line([.. line], closed));
            line.Clear();
        }
        foreach (Match step in Step().Matches(outline))
        {
            char kind = step.Groups[1].Value[0], upper = char.ToUpperInvariant(kind);
            float[] n = [.. Number().Matches(step.Groups[2].Value).Select(number => float.Parse(number.ValueSpan, CultureInfo.InvariantCulture))];
            if (upper == 'Z')
            {
                at = line[0];
                End(closed: true);
                continue;
            }
            int size = upper switch { 'H' or 'V' => 1, 'C' => 6, 'A' => 7, _ => 2 };
            for (int i = 0; i + size <= n.Length; i += size)
            {
                Vector2 from = kind == upper ? default : at, start = at;
                at = upper switch
                {
                    'H' => new(from.X + n[i], at.Y),
                    'V' => new(at.X, from.Y + n[i]),
                    _ => from + new Vector2(n[i + size - 2], n[i + size - 1]),
                };
                at = Vector2.Round(at * 1000f) / 1000f;
                if (upper == 'M' && i == 0) End(closed: false);
                if (upper == 'C') Curve(line, start, from + new Vector2(n[i], n[i + 1]), from + new Vector2(n[i + 2], n[i + 3]), at);
                else if (upper == 'A') Arc(line, start, at, n[i], n[i + 3] != 0f, n[i + 4] != 0f);
                else line.Add(at);
            }
        }
        End(closed: false);
        return lines;
    }

    private static void Curve(List<Vector2> line, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        for (int i = 1; i <= CurveSteps; i++)
        {
            float t = i / (float)CurveSteps, u = 1f - t;
            line.Add(a * (u * u * u) + b * (3f * u * u * t) + c * (3f * u * t * t) + d * (t * t * t));
        }
    }

    private static void Arc(List<Vector2> line, Vector2 from, Vector2 to, float radius, bool large, bool clockwise)
    {
        Vector2 half = (to - from) * 0.5f;
        radius = MathF.Max(radius, half.Length());
        float away = MathF.Sqrt(MathF.Max(0f, radius * radius - half.LengthSquared())) / half.Length();
        Vector2 center = from + half + new Vector2(-half.Y, half.X) * (large == clockwise ? -away : away);
        float first = MathF.Atan2(from.Y - center.Y, from.X - center.X), last = MathF.Atan2(to.Y - center.Y, to.X - center.X), turn = last - first;
        if (clockwise && turn <= 0f) turn += MathF.Tau;
        else if (!clockwise && turn >= 0f) turn -= MathF.Tau;
        int steps = Math.Max(2, (int)MathF.Ceiling(MathF.Abs(turn) / MathF.Tau * 32f));
        for (int i = 1; i < steps; i++) line.Add(center + radius * new Vector2(MathF.Cos(first + turn * i / steps), MathF.Sin(first + turn * i / steps)));
        line.Add(to);
    }
}
