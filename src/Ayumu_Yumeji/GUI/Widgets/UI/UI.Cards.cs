using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static partial class UI
{
    private static readonly Vector4 CardBg = new(28f / 255f, 31f / 255f, 38f / 255f, 1f);

    private static readonly Dictionary<string, float> CardContentHeights = [];
    private static readonly Stack<string> OpenCards = new();

    public static float CardHeight(string id) => CardContentHeights.GetValueOrDefault(id);

    public static void BeginCard(string id, float width, string title, float height = 0f, bool set = false)
    {
        OpenCard(id, width, title, height, set);
        EndCardTitle();
    }

    public static bool BeginCard(string id, float width, string title, string button, Glyph glyph, bool enabled)
    {
        BeginCardTitle(id, width, title, Glyphs.Width(button, glyph, name: false));
        ImGui.BeginDisabled(!enabled);
        bool pressed = Glyphs.Button(button, glyph, name: false, small: true);
        ImGui.EndDisabled();
        EndCardTitle();
        return pressed;
    }

    public static void BeginCardTitle(string id, float width, string title, float right)
    {
        OpenCard(id, width, title, 0f, false);
        ImGui.SameLine();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - right));
    }

    public static void EndCardTitle()
    {
        ImGui.Separator();
        ImGui.Spacing();
    }

    private static void OpenCard(string id, float width, string title, float height, bool set)
    {
        if (height > 0f && !set && CardContentHeights.TryGetValue(id, out float needed))
            height = MathF.Max(height, needed);

        ImGui.PushStyleColor(ImGuiCol.ChildBg, CardBg);
        var flags = ImGuiChildFlags.Borders | ImGuiChildFlags.AlwaysUseWindowPadding;
        if (height <= 0f) flags |= ImGuiChildFlags.AutoResizeY;
        ImGui.BeginChild(id, new Vector2(width, height), flags, set ? ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse : ImGuiWindowFlags.None);
        OpenCards.Push(id);
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Accent);
        ImGui.TextUnformatted(title);
        ImGui.PopStyleColor();
    }

    public static void EndCard()
    {
        if (OpenCards.Count > 0)
            CardContentHeights[OpenCards.Pop()] = ImGui.GetCursorPosY() + ImGui.GetStyle().WindowPadding.Y;
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }
}
