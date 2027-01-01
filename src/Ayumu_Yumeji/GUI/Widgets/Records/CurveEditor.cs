using System.Numerics;
using System.Runtime.CompilerServices;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class CurveEditor
{
    public static readonly string[] Names = CommandText.Parameters;
    private static readonly string[] Growths = ["Fast", "Standard", "Slow"];

    private static readonly uint[] Colors =
        [Rgba(255, 85, 51), Rgba(238, 85, 255), Rgba(255, 204, 17), Rgba(17, 221, 51), Rgba(85, 119, 255), Rgba(17, 221, 255)];

    private static readonly uint Black = Rgba(0, 0, 0), White = Rgba(255, 255, 255);

    private readonly string[] _nowText = new string[Names.Length];
    private readonly int[] _nowValue = [.. Enumerable.Repeat(-1, Names.Length)];

    private short[] _values = [];
    private int _levels, _stat, _most, _last = -1;
    private uint _for;
    private bool _open, _is2003, _locked;
    private RuntimeLimits? _limits;
    private int _from = 1, _to = 100, _growth = 1;
    private readonly GridCursor _cursor = new();

    private static int Scale(ReadOnlySpan<short> values, int stat, bool is2003)
    {
        int most = RuntimeLimits.Official(RuntimeLimits.Curves[stat], is2003);
        foreach (short value in values) most = Math.Max(most, value);
        return most;
    }

    private static int Column(ReadOnlySpan<short> values, int x, int width, int height, int most) =>
        (int)MathF.Round(Math.Clamp((int)values[Math.Min(values.Length - 1, x * values.Length / width)], 0, most) / (float)most * height);

    private static void Graph(ImDrawListPtr dl, ReadOnlySpan<short> values, int most, Vector2 at, Vector2 size, uint color, string? now = null)
    {
        Vector2 min = Snap(at), max = Snap(at + size);
        dl.AddRectFilled(min, max, Black);
        int width = (int)(max.X - min.X) - 2, height = (int)(max.Y - min.Y) - 2, start = 0, high = -1;
        float floor = max.Y - 1f, left = min.X + 1f;
        for (int x = 0; values.Length > 0 && width > 0 && x <= width; x++)
        {
            int tall = x < width ? Column(values, x, width, height, most) : -1;
            if (tall == high) continue;
            if (high > 0) dl.AddRectFilled(new Vector2(left + start, floor - high), new Vector2(left + x, floor), color);
            (start, high) = (x, tall);
        }
        if (now != null) dl.AddText(Snap(min + new Vector2(Em(0.25f), Em(0.1f))), White, now);
        dl.AddOutline(min, max, GameArt.Edge);
    }

    public static void Graph(ImDrawListPtr dl, short[] values, short[] beside, int stat, bool is2003, Vector2 at, Vector2 size) =>
        Graph(dl, values, Math.Max(Scale(values, stat, is2003), Scale(beside, stat, is2003)), at, size, Colors[stat]);

    public short[]? Draw(uint record, short[] values, int levels, RuntimeLimits limits, bool is2003, float width, float height, int toLine = 2,
                         bool locked = false, int[]? now = null)
    {
        _locked = locked;
        var style = ImGui.GetStyle();
        int lines = (Names.Length + toLine - 1) / toLine;
        float gap = style.ItemSpacing.X, each = MathF.Floor((width - gap * (toLine - 1)) / toLine);
        float strip = ImGui.GetTextLineHeightWithSpacing(), line = MathF.Floor((height - style.ItemSpacing.Y * (lines - 1)) / lines) - strip;
        Vector2 size = new(each, MathF.Max(Em(toLine > 2 ? 2f : 3f), line));
        var dl = ImGui.GetWindowDrawList();
        for (int stat = 0; stat < Names.Length; stat++)
        {
            if (stat % toLine != 0) ImGui.SameLine(0, gap);
            ImGui.BeginGroup();
            Vector2 top = ImGui.GetCursorScreenPos(), at = top + new Vector2(0f, strip);
            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton(Id("##curve", Names[stat]), size, ImGuiButtonFlags.EnableNav))
            {
                (_for, _open, _stat, _levels, _limits, _is2003, _last) = (record, true, stat, levels, limits, is2003, -1);
                _values = [.. values];
                (_from, _to) = (values[stat * levels], values[stat * levels + levels - 1]);
            }
            if (MouseOver()) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            var span = values.AsSpan(stat * levels, levels);
            if (now != null && _nowValue[stat] != now[stat]) (_nowValue[stat], _nowText[stat]) = (now[stat], "Now:" + now[stat]);
            Graph(dl, span, Scale(span, stat, is2003), at, size, Colors[stat], now != null ? _nowText[stat] : null);
            dl.AddOutline(top, at + size, GameArt.Edge);
            dl.AddText(Snap(top + new Vector2(Whole((size.X - TextWidth(Names[stat])) * 0.5f), Whole((strip - ImGui.GetTextLineHeight()) * 0.5f))),
                       ImGui.GetColorU32(ImGuiCol.Text), Names[stat]);
            ImGui.EndGroup();
        }
        return DrawDialog(record);
    }

    private short[]? DrawDialog(uint record)
    {
        if (_for != record) return null;
        OpenAsked("Parameter curves", ref _open);
        if (!BeginGrowing("Parameter curves", "parameter_curves", out var grown)) return null;
        DrawStatTabs();
        var span = _values.AsSpan(_stat * _levels, _levels);
        DrawGraph(span, new Vector2(MathF.Min(MathF.Max(Em(40f), _levels * 8f), DialogRoom.X), Em(16f)) + grown);
        GroupTitle("Generate curve");
        ImGui.BeginDisabled(_locked);
        DrawGenerator(span);
        ImGui.EndDisabled();

        ImGui.Spacing();
        ImGui.BeginDisabled(_locked);
        bool accepted = Theme.PrimaryButton("OK", DialogButton);
        ImGui.EndDisabled();
        if (accepted)
        {
            _for = 0;
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (CancelButton()) _for = 0;
        EndGrowing("parameter_curves", grown);
        ImGui.EndPopup();
        return accepted ? _values : null;
    }

    private void DrawStatTabs()
    {
        if (!ImGui.BeginTabBar("##parameters")) return;
        bool appearing = ImGui.IsWindowAppearing();
        for (int stat = 0; stat < Names.Length; stat++)
        {
            var flags = appearing && stat == _stat ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
            if (!ImGui.BeginTabItem(Names[stat], ref Unsafe.NullRef<bool>(), flags)) continue;
            if (_stat != stat && !appearing)
            {
                (_stat, _last) = (stat, -1);
                (_from, _to) = (_values[stat * _levels], _values[stat * _levels + _levels - 1]);
            }
            ImGui.EndTabItem();
        }
        ImGui.EndTabBar();
    }

    private void DrawGraph(Span<short> span, Vector2 size)
    {
        Vector2 at = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##graph", size, ImGuiButtonFlags.EnableNav);
        bool keys = _cursor.Update(_levels, 1, pages: true);
        if (_last < 0) _most = Scale(span, _stat, _is2003);
        int most = _most, under = -1;
        Vector2 mouse = ImGui.GetIO().MousePos - at;
        bool drawing = !_locked && MouseActive();
        if (MouseOver() || drawing) under = Math.Clamp((int)(mouse.X / size.X * _levels), 0, _levels - 1);
        if (drawing)
        {
            short value = (short)Math.Clamp((int)MathF.Round((1f - mouse.Y / size.Y) * most), 0, most);
            int start = _last < 0 ? under : _last;
            for (int level = Math.Min(start, under); level <= Math.Max(start, under); level++) span[level] = value;
            _last = under;
        }
        else _last = -1;
        var io = ImGui.GetIO();
        if (keys)
        {
            under = _cursor.X;
            int by = -_cursor.Step.Y - _cursor.Page * (most >= 1000 ? 100 : 10);
            if (by != 0 && !_locked && _cursor.Acts && !io.KeyCtrl && !io.KeyAlt) span[under] = (short)Math.Clamp(span[under] + by, 0, PlayerLimits.MostShort);
        }
        else if (under >= 0) _cursor.Place(under, 0);
        var dl = ImGui.GetWindowDrawList();
        Graph(dl, span, most, at, size, Colors[_stat]);
        if (keys)
        {
            float column = size.X / _levels;
            GridCursor.Draw(dl, new Vector2(MathF.Floor(at.X + under * column), at.Y), new Vector2(MathF.Floor(at.X + (under + 1) * column), at.Y + size.Y), inside: true);
        }
        ImGui.AlignTextToFramePadding();
        ColoredText(Gray, under >= 0 ? $"Level {under + 1}: {span[under]}" : "Draw on the graph with the mouse or the arrow keys.");
    }

    private void DrawGenerator(Span<short> span)
    {
        float inner = InnerGap;
        InlineLabel("Level 1", inner);
        var measure = RuntimeLimits.Curves[_stat];
        ImGui.SetNextItemWidth(NumberWidth);
        NumberInput("##from", ref _from, _limits?.Note(measure, _from));
        bool generate = EnterPressed();
        ImGui.SameLine();
        ImGui.TextUnformatted(Id("Level ", _levels.ToString()));
        ImGui.SameLine(0, inner);
        ImGui.SetNextItemWidth(NumberWidth);
        NumberInput("##to", ref _to, _limits?.Note(measure, _to));
        generate |= EnterPressed();
        (_from, _to) = (Math.Clamp(_from, 0, PlayerLimits.MostShort), Math.Clamp(_to, 0, PlayerLimits.MostShort));
        ImGui.SameLine();
        ImGui.TextUnformatted("Growth type");
        ImGui.SameLine(0, inner);
        ImGui.SetNextItemWidth(Em(8f));
        Dropdown("##growth", ref _growth, Growths);
        ImGui.SameLine();
        if (ImGui.Button("Generate") || generate && !_locked)
        {
            float bend = _growth == 0 ? 0.6f : _growth == 2 ? 1.7f : 1f;
            for (int level = 0; level < _levels; level++)
            {
                float along = _levels > 1 ? level / (float)(_levels - 1) : 0f;
                span[level] = (short)Math.Clamp((int)MathF.Round(_from + (_to - _from) * MathF.Pow(along, bend)), 0, PlayerLimits.MostShort);
            }
        }
    }
}
