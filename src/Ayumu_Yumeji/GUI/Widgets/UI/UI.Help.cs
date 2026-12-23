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
        if (ImGui.IsItemHovered()) WrappedTooltip(desc);
    }

    public static bool HelpHovered(bool disabled = false) =>
        ShowHelp && ImGui.IsItemHovered((disabled ? ImGuiHoveredFlags.AllowWhenDisabled : ImGuiHoveredFlags.None) | ImGuiHoveredFlags.ForTooltip);

    public static void Tip(string text, bool disabled = false)
    {
        if (HelpHovered(disabled)) WrappedTooltip(text);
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
    private const float TooltipWrapFontSizes = 25f;

    public static void WrappedTooltip(string desc)
    {
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * TooltipWrapFontSizes);
        ImGui.TextUnformatted(Platform.Keys(desc));
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }
}
