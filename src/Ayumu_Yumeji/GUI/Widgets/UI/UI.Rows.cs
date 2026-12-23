using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static partial class UI
{
    public static ClippedRows VisibleRows(int count, params ReadOnlySpan<int> also) => new(count, -1f, also);

    public static ClippedRows VisibleRows(int count, float height, params ReadOnlySpan<int> also) => new(count, height, also);

    public static bool TextRow(string id, string text, bool on = false, ImGuiSelectableFlags flags = ImGuiSelectableFlags.None, string? tip = null)
    {
        bool clicked = ImGui.Selectable(id, on, flags);
        if (tip != null && ImGui.IsItemHovered()) WrappedTooltip(tip);
        ImGui.SameLine(0, 0);
        TextFitted(text);
        return clicked;
    }
}
