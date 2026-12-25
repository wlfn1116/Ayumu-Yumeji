using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

namespace Ayumu_Yumeji.GUI;

// Values from 0xE000 are code points in Segoe Fluent Icons and Segoe MDL2 Assets, and names for Icons elsewhere. Glyphs draws the rest itself.
internal enum Glyph
{
    None,
    Select, Line, Curve, Rectangle, Oval, Fill, Lower, Upper, Layer, Grid,
    Back = 0xE72B, Forward = 0xE72A, ZoomOut = 0xE71F, ZoomIn = 0xE8A3, GameView = 0xE7FC, EditorView = 0xE80A,
    Show = 0xE890, Events = 0xE945, Pencil = 0xE70F, Cut = 0xE8C6, Copy = 0xE8C8, Paste = 0xE77F, Clear = 0xE75C,
    Undo = 0xE7A7, Redo = 0xE7A6, Save = 0xE74E, SaveAs = 0xE792, Revert = 0xE777, Play = 0xE768, TestPlay = 0xEBE8,
    Add = 0xE710, Delete = 0xE74D, Browse = 0xE8B7, Open = 0xED25, Swap = 0xE8CB, Shuffle = 0xE8B1,
    Note = 0xEC4F, Refresh = 0xE72C, Fit = 0xE9A6, Home = 0xE80F, Export = 0xEDE1, Compare = 0xE89A, Directions = 0xE8F0, Picture = 0xE8B9, Flag = 0xE7C1, Area = 0xE8B3, Link = 0xE71B, Upload = 0xE898, Download = 0xE896, Unlock = 0xE785, Lock = 0xE72E, Check = 0xE73E, MapPin = 0xE7B7, Code = 0xE943,
}

internal static partial class Glyphs
{
    public const float Scale = 16f / 17f;

    public static bool Available { get; set; }

    private static Mode _mode;

    private enum Mode { Auto, On, Only, Off }

    public static void Use(string setting) => _mode = setting switch
    {
        "on" => Mode.On,
        "only" => Mode.Only,
        "off" => Mode.Off,
        _ => Mode.Auto,
    };

    private static bool Shown => Available && _mode != Mode.Off;

    public static bool DropsNames => Available && _mode == Mode.Auto;

    private static float Side => MathF.Round(ImGui.GetFontSize() * Scale);

    public static float Width(string label, Glyph glyph, bool name = true)
    {
        if (!Shown || glyph == Glyph.None) return ButtonWidth(label);
        if (_mode == Mode.Only || !name) return ImGui.GetFrameHeight();
        return ButtonWidth(label) + Side + InnerGap;
    }

    public static bool Button(string label, Glyph glyph, bool filled = false, bool name = true, bool small = false, float width = 0f, bool tip = true)
    {
        var style = ImGui.GetStyle();
        if (width < 0f) width = MathF.Max(4f, ImGui.GetContentRegionAvail().X + width);
        if (filled) Theme.PushFilled();
        bool named = true, pressed;
        if (!Shown || glyph == Glyph.None) pressed = Frame(label, width, small);
        else
        {
            float side = Side, pad = style.FramePadding.X, text = TextWidth(label), both = side + style.ItemInnerSpacing.X + text;
            named = _mode != Mode.Only && name && (width <= 0f || both + pad * 2f <= width);
            if (width <= 0f) width = named ? both + pad * 2f : ImGui.GetFrameHeight();
            float at = MathF.Floor((width - (named ? both : side)) * 0.5f);
            if (named)
            {
                float room = width - pad * 2f - text;
                ImGui.PushStyleVar(ImGuiStyleVar.ButtonTextAlign, new Vector2((at - pad + both - text + 0.25f) / room, 0.5f));
                pressed = Frame(label, width, small);
                ImGui.PopStyleVar();
            }
            else
            {
                ImGui.PushStyleColor(ImGuiCol.Text, 0u);
                pressed = Frame(label, width, small);
                ImGui.PopStyleColor();
            }
            Draw(glyph, at, side);
        }
        if (filled) Theme.PopFilled();
        if (!named && tip && Hovered())
        {
            int end = label.IndexOf("##", StringComparison.Ordinal);
            WrappedTooltip(end < 0 ? label : label[..end]);
        }
        return pressed;
    }

