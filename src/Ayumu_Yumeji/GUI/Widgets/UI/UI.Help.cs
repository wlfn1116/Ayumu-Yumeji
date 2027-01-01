using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static partial class UI
{
    public static bool ShowHelp { get; set; } = true;

    public static float HelpMarkerWidth => ShowHelp
        ? ImGui.CalcTextSize("(?)").X + InnerGap
        : 0f;

    public static void HelpMarker(string desc)
    {
        if (!ShowHelp) return;
        var style = ImGui.GetStyle();
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ImGui.PushID(unchecked(desc.GetHashCode() ^ (int)ImGui.GetItemID()));
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(0f, style.FramePadding.Y));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 0f);
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
        ImGui.PushStyleColor(ImGuiCol.Button, 0u);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, 0u);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, 0u);
        ImGui.PushItemFlag(ImGuiItemFlags.NoTabStop, true);
        ImGui.Button("(?)");
        ImGui.PopItemFlag();
        ImGui.PopStyleColor(4);
        ImGui.PopStyleVar(2);
        ImGui.PopID();
        if (ImGui.IsItemHovered()) WrappedTooltip(Platform.Keys(desc));
    }

    public static bool HelpHovered(bool disabled = false) =>
        ShowHelp && ImGui.IsItemHovered((disabled ? ImGuiHoveredFlags.AllowWhenDisabled : ImGuiHoveredFlags.None) | ImGuiHoveredFlags.ForTooltip);

    public static void Tip(string text, bool disabled = false)
    {
        if (HelpHovered(disabled)) WrappedTooltip(Platform.Keys(text));
    }

    public static void HelpLine(string text)
    {
        if (!ShowHelp) return;
        ImGui.PushStyleColor(ImGuiCol.Text, Gray);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    // In font sizes, since Theme scales the font with the display. Wide enough that ImGui's breaks after a period
    // don't split numbers like -0.1.
    public const float TooltipWrapFontSizes = 25f;

    public static void WrappedTooltip(string desc)
    {
        ImGui.BeginTooltip();
        TooltipText(desc);
        ImGui.EndTooltip();
    }

    public static void TooltipText(string text)
    {
        float above = ImGui.GetCursorPosY() - ImGui.GetCursorStartPos().Y;
        float wide = TooltipWidth(text, Em(TooltipWrapFontSizes) - ImGui.GetStyle().WindowPadding.X, above);
        WrappedText(Shortened(text, wide, TooltipRoom().Window.Y - above), wide);
    }

    public static float TooltipWidth(string text, float wide, float above = 0f)
    {
        var (window, half) = TooltipRoom();
        wide = MathF.Min(wide, window.X);
        while (wide < half.X && WrappedHeight(text, wide) > window.Y * 0.5f - above) wide = MathF.Min(half.X, wide * 1.25f);
        return wide;
    }

    public static (Vector2 Window, Vector2 Half) TooltipRoom(Vector2? beside = null)
    {
        var style = ImGui.GetStyle();
        float pointer = 24f * style.MouseCursorScale;
        Vector2 padding = style.WindowPadding * 2f, window = ImGui.GetMainViewport().WorkSize - style.DisplaySafeAreaPadding * 2f;
        return (window - padding, (window - (beside ?? new Vector2(16f + pointer, 8f + pointer))) * 0.5f - padding);
    }
}
