using System.Numerics;
using System.Text;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static partial class UI
{
    public static readonly ThemeColor TextColor = ThemeColor.Ink(223, 226, 232);
    public static readonly ThemeColor Gray = ThemeColor.Ink(170, 170, 170);
    public static readonly ThemeColor PrefixGray = ThemeColor.Ink(120, 120, 120);
    public static readonly ThemeColor Yellow = ThemeColor.Hue(255, 253, 0);
    public static readonly ThemeColor Red = ThemeColor.Hue(255, 60, 60);
    public static readonly ThemeColor Green = ThemeColor.Hue(80, 220, 120);

    public static Vector3 FromHex(string color)
    {
        int rgb = Convert.ToInt32(color[1..], 16);
        return new Vector3(rgb >> 16, rgb >> 8 & 0xFF, rgb & 0xFF) / 255f;
    }

    public static Vector4 Rgb(int r, int g, int b) => new(r / 255f, g / 255f, b / 255f, 1f);
    public static uint Rgba(int r, int g, int b, int a = 255) => (uint)(r | g << 8 | b << 16 | a << 24);

    public static float SwatchSide => MathF.Round(ImGui.GetTextLineHeight()) - 4f;

    public static void Swatch(uint color, bool framed = false)
    {
        float side = SwatchSide, line = framed ? ImGui.GetFrameHeight() : ImGui.GetTextLineHeight();
        ImGui.Dummy(new Vector2(side + 4f, line));
        Vector2 min = Snap(ImGui.GetItemRectMin() + new Vector2(2f, (line - side) * 0.5f));
        ImGui.GetWindowDrawList().AddRectFilled(min, min + new Vector2(side), color);
        ImGui.SameLine(0, InnerGap);
    }

    public static void ColoredText(Vector4 color, string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }

    public static void Unit(string unit)
    {
        ImGui.SameLine(0, InnerGap);
        ColoredText(Gray, unit);
    }

    public static void InlineLabel(string text, float gap = -1f)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(text);
        ImGui.SameLine(0, gap);
    }

    public static void InlineLabel(Vector4 color, string text, float gap = -1f)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        InlineLabel(text, gap);
        ImGui.PopStyleColor();
    }

    public static void WrappedText(string text, float width = 0f)
    {
        ImGui.PushTextWrapPos(width > 0f ? ImGui.GetCursorPosX() + width : 0f);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }

    public static void WrappedText(Vector4 color, string text, float width = 0f)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        WrappedText(text, width);
        ImGui.PopStyleColor();
    }

    public static void TextBefore(float controls, string text)
    {
        bool oneLine = ImGui.CalcTextSize(text).X + ImGui.GetStyle().ItemSpacing.X + controls <= ImGui.GetContentRegionAvail().X;
        WrappedText(text);
        if (oneLine) ImGui.SameLine();
    }

    public static void StoredNote(string what, string text, Encoding encoding, float width, float label = 0f)
    {
        if (Transcode.Fits(text, encoding)) return;
        if (label > 0f) FormLabel("", label);
        WrappedText(Yellow, $"The {what} has characters that the game's code page ({encoding.CodePage}) can't store. They become similar letters or question marks.", width);
    }

    public static float WrappedHeight(string text, float width) => ImGui.CalcTextSize(text, false, width).Y;

    public static void TextFitted(string text, float before = 0f) => ShowFitted(text, ImGui.GetContentRegionAvail().X - before);

    public static void TextSlot(Vector4 color, string text, float width)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        string shown = ShowFitted(text, width);
        ImGui.PopStyleColor();
        ImGui.SameLine(0, 0);
        ImGui.Dummy(new Vector2(MathF.Max(0f, width - ImGui.CalcTextSize(shown).X), 0f));
    }

    private static string ShowFitted(string text, float room)
    {
        string shown = Fit(text, room);
        TextCut(shown, text);
        return shown;
    }

    public static void TextCut(string shown, string whole)
    {
        ImGui.TextUnformatted(shown);
        if (!ReferenceEquals(shown, whole) && (ImGui.IsItemHovered() || OnFocusedRow())) WrappedTooltip(whole);
    }

    private static bool OnFocusedRow()
    {
        if (!ImGui.GetCurrentContext().NavCursorVisible || !KeyboardRect(out var row)) return false;
        var middle = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
        return middle.X >= row.Min.X && middle.X < row.Max.X && middle.Y >= row.Min.Y && middle.Y < row.Max.Y;
    }

    public static string Fit(string text, float room)
    {
        if (text.Length == 0 || (!text.Contains('\n') && ImGui.CalcTextSize(text).X <= room)) return text;
        var key = (text, (int)room, ImGui.GetFontSize());
        if (!Fitted.TryGetValue(key, out string? shown))
        {
            if (Fitted.Count > 4000) Fitted.Clear();
            string line = OneLine(text);
            Fitted[key] = shown = ImGui.CalcTextSize(line).X <= room ? line : Shorten(line, room);
        }
        return shown;
    }

    public static string OneLine(string text) => text.Contains('\n') ? text.Replace("\n", " / ") : text;

    public static void TextFitted(Vector4 color, string text, float before = 0f)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        TextFitted(text, before);
        ImGui.PopStyleColor();
    }

    public static void NotedText(string? note, Vector4 color, string text)
    {
        TextFitted(note == null ? color : Theme.Beyond, text);
        if (note != null) Tip(note);
    }

    private static readonly Dictionary<(string Text, int Room, float Font), string> Fitted = [];

    public static string Ellipsis => char.ConvertFromUtf32((int)ImGui.GetFont().EllipsisChar);

    public static string Shortened(string text, float width, float height)
    {
        if (WrappedHeight(text, width) <= height) return text;
        string dots = Ellipsis;
        return Shorten(text, part => WrappedHeight(part + dots, width) <= height);
    }

    private static string Shorten(string text, float room)
    {
        float left = room - ImGui.CalcTextSize(Ellipsis).X;
        return Shorten(text, part => ImGui.CalcTextSize(part).X <= left);
    }

    private static string Shorten(string text, Func<string, bool> fits)
    {
        int low = 0, high = text.Length;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (fits(text[..middle])) low = middle;
            else high = middle - 1;
        }
        if (low > 0 && char.IsHighSurrogate(text[low - 1])) low--;
        return string.Concat(text.AsSpan(0, low).TrimEnd(), Ellipsis);
    }

    public static bool BeginFacts(string id, float name = 0f, float width = 0f)
    {
        if (!ImGui.BeginTable(id, 2, ImGuiTableFlags.SizingFixedFit, new Vector2(width, 0f))) return false;
        ImGui.TableSetupColumn("##name", ImGuiTableColumnFlags.WidthFixed, name);
        ImGui.TableSetupColumn("##value", ImGuiTableColumnFlags.WidthStretch);
        return true;
    }

    public static void FactName(string name, bool framed = false)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        if (framed) ImGui.AlignTextToFramePadding();
        ColoredText(Gray, name);
        ImGui.TableNextColumn();
    }

    public static void Fact(string name, string value)
    {
        FactName(name);
        WrappedText(value);
    }

    public static void EndFacts() => ImGui.EndTable();
}
