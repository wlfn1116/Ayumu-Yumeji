using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal abstract class BoxedPage(Workspace workspace)
{
    protected readonly Workspace work = workspace;
    protected readonly RecordForm _form = new(workspace);
    protected readonly GraphicPicker _graphics = new();

    protected const int MostPanels = 6;
    private const int MostLines = 12, MostColumns = 8;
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
    protected string _page = "";
    private int _boxLine = -1;

    public virtual void ForgetGame() => _form.Bind(null);

    protected void BeginPage(float least, params ReadOnlySpan<float> panels)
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

    protected void Panel(ReadOnlySpan<float> columns, ReadOnlySpan<float> lines, float flexLeast = 7f)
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

    protected void Box(string title, int column, int line, int columns = 1, int lines = 1)
    {
        float x = _panelAt[_panel] + _columnAt[column], y = _lineAt[line];
        float width = _columnAt[column + columns - 1] + _columnWidth[column + columns - 1] - _columnAt[column];
        float height = _lineAt[line + lines - 1] + _lineHeight[line + lines - 1] - _lineAt[line];
        ImGui.SetCursorPos(_pageAt + new Vector2(x, y));
        _boxLine = lines == 1 ? line : -1;
        BeginCard(Id("##box_", title), width, title, height, set: true);
    }

    protected void EndBox()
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

    protected void EndPage()
    {
        if (!Flat(_needs).SequenceEqual(Flat(_needed)) || !_panelNeeds.AsSpan().SequenceEqual(_panelNeeded) || !_panelGaps.AsSpan().SequenceEqual(_panelGapsNeeded)) DrawAgain();
        Array.Copy(_needs, _needed, _needs.Length);
        _panelNeeds.CopyTo(_panelNeeded, 0);
        _panelGaps.CopyTo(_panelGapsNeeded, 0);
        ImGui.SetCursorPos(_pageAt + new Vector2(0f, _pageHeight));
        ImGui.Dummy(Vector2.Zero);
    }

    private static ReadOnlySpan<float> Flat(float[,] sizes) => MemoryMarshal.CreateReadOnlySpan(ref sizes[0, 0], sizes.Length);

    protected static float Inner => ImGui.GetContentRegionAvail().X;

    protected static float Rest(float least, int linesAfter = 0) =>
        MathF.Max(least, ImGui.GetContentRegionAvail().Y - ImGui.GetFrameHeightWithSpacing() * linesAfter);

    protected static float BeforeUnit(string unit) => -(TextWidth(unit) + InnerGap);

    protected static void UnitNumber(Bound of, string key, int least, int most, string unit)
    {
        of.Number(key, least, most, BeforeUnit(unit));
        Unit(unit);
    }

    private static bool NameBelow => Inner < ButtonWidth("Set...") + ImGui.GetStyle().ItemSpacing.X + Em(4f);

    private static Vector2 PictureSize(float height) => new(Inner, NameBelow ? height - ImGui.GetFrameHeightWithSpacing() : height);

    private bool AsksPicture(string key, string name, string? note = null)
    {
        bool asks = !work.ReadOnly && DoubleClicked(), below = NameBelow;
        ImGui.BeginDisabled(work.ReadOnly);
        asks |= ImGui.Button(Id("Set...##", key));
        ImGui.EndDisabled();
        if (!below) ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        NotedText(note, Gray, name.Length == 0 ? Words.None : name);
        return asks;
    }

    protected void PictureField(Game game, Bound of, string title, string key, string folder, float height, bool keyed = false, int hue = 0)
    {
        uint field = ImGui.GetID(key);
        string name = of.Str(key);
        GameArt.PictureBox(Id("##", key), work.Previews.Get(game, folder, name, keyed, hue), PictureSize(height));
        if (AsksPicture(key, name)) _graphics.Ask(field, title, folder, name, 0, GraphicKind.Whole, keyed);
        if (_graphics.Took(field, out string picked, out _) && picked != name) of.Set(key, picked);
    }

    protected void PartField(Game game, Bound of, string title, string key, string indexKey, GraphicKind kind, float height, string? folder = null, int speed = 0)
    {
        uint field = ImGui.GetID(key);
        string name = of.Str(key);
        folder ??= kind == GraphicKind.Face ? "FaceSet" : "CharSet";
        int index = of.Int(indexKey);
        Vector2 size = PictureSize(height), at = GameArt.Box(Id("##", key), size);
        if (work.Previews.Get(game, folder, name) is { } sheet) GameArt.Fit(ImGui.GetWindowDrawList(), GameArt.Frame(sheet, kind, index, ImGui.GetTime(), speed), at, size);
        if (AsksPicture(key, name, kind == GraphicKind.Character ? work.Previews.CharSetNote(game, name) : null)) _graphics.Ask(field, title, folder, name, index, kind);
        if (!_graphics.Took(field, out string picked, out int place) || picked == name && place == index) return;
        of.Set(key, picked);
        of.Set(indexKey, place);
    }

    protected void AnimationBox(Game game, Database db, string id, int animation, Vector2 size)
    {
        size = new Vector2(MathF.Min(size.X, ImGui.GetContentRegionAvail().X), size.Y);
        Vector2 at = GameArt.Box(id, size);
        var dl = ImGui.GetWindowDrawList();
        GameArt.ClipInside(dl, at, size);
        DrawAnimation(game, db, animation, ImGui.GetTime(), at + size * 0.5f, MathF.Min(1f, size.Y / 192f), pause: 15);
        dl.PopClipRect();
    }

    protected bool DrawAnimation(Game game, Database db, int animation, double time, Vector2 middle, float scale, int pause = -1)
    {
        if (!db.Table(DbSections.Animations).TryGetValue(animation, out var record)) return false;
        var def = LcfSchema.Struct("Animation");
        var frames = _form.Records(def, record, "frames");
        int shown = (int)(time * 30.0);
        if (pause >= 0) shown %= frames.Count + pause;
        if (shown >= frames.Count) return false;
        bool large = _form.Int(def, record, "large") != 0;
        if (work.Previews.Get(game, large ? "Battle2" : "Battle", _form.Str(def, record, "animation_name"), keyed: true) is { } sheet)
            GameArt.AnimationFrame(ImGui.GetWindowDrawList(), sheet, _form.Records(LcfSchema.Struct("AnimationFrame"), frames.Values.ElementAt(shown), "cells"), large, middle, scale);
        return true;
    }
}