    public static float UndoWidth(bool names = true) =>
        Width("Undo", Glyph.Undo, name: names) + InnerGap + Width("Redo", Glyph.Redo, name: names);

    public static int UndoButtons(bool undo, bool redo, bool names = true, string undoes = "", string redoes = "")
    {
        int pressed = 0;
        ImGui.BeginDisabled(!undo);
        if (Button("Undo", Glyph.Undo, name: names)) pressed = -1;
        ImGui.EndDisabled();
        NameChange(undoes, "Ctrl+Z");
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(!redo);
        if (Button("Redo", Glyph.Redo, name: names)) pressed = 1;
        ImGui.EndDisabled();
        NameChange(redoes, "Ctrl+Y");
        return pressed;
    }

    private static void NameChange(string change, string keys)
    {
        if (HelpHovered(disabled: true)) WrappedTooltip((change.Length > 0 ? change + "\n" : "") + Platform.Keys(keys));
    }

    public static float ArrowsWidth => ImGui.GetFrameHeight() * 2f + InnerGap;

    public static int Arrows(bool back, bool forward, string backHelp, string forwardHelp)
    {
        float square = ImGui.GetFrameHeight();
        int pressed = 0;
        ImGui.BeginDisabled(!back);
        if (Square("<##back", Glyph.Back, backHelp, square)) pressed = -1;
        ImGui.EndDisabled();
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(!forward);
        if (Square(">##forward", Glyph.Forward, forwardHelp, square)) pressed = 1;
        ImGui.EndDisabled();
        return pressed;
    }

    public static bool Square(string label, Glyph glyph, string name, float size)
    {
        bool pressed;
        if (!Shown) pressed = GlyphButton(label, size);
        else
        {
            ImGui.PushStyleColor(ImGuiCol.Text, 0u);
            pressed = ImGui.Button(label, new Vector2(size, size));
            ImGui.PopStyleColor();
            float side = Side;
            Draw(glyph, MathF.Floor((size - side) * 0.5f), side);
        }
        if (Hovered()) WrappedTooltip(Platform.Keys(name));
        return pressed;
    }

