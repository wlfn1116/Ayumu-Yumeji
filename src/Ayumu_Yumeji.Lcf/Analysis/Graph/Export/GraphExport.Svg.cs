using System.Globalization;
using System.Text;
using System.Xml;

namespace Ayumu_Yumeji.Lcf;

public static partial class GraphExport
{
    private const float NodeWide = MapArrangement.NodeWidth, NodeTall = MapArrangement.NodeHeight, Frame = 2f, Arrow = 10f, Lane = 5f, RouteWide = 3f;
    private const int NameLimit = 22;
    private const float ClosedOpacity = 0.8f, BookmarkWide = 10f, BookmarkTall = 13f;
    private const string Ground = "#0c0d11", LineColour = "#8c95a6", ClosedColour = "#e5484d", NameColour = "#d0d5de", BookmarkColour = "#f2c94c", EmptyColour = "#1a1c23", XLink = "http://www.w3.org/1999/xlink";

    public static byte[] Svg(ExportGraph graph, IReadOnlyDictionary<int, Picture>? pictures = null) => Xml(xml => new SvgDrawing(graph, pictures, xml).Write());

    private sealed class SvgDrawing
    {
        private readonly ExportGraph _graph;
        private readonly IReadOnlyList<ExportMap> _maps;
        private readonly Picture?[] _pictures;
        private readonly XmlWriter _xml;
        private readonly Dictionary<int, int> _nodeOf;
        private readonly (float X, float Y)[] _half;
        private readonly int[] _frames;
        private readonly List<(int Node, int Before, int Colour)> _marks = [];

        public SvgDrawing(ExportGraph graph, IReadOnlyDictionary<int, Picture>? pictures, XmlWriter xml)
        {
            (_graph, _maps, _xml) = (graph, graph.Maps, xml);
            _nodeOf = new Dictionary<int, int>(_maps.Count);
            (_pictures, _half, _frames) = (new Picture?[_maps.Count], new (float, float)[_maps.Count], new int[_maps.Count]);
            for (int i = 0; i < _maps.Count; i++)
            {
                _nodeOf[_maps[i].Id] = i;
                _half[i] = (NodeWide * 0.5f, NodeTall * 0.5f);
                if (pictures == null || !pictures.TryGetValue(_maps[i].Id, out var picture) || picture.Width <= 0 || picture.Height <= 0) continue;
                float scale = MathF.Min((NodeWide - Frame * 2f) / picture.Width, (NodeTall - Frame * 2f) / picture.Height);
                (_pictures[i], _half[i]) = (picture, (picture.Width * scale * 0.5f + Frame, picture.Height * scale * 0.5f + Frame));
            }
            foreach (var route in graph.Routes)
                for (int i = 0; i < route.Maps.Length; i++)
                    if (_nodeOf.TryGetValue(route.Maps[i], out int node) && (_frames[node] == 0 || (graph.DrawLinks && i > 0 && i < route.Maps.Length - 1)))
                        _marks.Add((node, _frames[node]++, route.Colour));
        }

        public void Write()
        {
            var (minX, minY, maxX, maxY) = Bounds();
            _xml.WriteStartElement("svg", "http://www.w3.org/2000/svg");
            _xml.WriteAttributeString("xmlns", "xlink", null, XLink);
            _xml.WriteAttributeString("viewBox", $"{Number(minX)} {Number(minY)} {Number(maxX - minX)} {Number(maxY - minY)}");
            _xml.WriteAttributeString("width", Number(maxX - minX));
            _xml.WriteAttributeString("height", Number(maxY - minY));
            Element("rect", ("x", Number(minX)), ("y", Number(minY)), ("width", Number(maxX - minX)), ("height", Number(maxY - minY)), ("fill", Ground));
            WriteRings();
            WriteLinks();
            WriteRoutes();
            WriteMaps();
            WriteMarks();
            WriteBookmarks();
            WriteNames();
            _xml.WriteEndElement();
        }

        private (float MinX, float MinY, float MaxX, float MaxY) Bounds()
        {
            float minX = 0f, minY = 0f, maxX = 0f, maxY = 0f;
            bool any = false;
            void Reach(float x0, float y0, float x1, float y1)
            {
                (minX, minY, maxX, maxY) = any ? (MathF.Min(minX, x0), MathF.Min(minY, y0), MathF.Max(maxX, x1), MathF.Max(maxY, y1)) : (x0, y0, x1, y1);
                any = true;
            }
            for (int i = 0; i < _maps.Count; i++)
            {
                var (map, half, frames) = (_maps[i], _half[i], 3f * _frames[i]);
                Reach(map.X - half.X - frames - 4f, map.Y - half.Y - frames - 4f, map.X + half.X + frames + 4f, map.Y + half.Y + frames + 4f + 30f);
            }
            foreach (var ring in _graph.Rings) Reach(-ring.Radius - 4f, -ring.Radius - 16f, ring.Radius + 4f, ring.Radius + 4f);
            if (!any) (maxX, maxY) = (NodeWide, NodeTall);
            const float margin = 24f;
            return (MathF.Floor(minX - margin), MathF.Floor(minY - margin), MathF.Ceiling(maxX + margin), MathF.Ceiling(maxY + margin));
        }

