using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private const int ManyLinks = 40;
    private const float ClosedAlpha = 0.8f;
    private static readonly uint ClosedRed = Hex(0xE5484D);

    private ExportDash?[] _looks = [];

    private bool? WantedTwoWay => work.Settings.ExplorerLinks switch
    {
        "all" => null,
        var kind => kind == "two-way",
    };

    private bool IsLinkShown(in MapPair pair, bool? twoWay) => pair.Any && _shown[pair.A] && _shown[pair.B] && (twoWay == null || pair.TwoWay == twoWay);

    private void DrawLinks(MapGraph graph, ImDrawListPtr dl)
    {
        bool? twoWay = WantedTwoWay;
        int selected = _selectedNode;
        float strength = Math.Clamp(0.3f + (_view.NodeWide - 5f) / 60f * 0.12f, 0.3f, 0.42f), arrow = _view.NodeWide >= 14f ? _view.Arrow : 0f;
        for (int p = 0; p < _links.Pairs.Length; p++)
        {
            ref readonly var pair = ref _links.Pairs[p];
            int a = pair.A, b = pair.B;
            if (!IsLinkShown(pair, twoWay) || Beyond(a, b) || a == _hover || b == _hover || a == selected || b == selected) continue;
            if (_view.Far && (graph.Degree(a) > ManyLinks || graph.Degree(b) > ManyLinks)) continue;
            if (Between(a, b, least: 9f) is not var (tail, head)) continue;
            var (dash, dim, forth, back) = Look(p);
            uint color = Faded(dim ? ClosedRed : Line, strength * _linkStrength[p] * (_faint[a] || _faint[b] ? 0.3f : 1f) * (dim ? ClosedAlpha : 1f));
            Link(dl, forth ? tail : head, forth ? head : tail, 1f, color, forth != back ? arrow : 0f, dash);
        }
        if (selected >= 0 && _shown[selected]) DrawLinksOf(dl, selected, Faded(Lit, 0.55f), twoWay);
        if (_hover >= 0 && _hover != selected) DrawLinksOf(dl, _hover, Faded(Lit, 0.9f), twoWay);
    }

    private void DrawLinksOf(ImDrawListPtr dl, int node, uint color, bool? twoWay)
    {
        foreach (int p in _links.PairsOf(node))
        {
            ref readonly var pair = ref _links.Pairs[p];
            if (!IsLinkShown(pair, twoWay) || Between(node, pair.Other(node)) is not var (near, far)) continue;
            var (dash, dim, forth, back) = Look(p);
            bool leaves = node == pair.A ? forth : back;
            Link(dl, leaves ? near : far, leaves ? far : near, 1.5f, dim ? Closed(color) : color, forth == back ? 0f : MathF.Max(_view.Arrow, 7f), dash);
        }
    }

    private (Vector2 Tail, Vector2 Head)? Between(int a, int b, Vector2 side = default, float least = 0f)
    {
        Vector2 from = At(a), to = At(b);
        if ((to - from).LengthSquared() < least) return null;
        Vector2 tail = Leave(a, from + side, to + side), head = Leave(b, to + side, from + side);
        return Vector2.Dot(head - tail, to - from) <= 0f ? null : (tail, head);
    }

    private Vector2 Leave(int node, Vector2 inside, Vector2 toward)
    {
        Vector2 along = toward - inside;
        float length = along.Length(), reach = 0f;
        if (length < 1e-3f) return inside;
        along /= length;
        if (_view.Pictures)
        {
            var grow = new Vector2(Framed(node) + (Pointed(node) ? 2f : 0f));
            var (min, max) = _drawn[node] ? (_drawnMin[node], _drawnMax[node]) : (Snap(At(node) - _view.Box) - _view.Edge, Snap(At(node) + _view.Box) + _view.Edge);
            (min, max) = (min - grow, max + grow);
            float x = along.X > 0f ? (max.X - inside.X) / along.X : along.X < 0f ? (min.X - inside.X) / along.X : float.MaxValue;
            float y = along.Y > 0f ? (max.Y - inside.Y) / along.Y : along.Y < 0f ? (min.Y - inside.Y) / along.Y : float.MaxValue;
            reach = MathF.Min(x, y);
        }
        else
        {
            float radius = _view.Dot + Framed(node) + (Pointed(node) ? 2.5f : 0f) - 0.75f;
            Vector2 off = inside - At(node);
            float b = Vector2.Dot(off, along), room = b * b - (off.LengthSquared() - radius * radius);
            if (room > 0f) reach = MathF.Sqrt(room) - b;
        }
        return inside + along * Math.Clamp(reach, 0f, length);
    }

    private static uint Closed(uint color) => Faded(ClosedRed, (color >> 24) / 255f * ClosedAlpha);

    private void MakeLooks(MapGraph graph)
    {
        _looks = new ExportDash?[_links.Pairs.Length * 2];
        for (int p = 0; p < _links.Pairs.Length; p++)
        {
            _looks[2 * p] = LookOf(_links.Pairs[p].Forth);
            _looks[2 * p + 1] = LookOf(_links.Pairs[p].Back);
        }

        ExportDash? LookOf(MapWay way)
        {
            ExportDash? best = null;
            foreach (var teleport in way.Any ? way.Teleports : [])
                if (DashOf(graph, teleport) is var dash && Rank(dash) < Rank(best)) best = dash;
            return best;
        }
    }

    private const int LastOpen = (int)ExportDash.Dotted, NoWay = int.MaxValue;

    private int Rank(ExportDash? dash) => dash switch { null => NoWay, ExportDash.Dashed when _linksOpen != null => (int)ExportDash.Wavy + 1, _ => (int)dash };

    private (ExportDash Dash, bool Dim, bool Forth, bool Back) Look(int p)
    {
        int forth = Rank(_looks[2 * p]), back = Rank(_looks[2 * p + 1]);
        bool Drawn(int way, int other) => way != NoWay && (_linksOpen == null || way <= Math.Max(other, LastOpen));
        var (dash, dim) = Looked(forth <= back ? _looks[2 * p] : _looks[2 * p + 1]);
        return (dash, dim, Drawn(forth, back), Drawn(back, forth));
    }

    private int PairOf(int from, int to)
    {
        foreach (int p in _links.PairsOf(from))
            if (_links.Pairs[p].Other(from) == to) return p;
        return -1;
    }

    private (ExportDash Dash, bool Dim) StepLook(int from, int to) =>
        PairOf(from, to) is >= 0 and int p ? Looked(_looks[2 * p + (from == _links.Pairs[p].A ? 0 : 1)]) : (ExportDash.Solid, false);

    private (ExportDash Dash, bool Dim) Looked(ExportDash? dash) => (dash ?? ExportDash.Solid, _linksOpen != null && dash == ExportDash.Dashed);

    private static void Link(ImDrawListPtr dl, Vector2 from, Vector2 to, float thickness, uint color, float arrow, ExportDash dash = ExportDash.Solid)
    {
        Vector2 along = to - from;
        float distance = along.Length();
        if (distance < 1f) return;
        int head = arrow > 0f && distance >= arrow * 1.5f ? (int)MathF.Round(arrow) : 0;
        bool across = MathF.Abs(along.Y) <= 1f, down = !across && MathF.Abs(along.X) <= 1f;
        var (on, period) = dash == ExportDash.Dotted ? (2f, 5f) : (6f, 10f);
        var (clipMin, clipMax) = dash == ExportDash.Solid ? (Vector2.Zero, Vector2.Zero) : (ImGui.GetClipRectMin(dl), ImGui.GetClipRectMax(dl));
        if (!across && !down)
        {
            along /= distance;
            (from, to) = (from - along, to + along);
            var half = new Vector2(0.5f);
            Vector2 back = to - along * arrow, end = head == 0 ? to : back + along;
            if (dash == ExportDash.Solid) dl.AddLine(from - half, end - half, color, thickness);
            else if (dash == ExportDash.Wavy) Wave(dl, from - half, end - half, color, thickness, clipMin, clipMax);
            else
            {
                float length = Vector2.Distance(from, end);
                var (t0, t1) = Inside(from, along, length, clipMin, clipMax, thickness);
                for (float t = MathF.Floor(t0 / period) * period; t < t1; t += period)
                    dl.AddLine(from + along * MathF.Max(t, 0f) - half, from + along * MathF.Min(t + on, length) - half, color, thickness);
            }
            if (head != 0)
            {
                Vector2 side = new Vector2(-along.Y, along.X) * (arrow * 0.45f);
                dl.AddTriangleFilled(to, back + side, back - side, color);
            }
            return;
        }
        int thick = 2 * (int)MathF.Floor(thickness * 0.5f) + 1;
        float sideways = across ? (from.Y + to.Y) * 0.5f : (from.X + to.X) * 0.5f;
        float first = Whole(sideways - thick * 0.5f), middle = first + (thick - 1) / 2;
        float tail = Whole(across ? from.X : from.Y), tip = Whole(across ? to.X : to.Y);
        int way = (across ? along.X : along.Y) > 0f ? 1 : -1;
        float stop = tip - way * head;
        void Fill(float a0, float a1, float s0, float s1)
        {
            if (across) dl.AddRectFilled(new Vector2(a0, s0), new Vector2(a1, s1), color);
            else dl.AddRectFilled(new Vector2(s0, a0), new Vector2(s1, a1), color);
        }
        if (dash == ExportDash.Solid) Fill(MathF.Min(tail, stop), MathF.Max(tail, stop), first, first + thick);
        else if (dash == ExportDash.Wavy)
            Wave(dl, across ? new Vector2(tail, middle) : new Vector2(middle, tail), across ? new Vector2(stop, middle) : new Vector2(middle, stop),
                 color, thickness, clipMin, clipMax);
        else
        {
            float reach = MathF.Abs(stop - tail), low = across ? clipMin.X : clipMin.Y, high = across ? clipMax.X : clipMax.Y;
            float near = way > 0 ? low - tail : tail - high, far = way > 0 ? high - tail : tail - low;
            for (float d = MathF.Max(0f, MathF.Floor(near / period) * period); d < MathF.Min(reach, far); d += period)
            {
                float end = MathF.Min(d + on, reach);
                Fill(way > 0 ? tail + d : tail - end, way > 0 ? tail + end : tail - d, first, first + thick);
            }
        }
        for (int step = 0; step < head; step++)
        {
            float at = way > 0 ? tip - 1 - step : tip + step, wide = step / 2;
            Fill(at, at + 1, middle - wide, middle + wide + 1);
        }
    }

    private static (float From, float To) Inside(Vector2 tail, Vector2 along, float length, Vector2 clipMin, Vector2 clipMax, float margin)
    {
        float t0 = 0f, t1 = length;
        for (int axis = 0; axis < 2 && t0 < t1; axis++)
        {
            float start = axis == 0 ? tail.X : tail.Y, step = axis == 0 ? along.X : along.Y;
            float low = (axis == 0 ? clipMin.X : clipMin.Y) - margin, high = (axis == 0 ? clipMax.X : clipMax.Y) + margin;
            if (MathF.Abs(step) < 1e-6f)
            {
                if (start < low || start > high) t1 = t0;
                continue;
            }
            float a = (low - start) / step, b = (high - start) / step;
            (t0, t1) = (MathF.Max(t0, MathF.Min(a, b)), MathF.Min(t1, MathF.Max(a, b)));
        }
        return (t0, t1);
    }

    private static void Wave(ImDrawListPtr dl, Vector2 from, Vector2 to, uint color, float thickness, Vector2 clipMin, Vector2 clipMax)
    {
        Vector2 along = to - from;
        float length = along.Length();
        if (length < 1f) return;
        along /= length;
        var side = new Vector2(-along.Y, along.X);
        float height = 1.5f + thickness * 0.5f, wave = 8f + thickness * 2f, step = wave / 8f;
        var (t0, t1) = Inside(from, along, length, clipMin, clipMax, height + thickness);
        if (t0 >= t1) return;
        dl.PathClear();
        for (float t = MathF.Max(0f, MathF.Floor(t0 / step) * step); ; t += step)
        {
            float at = MathF.Min(t, t1);
            dl.PathLineTo(from + along * at + side * (height * MathF.Sin(at / wave * MathF.Tau)));
            if (at >= t1) break;
        }
        dl.PathStroke(color, thickness);
    }
}