    private static bool Hovered() => ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip | ImGuiHoveredFlags.AllowWhenDisabled);

    public static void Mark(Glyph glyph, uint color)
    {
        if (!Available || glyph == Glyph.None) return;
        float side = Side;
        ImGui.Dummy(new Vector2(side, ImGui.GetFrameHeight()));
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        Draw(glyph, 0f, side);
        ImGui.PopStyleColor();
        ImGui.SameLine(0f, InnerGap);
    }

    public static float MarkWidth => Available ? Side + InnerGap : 0f;

    private static bool Frame(string label, float width, bool small)
    {
        var size = new Vector2(MathF.Max(width, 0f), 0f);
        if (!small) return ImGui.Button(label, size);
        if (width <= 0f) return ImGui.SmallButton(label);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 0f));
        bool pressed = ImGuiP.ButtonEx(label, size, (ImGuiButtonFlags)ImGuiButtonFlagsPrivate.AlignTextBaseLine);
        ImGui.PopStyleVar();
        return pressed;
    }

    private static partial void Symbol(Glyph glyph, Vector2 corner, float side, uint color);

    private static void Draw(Glyph glyph, float at, float side)
    {
        Vector2 min = ImGui.GetItemRectMin(), max = ImGui.GetItemRectMax();
        var corner = new Vector2(MathF.Floor(min.X + at), MathF.Floor(min.Y + (max.Y - min.Y - side) * 0.5f + 0.5f));
        uint color = ImGui.GetColorU32(ImGuiCol.Text);
        var list = ImGui.GetWindowDrawList();
        if ((int)glyph >= 0xE000)
        {
            Symbol(glyph, corner, side, color);
            return;
        }

        float unit = side / 16f, line = MathF.Max(1f, unit);
        Vector2 P(float x, float y) => new(corner.X + x * unit, corner.Y + y * unit);
        switch (glyph)
        {
            case Glyph.Select:
            {
                float box = MathF.Floor(side), thick = MathF.Max(1f, MathF.Round(unit)), dash = MathF.Max(1f, MathF.Round(2f * unit));
                float left = MathF.Round(unit), top = MathF.Round(3f * unit), gap = MathF.Round(5f * unit);
                foreach (float x in (ReadOnlySpan<float>)[left, gap, box - gap - dash, box - left - dash])
                    foreach (float y in (ReadOnlySpan<float>)[top, box - top - thick])
                        list.AddRectFilled(corner + new Vector2(x, y), corner + new Vector2(x + dash, y + thick), color);
                foreach (float y in (ReadOnlySpan<float>)[top, MathF.Round((box - dash) * 0.5f), box - top - dash])
                    foreach (float x in (ReadOnlySpan<float>)[left, box - left - thick])
                        list.AddRectFilled(corner + new Vector2(x, y), corner + new Vector2(x + thick, y + dash), color);
                break;
            }
            case Glyph.Line:
            case Glyph.Curve:
                Vector2 start = P(3, 13), end = P(13, 3);
                if (glyph == Glyph.Line) list.AddLine(start, end, color, line);
                else list.AddBezierQuadratic(start, P(3, 3), end, color, line);
                list.AddCircleFilled(start, unit * 1.8f, color);
                list.AddCircleFilled(end, unit * 1.8f, color);
                break;
            case Glyph.Rectangle:
                list.AddRect(P(1, 3), P(15, 13), color, unit, line);
                break;
            case Glyph.Oval:
                list.AddEllipse(P(8, 8), new Vector2(7f * unit - line * 0.5f, 5f * unit - line * 0.5f), color, 0f, 0, line);
                break;
            case Glyph.Lower:
            case Glyph.Upper:
                list.PathLineTo(P(8, 2));
                list.PathLineTo(P(14.5f, 5.5f));
                list.PathLineTo(P(8, 9));
                list.PathLineTo(P(1.5f, 5.5f));
                if (glyph == Glyph.Upper) list.PathFillConvex(color);
                else list.PathStroke(color, line, ImDrawFlags.Closed);
                bool lower = glyph == Glyph.Lower;
                list.PathLineTo(lower ? P(2, 10) : P(1.5f, 9.5f));
                list.PathLineTo(lower ? P(8, 13.2f) : P(8, 13));
                list.PathLineTo(lower ? P(14, 10) : P(14.5f, 9.5f));
                list.PathStroke(color, lower ? unit * 2.6f : line);
                break;
            case Glyph.Layer:
                list.PathLineTo(P(8, 4));
                list.PathLineTo(P(15, 8));
                list.PathLineTo(P(8, 12));
                list.PathLineTo(P(1, 8));
                list.PathFillConvex(color);
                break;
            case Glyph.Fill:
                list.PathLineTo(P(6.5f, 3.5f));
                list.PathLineTo(P(11.5f, 8.5f));
                list.PathLineTo(P(6.5f, 13.5f));
                list.PathLineTo(P(1.5f, 8.5f));
                list.PathStroke(color, line, ImDrawFlags.Closed);
                list.AddTriangleFilled(P(1.5f, 8.5f), P(11.5f, 8.5f), P(6.5f, 13.5f), color);
                list.PathLineTo(P(4.5f, 5.5f));
                list.PathLineTo(P(2.5f, 3.5f));
                list.PathLineTo(P(5.5f, 1.5f));
                list.PathStroke(color, line);
                list.AddTriangleFilled(P(13.5f, 9.5f), P(15.2f, 13f), P(11.8f, 13f), color);
                list.AddCircleFilled(P(13.5f, 13f), unit * 1.7f, color);
                break;
            case Glyph.Grid:
                float near = MathF.Round(unit), far = MathF.Round(15f * unit), wide = MathF.Max(1f, MathF.Round(unit));
                for (float step = 5f; step <= 10f; step += 5f)
                {
                    float across = MathF.Round(step * unit);
                    list.AddRectFilled(corner + new Vector2(across, near), corner + new Vector2(across + wide, far), color);
                    list.AddRectFilled(corner + new Vector2(near, across), corner + new Vector2(far, across + wide), color);
                }
                break;
        }
    }
}