        private void WriteRings()
        {
            if (_graph.Rings.Count == 0) return;
            Open("g", ("fill", "none"), ("stroke", LineColour), ("stroke-opacity", "0.14"));
            foreach (var ring in _graph.Rings) Element("circle", ("cx", "0"), ("cy", "0"), ("r", Number(ring.Radius)));
            _xml.WriteEndElement();
        }

        private void WriteLinks()
        {
            Open("g", ("id", "links"));
            foreach (var link in _graph.DrawLinks ? _graph.Links : [])
                Link(link.A, link.B, 1f, LineColour, link.Opacity, link.Dim, link.Dash, link.ArrowForth, link.ArrowBack);
            foreach (var change in _graph.DrawLinks ? _graph.Changes : [])
                Link(change.A, change.B, 2f, Colour(change.Colour), 1f, false, change.Dash, change.ArrowForth, change.ArrowBack);
            _xml.WriteEndElement();
        }

        private void Link(int idA, int idB, float width, string colour, float opacity, bool closed, ExportDash dash, bool forth, bool back)
        {
            if (!_nodeOf.TryGetValue(idA, out int a) || !_nodeOf.TryGetValue(idB, out int b) || Between(a, b, (0f, 0f), 3f, 3f) is not var (tail, head)) return;
            if (!forth && back) (tail, head) = (head, tail);
            Way(tail, head, width, colour, opacity, closed, dash, forth != back ? Arrow : 0f);
        }

        private void WriteRoutes()
        {
            Open("g", ("id", "routes"));
            var lanes = new Dictionary<(int, int), (int Count, int Taken)>();
            foreach (var route in _graph.Routes)
                for (int step = 0; step + 1 < route.Maps.Length; step++)
                {
                    var key = Both(route.Maps[step], route.Maps[step + 1]);
                    lanes[key] = (lanes.GetValueOrDefault(key).Count + 1, 0);
                }
            var drawn = new List<((float X, float Y) Tail, (float X, float Y) Head, string Colour, bool Dim, ExportDash Dash, float Width)>();
            foreach (var route in _graph.Routes)
            {
                string colour = Colour(route.Colour);
                for (int step = 0; step + 1 < route.Maps.Length; step++)
                {
                    int idA = route.Maps[step], idB = route.Maps[step + 1];
                    if (!_nodeOf.TryGetValue(idA, out int a) || !_nodeOf.TryGetValue(idB, out int b)) continue;
                    var key = Both(idA, idB);
                    var (sharing, taken) = lanes[key];
                    lanes[key] = (sharing, taken + 1);
                    var (first, last) = idA < idB ? (a, b) : (b, a);
                    var side = sharing > 1 ? Aside(first, last, (taken - (sharing - 1) * 0.5f) * Lane) : (0f, 0f);
                    if (Between(a, b, side, 3f * _frames[a] + 1f, 3f * _frames[b] + 1f) is not var (tail, head)) continue;
                    drawn.Add((tail, head, colour, step < route.Dims.Length && route.Dims[step], step < route.Dashes.Length ? route.Dashes[step] : ExportDash.Solid, RouteWide));
                }
            }
            foreach (var line in _graph.Lines)
            {
                if (!_nodeOf.TryGetValue(line.From, out int a) || !_nodeOf.TryGetValue(line.To, out int b)) continue;
                if (Between(a, b, line.Beside ? Aside(a, b, Lane) : (0f, 0f), 1f, 1f) is not var (tail, head)) continue;
                var from = line.Both ? ((tail.X + head.X) * 0.5f, (tail.Y + head.Y) * 0.5f) : tail;
                drawn.Add((from, head, Colour(line.Colour), line.Dim, line.Dash, line.Width));
                if (line.Both) drawn.Add((from, tail, Colour(line.Colour), line.Dim, line.Dash, line.Width));
            }
            foreach (var (tail, head, _, _, _, width) in drawn)
                if (width >= RouteWide) Line(tail, head, width + 2f, Ground, 1f, ExportDash.Solid, 0f);
            foreach (var (tail, head, colour, dim, dash, width) in drawn) Way(tail, head, width, colour, 1f, dim, dash, Arrow);
            _xml.WriteEndElement();

            static (int, int) Both(int a, int b) => a < b ? (a, b) : (b, a);
        }

