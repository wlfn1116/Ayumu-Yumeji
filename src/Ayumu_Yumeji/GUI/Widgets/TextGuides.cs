using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal readonly struct TextGuides
{
    private const int FaceColumns = 38, ChoiceIndent = 2;
    private const string Fifty = "00000000000000000000000000000000000000000000000000";

    public static readonly int[] Message = [FaceColumns, GameText.BoxColumns], Choice = [FaceColumns - ChoiceIndent, GameText.BoxColumns - ChoiceIndent],
                                 Description = [GameText.BoxColumns];

    private readonly int[]? _columns;
    private readonly bool _fixed;
    private readonly float _column, _line;
    private readonly int[] _breaks;

    private TextGuides(int[] columns, bool fixedFont, float column, float line, int[] breaks) =>
        (_columns, _fixed, _column, _line, _breaks) = (columns, fixedFont, column, line, breaks);

    public static TextGuides Begin(string text, int[] columns)
    {
        if (columns.Length == 0) return default;
        var font = Fonts.Fixed;
        bool fixedFont = !font.IsNull && Shows(font, text);
        if (fixedFont) ImGui.PushFont(font, 0f);
        int[] breaks = !text.Contains("<easyrpg:", StringComparison.Ordinal) ? []
            : [.. text.Split('\n').Index().Where(row => row.Item is GameText.NewPage or GameText.DeletePage).Select(row => row.Index)];
        return new TextGuides(columns, fixedFont, fixedFont ? ImGui.CalcTextSize(Fifty).X / Fifty.Length : ImGui.GetFontSize() * 0.5f, ImGui.GetTextLineHeight(), breaks);
    }

    public void End(string label)
    {
        if (_columns is not { } columns) return;
        if (_fixed) ImGui.PopFont();
        uint id = ImGui.GetID(label);
        if (ChildWindow(id) is not { IsNull: false } box) return;
        var style = ImGui.GetStyle();
        var typing = ImGuiP.GetActiveID() == id ? ImGuiP.GetInputTextState(id) : default;
        float scrolled = typing.IsNull ? 0f : typing.Scroll.X;
        var dl = box.DrawList;
        Vector2 min = box.InnerClipRect.Min, max = box.InnerClipRect.Max;
        float left = box.Pos.X + style.FramePadding.X - scrolled;
        uint grey = ImGui.GetColorU32(ImGuiCol.TextDisabled, 0.6f);
        dl.PushClipRect(min, max, true);
        float top = box.Pos.Y + style.FramePadding.Y - box.Scroll.Y;
        foreach (int row in _breaks)
            dl.AddRectFilled(new Vector2(min.X, top + row * _line), new Vector2(max.X, top + (row + 1) * _line), ImGui.GetColorU32(ImGuiCol.HeaderActive, 0.45f));
        foreach (int column in columns)
        {
            float x = MathF.Round(left + column * _column);
            dl.AddRectFilled(new Vector2(x, min.Y), new Vector2(x + 1f, max.Y), grey);
        }
        dl.PopClipRect();
    }

    private static bool Shows(ImFontPtr font, string text)
    {
        foreach (var rune in text.EnumerateRunes())
            if (rune.Value >= 0x20 && !font.IsGlyphInFont((uint)rune.Value)) return false;
        return true;
    }
}
