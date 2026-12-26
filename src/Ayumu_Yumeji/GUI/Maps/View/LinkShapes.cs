using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal sealed class LinkShapes
{
    private const float LineWidth = 1.5f, LineCore = LineWidth * 0.5f - 0.5f, LineEdge = LineWidth * 0.5f + 0.5f;
    private const float MostWall = 2.5f, WallShare = 0.4f;
    private const int MostCorners = ushort.MaxValue, MostJoined = 8000;

    private readonly record struct Rim(Vector2 Solid, Vector2 Faded, int Opens = 0)
    {
        public readonly float Angle = MathF.Atan2(Solid.Y, Solid.X);
    }

    private readonly record struct Part(int Corner, int Triangle);

    private readonly List<ImDrawVert> _corners = [];
    private readonly List<ushort> _triangles = [];
    private readonly List<Part> _parts = [];
    private readonly List<Rim> _rims = [];
    private Vector2[] _solid = [], _faded = [];
    private float _hole, _fadedHole;

    public void Start(ImDrawListPtr dl, float radius)
    {
        _corners.Clear();
        _triangles.Clear();
        _parts.Clear();
        _parts.Add(default);
        dl.PathArcToFast(Vector2.Zero, radius, 0, 12);
        var circle = new Vector2[dl.Path.Size - 1];
        for (int i = 0; i < circle.Length; i++) circle[i] = dl.Path[i];
        dl.PathClear();
        float slant = 1f / MathF.Cos(MathF.PI / circle.Length), wall = MathF.Min(MostWall, radius * WallShare), solid = radius - slant * 0.5f;
        _solid = Array.ConvertAll(circle, corner => corner * (solid / radius));
        _faded = Array.ConvertAll(circle, corner => corner * ((radius + slant * 0.5f) / radius));
        (_hole, _fadedHole) = ((radius - slant * (wall - 0.5f)) / solid, (radius - slant * (wall + 0.5f)) / solid);
    }

    public void AddLine(Vector2 from, Vector2 to, Vector2 way, bool fromDot, bool toDot, uint color)
    {
        int first = NextShape(8);
        AddEnd(from, way, fromDot, 1f, color);
        AddEnd(to, -way, toDot, -1f, color);
        for (int side = first; side < first + 3; side++) AddQuad(side, side + 1, side + 5, side + 4);
    }

    private void AddEnd(Vector2 at, Vector2 way, bool dot, float turn, uint color)
    {
        AddCorner(at + Meeting(_faded, way, -LineEdge * turn, dot), Clear(color));
        AddCorner(at + Meeting(_solid, way, -LineCore * turn, dot), color);
        AddCorner(at + Meeting(_solid, way, LineCore * turn, dot), color);
        AddCorner(at + Meeting(_faded, way, LineEdge * turn, dot), Clear(color));
    }

    public void AddDot(Vector2 at, List<Vector2> ways, bool hollow, uint color)
    {
        FindRims(ways.Count <= MostJoined ? ways : []);
        int each = hollow ? 4 : 2, first = NextShape(_rims.Count * each), inside = 0, outside = 0;
        foreach (var rim in _rims)
        {
            outside = Math.Min(outside, inside += rim.Opens);
            AddCorner(at + rim.Solid, color);
            AddCorner(at + rim.Faded, Clear(color));
            if (!hollow) continue;
            AddCorner(at + rim.Solid * _hole, color);
            AddCorner(at + rim.Solid * _fadedHole, Clear(color));
        }
        for (int i = 0; i < _rims.Count; i++)
        {
            int next = (i + 1) % _rims.Count, a = first + i * each, b = first + next * each;
            if (hollow)
            {
                AddQuad(a, b, b + 2, a + 2);
                AddQuad(a + 2, b + 2, b + 3, a + 3);
            }
            else if (i > 1) AddTriangle(first, a - each, a);
            inside += _rims[i].Opens;
            if (inside == outside && Cross(_rims[i].Faded, _rims[next].Faded) > 0f) AddQuad(b, a, a + 1, b + 1);
        }
    }

    private void FindRims(List<Vector2> ways)
    {
        _rims.Clear();
        for (int i = 0; i < _solid.Length; i++)
        {
            Vector2 solid = _solid[i], faded = _faded[i];
            int met = ways.FindIndex(way => Vector2.Dot(way, faded) > 0f && MathF.Abs(Cross(way, faded)) < LineEdge);
            float aside = met < 0 ? 0f : Cross(ways[met], solid);
            if (met >= 0 && MathF.Abs(aside) <= LineCore) continue;
            _rims.Add(new Rim(solid, met < 0 ? faded : Meeting(_faded, ways[met], MathF.CopySign(LineEdge, aside))));
        }
        foreach (var way in ways)
        {
            _rims.Add(new Rim(Meeting(_solid, way, -LineCore), Meeting(_faded, way, -LineEdge), 1));
            _rims.Add(new Rim(Meeting(_solid, way, LineCore), Meeting(_faded, way, LineEdge), -1));
        }
        if (ways.Count > 0) _rims.Sort((a, b) => a.Angle.CompareTo(b.Angle));
    }

    private static Vector2 Meeting(Vector2[] circle, Vector2 way, float aside, bool dot = true)
    {
        Vector2 side = new Vector2(-way.Y, way.X) * aside;
        float nearest = dot ? float.MaxValue : 0f;
        for (int i = 0, last = circle.Length - 1; dot && i < circle.Length; last = i++)
        {
            Vector2 middle = (circle[last] + circle[i]) * 0.5f;
            float facing = Vector2.Dot(middle, way);
            if (facing > 0f) nearest = MathF.Min(nearest, (middle.LengthSquared() - Vector2.Dot(middle, side)) / facing);
        }
        return side + way * nearest;
    }

    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    private static uint Clear(uint color) => color & 0xFFFFFFu;

    private int NextShape(int corners)
    {
        if (_corners.Count - _parts[^1].Corner + corners > MostCorners) _parts.Add(new Part(_corners.Count, _triangles.Count));
        return _corners.Count - _parts[^1].Corner;
    }

    private void AddCorner(Vector2 at, uint color) => _corners.Add(new ImDrawVert { Pos = at, Col = color });

    private void AddTriangle(int a, int b, int c) => _triangles.AddRange([(ushort)a, (ushort)b, (ushort)c]);

    private void AddQuad(int a, int b, int c, int d) => _triangles.AddRange([(ushort)a, (ushort)b, (ushort)c, (ushort)c, (ushort)d, (ushort)a]);

    public unsafe void Draw(ImDrawListPtr dl, Vector2 topLeft)
    {
        Vector2 white = ImGui.GetFontTexUvWhitePixel();
        for (int i = 0; i < _parts.Count; i++)
        {
            var end = i + 1 < _parts.Count ? _parts[i + 1] : new Part(_corners.Count, _triangles.Count);
            var corners = CollectionsMarshal.AsSpan(_corners)[_parts[i].Corner..end.Corner];
            var triangles = CollectionsMarshal.AsSpan(_triangles)[_parts[i].Triangle..end.Triangle];
            if (triangles.Length == 0) continue;
            dl.PrimReserve(triangles.Length, corners.Length);
            ImDrawList* list = dl;
            var vertices = new Span<ImDrawVert>(list->VtxWritePtr, corners.Length);
            var indices = new Span<ushort>(list->IdxWritePtr, triangles.Length);
            for (int k = 0; k < corners.Length; k++) vertices[k] = new ImDrawVert { Pos = corners[k].Pos + topLeft, Uv = white, Col = corners[k].Col };
            for (int k = 0; k < triangles.Length; k++) indices[k] = (ushort)(list->VtxCurrentIdx + triangles[k]);
            list->VtxWritePtr += corners.Length;
            list->IdxWritePtr += triangles.Length;
            list->VtxCurrentIdx += (uint)corners.Length;
        }
    }
}