        private void WriteMaps()
        {
            Open("g", ("id", "maps"));
            for (int i = 0; i < _maps.Count; i++)
            {
                var map = _maps[i];
                _xml.WriteStartElement("g");
                if (map.Faint) _xml.WriteAttributeString("opacity", "0.3");
                _xml.WriteElementString("title", Clean(Words.Numbered(map.Id, map.Name)));
                Box(i, 0f, ("fill", Colour(map.Colour)));
                if (_pictures[i] is { } picture)
                {
                    OpenBox("image", i, Frame);
                    _xml.WriteAttributeString("preserveAspectRatio", "none");
                    _xml.WriteAttributeString("xlink", "href", XLink, "data:image/png;base64," + Convert.ToBase64String(PngWriter.Encode(picture.Pixels, picture.Width, picture.Height)));
                    _xml.WriteEndElement();
                }
                else Box(i, Frame, ("fill", EmptyColour));
                _xml.WriteEndElement();
            }
            _xml.WriteEndElement();
        }

        private void WriteMarks()
        {
            Open("g", ("id", "marks"), ("fill", "none"), ("stroke-width", "2"));
            foreach (var (node, before, colour) in _marks) Box(node, -3f - before * 3f, ("stroke", Colour(colour)));
            _xml.WriteEndElement();
        }

        private void WriteBookmarks()
        {
            Open("g", ("id", "bookmarks"), ("fill", BookmarkColour));
            for (int i = 0; i < _maps.Count; i++)
            {
                if (!_maps[i].Bookmark) continue;
                float right = _maps[i].X + _half[i].X, left = right - BookmarkWide, bottom = _maps[i].Y - _half[i].Y - 3f * _frames[i] - 2f, top = bottom - BookmarkTall;
                Element("polygon", ("points", $"{Number(left)},{Number(top)} {Number(right)},{Number(top)} {Number(right)},{Number(bottom)} " +
                                              $"{Number((left + right) * 0.5f)},{Number(bottom - BookmarkWide * 0.5f)} {Number(left)},{Number(bottom)}"));
            }
            _xml.WriteEndElement();
        }

        private void WriteNames()
        {
            Open("g", ("id", "names"), ("font-family", "sans-serif"), ("font-size", "11"), ("text-anchor", "middle"), ("fill", NameColour),
                 ("stroke", Ground), ("stroke-width", "3"), ("stroke-linejoin", "round"), ("paint-order", "stroke"));
            for (int i = 0; i < _maps.Count; i++)
            {
                float y = _maps[i].Y + _half[i].Y + 3f * _frames[i] + 12f;
                foreach (string line in Wrap(Clean(_maps[i].Caption)))
                {
                    Text(Number(_maps[i].X), y, line, _maps[i].Faint);
                    y += 12f;
                }
            }
            foreach (var ring in _graph.Rings) Text("0", -ring.Radius + 4f, ring.Distance.ToString(CultureInfo.InvariantCulture));
            _xml.WriteEndElement();
        }

        private (float X, float Y) Aside(int first, int last, float offset)
        {
            float alongX = _maps[last].X - _maps[first].X, alongY = _maps[last].Y - _maps[first].Y, along = MathF.Sqrt(alongX * alongX + alongY * alongY);
            return along > 1f ? (-alongY / along * offset, alongX / along * offset) : (0f, 0f);
        }

        private ((float X, float Y) Tail, (float X, float Y) Head)? Between(int a, int b, (float X, float Y) side, float growA, float growB)
        {
            float fromX = _maps[a].X, fromY = _maps[a].Y, toX = _maps[b].X, toY = _maps[b].Y;
            var tail = Leave(a, fromX + side.X, fromY + side.Y, toX + side.X, toY + side.Y, growA);
            var head = Leave(b, toX + side.X, toY + side.Y, fromX + side.X, fromY + side.Y, growB);
            return (head.X - tail.X) * (toX - fromX) + (head.Y - tail.Y) * (toY - fromY) <= 0f ? null : (tail, head);
        }

        private (float X, float Y) Leave(int node, float fromX, float fromY, float toX, float toY, float grow)
        {
            float dx = toX - fromX, dy = toY - fromY;
            float reachX = MathF.Abs(dx) > 1e-4f ? (_half[node].X + grow) / MathF.Abs(dx) : float.MaxValue;
            float reachY = MathF.Abs(dy) > 1e-4f ? (_half[node].Y + grow) / MathF.Abs(dy) : float.MaxValue;
            float t = MathF.Min(1f, MathF.Min(reachX, reachY));
            return (fromX + dx * t, fromY + dy * t);
        }

