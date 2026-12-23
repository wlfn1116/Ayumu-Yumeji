using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private readonly GraphicPicker _graphics = new();
    private readonly CurveEditor _curves = new();

    private const int MostPanels = 6, MostLines = 12, MostColumns = 8;
    private Vector2 _pageAt;
    private float _pageWidth, _pageHeight, _gap, _lineGap;
    private readonly float[] _panelAt = new float[MostPanels], _panelWidth = new float[MostPanels];
    private int _panel;
    private readonly float[] _columnAt = new float[MostColumns], _columnWidth = new float[MostColumns];
    private readonly float[] _lineAt = new float[MostLines], _lineHeight = new float[MostLines];
    private readonly bool[] _lineFits = new bool[MostLines];
    private readonly float[,] _needed = new float[MostPanels, MostLines], _needs = new float[MostPanels, MostLines];
    private readonly float[] _panelNeeded = new float[MostPanels], _panelNeeds = new float[MostPanels];
    private readonly int[] _panelGapsNeeded = new int[MostPanels], _panelGaps = new int[MostPanels];
    private readonly int[] _panelShapes = new int[MostPanels];
    private (string Page, int Panels, float Font) _measured;
    private string _page = "";
    private int _boxLine = -1;
    private readonly List<int>[] _itemsOfKind = [.. Enumerable.Range(0, 16).Select(_ => new List<int>())];
    private int _itemsVersion;

    private void BeginPage(float least, params ReadOnlySpan<float> panels)
    {
        var style = ImGui.GetStyle();
        _gap = MathF.Round(Em(0.45f));
        _pageAt = ImGui.GetCursorPos();
        Vector2 room = ImGui.GetContentRegionAvail();
        var measured = (_page, panels.Length, ImGui.GetFontSize());
        if (measured != _measured)
        {
            _measured = measured;
            Array.Clear(_needed);
            Array.Clear(_panelNeeded);
            Array.Clear(_panelGapsNeeded);
        }
        (float needed, _lineGap) = Lines(panels.Length, room.Y);
        _pageHeight = MathF.Max(MathF.Floor(room.Y), MathF.Ceiling(needed));
        if (_pageHeight > room.Y && ImGui.GetScrollMaxY() <= 0f) room.X -= style.ScrollbarSize;
        _pageWidth = MathF.Max(MathF.Floor(room.X), MathF.Floor(Em(least)));
        Share(panels, _pageWidth, _panelAt, _panelWidth);
        Array.Clear(_needs);
        Array.Clear(_panelNeeds);
        Array.Clear(_panelGaps);
        _panel = -1;
    }

    private (float Needed, float Gap) Lines(int panels, float room)
    {
        float gap = _gap, needed = 0f;
        for (int i = 0; i < panels; i++)
            if (_panelGapsNeeded[i] > 0 && _panelNeeded[i] + _gap * _panelGapsNeeded[i] > room)
                gap = MathF.Min(gap, MathF.Floor((room - _panelNeeded[i]) / _panelGapsNeeded[i]));
        if (gap < MathF.Floor(_gap / 2f)) gap = _gap;
        for (int i = 0; i < panels; i++) needed = MathF.Max(needed, _panelNeeded[i] + gap * _panelGapsNeeded[i]);
        return (needed, gap);
    }

    private void Share(ReadOnlySpan<float> weights, float length, float[] at, float[] sizes)
    {
        float sum = 0f, shared = length - _gap * (weights.Length - 1), from = 0f;
        foreach (float weight in weights) sum += weight;
        for (int i = 0; i < weights.Length; i++)
        {
            float size = i == weights.Length - 1 ? length - from : MathF.Floor(shared * weights[i] / sum);
            (at[i], sizes[i]) = (from, size);
            from += size + _gap;
        }
    }

    private void Panel(ReadOnlySpan<float> columns, ReadOnlySpan<float> lines, float flexLeast = 7f)
    {
        _panel++;
        Share(columns, _panelWidth[_panel], _columnAt, _columnWidth);
        var shape = new HashCode();
        foreach (float line in lines) shape.Add(line <= 0f);
        if (_panelShapes[_panel] != shape.ToHashCode())
        {
            _panelShapes[_panel] = shape.ToHashCode();
            for (int i = 0; i < MostLines; i++) _needed[_panel, i] = 0f;
        }
        float flex = MathF.Floor(Em(flexLeast)), taken = _lineGap * (lines.Length - 1), weights = 0f;
        float Least(int line) => MathF.Max(flex, _needed[_panel, line]);
        for (int i = 0; i < lines.Length; i++)
        {
            _lineFits[i] = lines[i] <= 0f;
            if (_lineFits[i]) taken += _lineHeight[i] = _needed[_panel, i] > 0f ? _needed[_panel, i] : MathF.Floor(Em(5f));
            else weights += lines[i];
        }
        float left = MathF.Max(0f, _pageHeight - taken), from = 0f, stretched = 0f;
        Span<bool> held = stackalloc bool[lines.Length];
        for (bool again = true; again;)
        {
            again = false;
            for (int i = 0; i < lines.Length; i++)
            {
                if (_lineFits[i] || held[i] || MathF.Floor(left * lines[i] / weights) >= Least(i)) continue;
                (held[i], again) = (true, true);
                left -= Least(i);
                weights -= lines[i];
            }
        }
        float flexible = 0f;
        int last = -1, gaps = lines.Length - 1;
        for (int i = 0; i < lines.Length; i++)
            if (!_lineFits[i] && !held[i]) last = i;
        for (int i = 0; i < lines.Length; i++)
        {
            if (!_lineFits[i])
            {
                flexible += Least(i);
                if (Least(i) <= 0f) gaps--;
                _lineHeight[i] = held[i] ? Least(i) : i == last ? left - stretched : MathF.Floor(left * lines[i] / weights);
                if (!held[i]) stretched += _lineHeight[i];
            }
            _lineAt[i] = from;
            from += _lineHeight[i] + _lineGap;
        }
        _panelNeeds[_panel] = taken - _lineGap * (lines.Length - 1) + flexible;
        _panelGaps[_panel] = Math.Max(0, gaps);
    }

    private void Box(string title, int column, int line, int columns = 1, int lines = 1)
    {
        float x = _panelAt[_panel] + _columnAt[column], y = _lineAt[line];
        float width = _columnAt[column + columns - 1] + _columnWidth[column + columns - 1] - _columnAt[column];
        float height = _lineAt[line + lines - 1] + _lineHeight[line + lines - 1] - _lineAt[line];
        ImGui.SetCursorPos(_pageAt + new Vector2(x, y));
        _boxLine = lines == 1 ? line : -1;
        BeginCard(Id("##box_", title), width, title, height, set: true);
    }

    private void EndBox()
    {
        if (_boxLine >= 0)
        {
            var style = ImGui.GetStyle();
            float foot = ImGui.GetCursorPosY(), content = foot - style.ItemSpacing.Y + style.WindowPadding.Y;
            float tall = foot > style.WindowPadding.Y + 0.5f ? MathF.Ceiling(content) : _needed[_panel, _boxLine];
            if (!_lineFits[_boxLine]) tall = MathF.Max(_needed[_panel, _boxLine], content > _lineHeight[_boxLine] + 1f ? tall : 0f);
            _needs[_panel, _boxLine] = MathF.Max(_needs[_panel, _boxLine], tall);
        }
        EndCard();
    }

    private void EndPage()
    {
        Array.Copy(_needs, _needed, _needs.Length);
        _panelNeeds.CopyTo(_panelNeeded, 0);
        _panelGaps.CopyTo(_panelGapsNeeded, 0);
        ImGui.SetCursorPos(_pageAt + new Vector2(0f, _pageHeight));
        ImGui.Dummy(Vector2.Zero);
    }

    private void UsesBox(Game game, int column, int line, int columns = 1)
    {
        if (_lineHeight[line] < Em(4.5f)) return;
        Box("Used in", column, line, columns);
        DrawUses(game, _picked.GetValueOrDefault(_section.Key));
        EndBox();
    }

    private void DrawNamed(Game game, StructDef def, ChunkList record)
    {
        BeginPage(30f, 1f);
        Panel([1f], [0f, 1f], 6f);
        Box("Name", 0, 0);
        _form.On(def, record).TextBox("name");
        EndBox();
        UsesBox(game, 0, 1);
        EndPage();
    }

    private static float Inner => ImGui.GetContentRegionAvail().X;

    private static float Rest(float least, int linesAfter = 0) =>
        MathF.Max(least, ImGui.GetContentRegionAvail().Y - ImGui.GetFrameHeightWithSpacing() * linesAfter);

    private static float RowHeight => ImGui.GetFrameHeight() + ImGui.GetStyle().CellPadding.Y * 2f;

    private static float BeforeUnit(string unit) => -(TextWidth(unit) + InnerGap);

    private static void Unit(string unit)
    {
        ImGui.SameLine(0, InnerGap);
        ColoredText(Gray, unit);
    }

    private static void UnitNumber(Bound of, string key, int least, int most, string unit)
    {
        of.Number(key, least, most, BeforeUnit(unit));
        Unit(unit);
    }

    private static void SkipTo(float at)
    {
        ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(at);
    }

    private List<int> ItemsOfKind(Database db, int kind)
    {
        if (_itemsVersion != db.Version)
        {
            _itemsVersion = db.Version;
            foreach (var list in _itemsOfKind) list.Clear();
            foreach (var (id, item) in db.Table(DbSections.Items))
                if (item.Int(3) is >= 0 and var of && of < _itemsOfKind.Length) _itemsOfKind[of].Add(id);
        }
        return _itemsOfKind[Math.Clamp(kind, 0, _itemsOfKind.Length - 1)];
    }

    private bool PickItem(string id, Database db, ref int item, int kind)
    {
        ImGui.SetNextItemWidth(Fill);
        ImGui.BeginDisabled(work.ReadOnly);
        bool picked = NamePicker.Among(id, ref item, work.Records(DbSections.Items), ItemsOfKind(db, kind));
        ImGui.EndDisabled();
        return picked;
    }

    private bool AsksPicture(string key, string name, string? note = null)
    {
        bool asks = !work.ReadOnly && DoubleClicked();
        ImGui.BeginDisabled(work.ReadOnly);
        asks |= ImGui.Button(Id("Set...##", key));
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        NotedText(note, Gray, name.Length == 0 ? Words.None : name);
        return asks;
    }

    private void DrawCurves(Game game, StructDef def, ChunkList record, short[] curves, float height, int toLine = 2, int[]? now = null)
    {
        int levels = curves.Length / CurveEditor.Names.Length;
        if (levels == 0)
        {
            ImGui.BeginDisabled(work.ReadOnly);
            if (ImGui.Button("Create curves")) _form.SetShorts(def, record, "parameters", new short[Levels(levels) * CurveEditor.Names.Length]);
            ImGui.EndDisabled();
        }
        else if (_curves.Draw(ImGui.GetID("parameters"), curves, levels, game.Runtime, _form.Is2003, Inner, height, toLine, work.ReadOnly, now) is { } drawn)
            _form.SetShorts(def, record, "parameters", drawn);
    }

    private static bool PartLine(string id, int fields)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(ImGui.GetStyle().CellPadding.X, 0f));
        if (ImGui.BeginTable(id, fields, ImGuiTableFlags.SizingStretchSame)) return true;
        ImGui.PopStyleVar();
        return false;
    }

    private static void EndPartLine()
    {
        ImGui.EndTable();
        ImGui.PopStyleVar();
    }

    private static IEnumerable<int> InPartLines(int count, int across)
    {
        for (int first = 0; first < count; first += across)
        {
            ImGui.PushID(first);
            if (PartLine("##line", across))
            {
                for (int i = first; i < first + across && i < count; i++)
                {
                    ImGui.TableNextColumn();
                    yield return i;
                }
                EndPartLine();
            }
            ImGui.PopID();
        }
    }

    private static int[] Placed(int[] list, int place, int value)
    {
        if (value == 0) return [.. list[..place], .. list[(place + 1)..]];
        int[] to = place < list.Length ? [.. list] : [.. list, value];
        to[place] = value;
        return to;
    }

    private static void PartName(string name) => PartName(name, Gray);

    private static void PartName(string name, Vector4 color)
    {
        Vector2 at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(TextWidth(name), ImGui.GetTextLineHeight()));
        ImGui.GetWindowDrawList().AddText(at, ImGui.GetColorU32(color), name);
    }

    private static (float Scale, Vector2 Origin) Stage(Vector2 screen, Vector2 at, Vector2 size)
    {
        float scale = MathF.Min((size.X - 2f) / screen.X, (size.Y - 2f) / screen.Y);
        if (scale >= 1f) scale = MathF.Floor(scale);
        Vector2 origin = at + (size - screen * scale) * 0.5f;
        return (scale, new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y)));
    }

    private static (int X, int Y) Dragged(Vector2 to, Vector2 screen) =>
        (Math.Clamp((int)MathF.Round(to.X), 0, (int)screen.X), Math.Clamp((int)MathF.Round(to.Y), 0, (int)screen.Y));

    private void PictureField(Game game, Bound of, string title, string key, string folder, float height, bool keyed = false, int hue = 0)
    {
        uint field = ImGui.GetID(key);
        string name = of.Str(key);
        GameArt.PictureBox(Id("##", key), work.Previews.Get(game, folder, name, keyed, hue), new Vector2(ImGui.GetContentRegionAvail().X, height));
        if (AsksPicture(key, name)) _graphics.Ask(field, title, folder, name, 0, GraphicKind.Whole, keyed);
        if (_graphics.Took(field, out string picked, out _) && picked != name) of.Set(key, picked);
    }

    private void PartField(Game game, Bound of, string title, string key, string indexKey, GraphicKind kind, float height, string? folder = null, int speed = 0)
    {
        uint field = ImGui.GetID(key);
        string name = of.Str(key);
        folder ??= kind == GraphicKind.Face ? "FaceSet" : "CharSet";
        int index = of.Int(indexKey);
        Vector2 size = new(ImGui.GetContentRegionAvail().X, height);
        Vector2 at = GameArt.Box(Id("##", key), size);
        if (work.Previews.Get(game, folder, name) is { } sheet) GameArt.Fit(ImGui.GetWindowDrawList(), GameArt.Frame(sheet, kind, index, ImGui.GetTime(), speed), at, size);
        if (AsksPicture(key, name, kind == GraphicKind.Character ? work.Previews.CharSetNote(game, name) : null)) _graphics.Ask(field, title, folder, name, index, kind);
        if (!_graphics.Took(field, out string picked, out int place) || picked == name && place == index) return;
        of.Set(key, picked);
        of.Set(indexKey, place);
    }

    private void AnimationBox(Game game, Database db, string id, int animation, Vector2 size)
    {
        size = new Vector2(MathF.Min(size.X, ImGui.GetContentRegionAvail().X), size.Y);
        Vector2 at = GameArt.Box(id, size);
        if (!db.Table(DbSections.Animations).TryGetValue(animation, out var record)) return;
        var def = LcfSchema.Struct("Animation");
        bool large = _form.Int(def, record, "large") != 0;
        if (work.Previews.Get(game, large ? "Battle2" : "Battle", _form.Str(def, record, "animation_name"), keyed: true) is not { } sheet) return;
        var frames = _form.Records(def, record, "frames");
        if (frames.Count == 0) return;
        int shown = (int)(ImGui.GetTime() * 30.0) % (frames.Count + 15);
        if (shown >= frames.Count) return;
        var cells = _form.Records(LcfSchema.Struct("AnimationFrame"), frames.Values.ElementAt(shown), "cells");
        var dl = ImGui.GetWindowDrawList();
        float scale = MathF.Min(1f, size.Y / 192f);
        dl.PushClipRect(at + Vector2.One, at + size - Vector2.One, true);
        GameArt.AnimationFrame(dl, sheet, cells, large, at + size * 0.5f, scale);
        dl.PopClipRect();
    }
}