        private void Way((float X, float Y) from, (float X, float Y) to, float width, string colour, float opacity, bool closed, ExportDash dash, float arrow) =>
            Line(from, to, width, closed ? ClosedColour : colour, closed ? opacity * ClosedOpacity : opacity, dash, arrow);

        private void Line((float X, float Y) from, (float X, float Y) to, float width, string colour, float opacity, ExportDash dash, float arrow)
        {
            float length = MathF.Sqrt((to.X - from.X) * (to.X - from.X) + (to.Y - from.Y) * (to.Y - from.Y));
            if (length < 1f) return;
            float ux = (to.X - from.X) / length, uy = (to.Y - from.Y) / length;
            bool head = arrow > 0f && length >= arrow * 1.5f;
            float endX = head ? to.X - ux * arrow : to.X, endY = head ? to.Y - uy * arrow : to.Y;
            if (dash == ExportDash.Wavy) Open("polyline", ("points", Wave(from.X, from.Y, endX, endY, ux, uy, width)), ("fill", "none"));
            else Open("line", ("x1", Number(from.X)), ("y1", Number(from.Y)), ("x2", Number(endX + ux * (head ? 0.5f : 0f))), ("y2", Number(endY + uy * (head ? 0.5f : 0f))));
            _xml.WriteAttributeString("stroke", colour);
            _xml.WriteAttributeString("stroke-width", Number(width));
            if (opacity < 1f) _xml.WriteAttributeString("stroke-opacity", Number(opacity));
            if (dash is ExportDash.Dashed or ExportDash.Dotted) _xml.WriteAttributeString("stroke-dasharray", dash == ExportDash.Dotted ? "2 3" : "6 4");
            _xml.WriteEndElement();
            if (!head) return;
            float sx = -uy * arrow * 0.45f, sy = ux * arrow * 0.45f;
            Open("polygon", ("points", $"{Number(to.X)},{Number(to.Y)} {Number(endX + sx)},{Number(endY + sy)} {Number(endX - sx)},{Number(endY - sy)}"), ("fill", colour));
            if (opacity < 1f) _xml.WriteAttributeString("fill-opacity", Number(opacity));
            _xml.WriteEndElement();
        }

        private static string Wave(float x0, float y0, float x1, float y1, float ux, float uy, float width)
        {
            float height = 1.5f + width * 0.5f, wave = 8f + width * 2f, step = wave / 8f;
            float reach = MathF.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            var points = new StringBuilder();
            for (float t = 0f; ; t += step)
            {
                float at = MathF.Min(t, reach), off = height * MathF.Sin(at / wave * MathF.Tau);
                points.Append(Number(x0 + ux * at - uy * off)).Append(',').Append(Number(y0 + uy * at + ux * off)).Append(' ');
                if (at >= reach) break;
            }
            return points.ToString().TrimEnd();
        }

        private void Text(string x, float y, string text, bool faint = false)
        {
            Open("text", ("x", x), ("y", Number(y)));
            if (faint) _xml.WriteAttributeString("opacity", "0.35");
            _xml.WriteString(text);
            _xml.WriteEndElement();
        }

        private void Box(int node, float inset, (string Name, string Value) fact)
        {
            OpenBox("rect", node, inset);
            _xml.WriteAttributeString(fact.Name, fact.Value);
            _xml.WriteEndElement();
        }

        private void OpenBox(string name, int node, float inset)
        {
            var (map, half) = (_maps[node], _half[node]);
            Open(name, ("x", Number(map.X - half.X + inset)), ("y", Number(map.Y - half.Y + inset)),
                 ("width", Number(half.X * 2f - inset * 2f)), ("height", Number(half.Y * 2f - inset * 2f)));
        }

        private void Element(string name, params ReadOnlySpan<(string Name, string Value)> facts)
        {
            Open(name, facts);
            _xml.WriteEndElement();
        }

        private void Open(string name, params ReadOnlySpan<(string Name, string Value)> facts)
        {
            _xml.WriteStartElement(name);
            foreach (var (fact, value) in facts) _xml.WriteAttributeString(fact, value);
        }
    }

    private static List<string> Wrap(string text)
    {
        int fits = GameText.Fits(text, NameLimit);
        if (fits == text.Length) return text.Length == 0 ? [] : [text];
        var (first, rest) = Words.Broken(text, fits);
        if (GameText.Fits(rest, NameLimit) < rest.Length) rest = rest[..GameText.Fits(rest, NameLimit - 3)].TrimEnd(Words.Blanks) + "...";
        return rest.Length == 0 ? [first] : [first, rest];
    }
}
