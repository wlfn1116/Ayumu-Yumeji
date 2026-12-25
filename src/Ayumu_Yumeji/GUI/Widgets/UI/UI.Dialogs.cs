using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static partial class UI
{
    public static Dictionary<string, (float W, float H)> DialogSizes { get; set; } = [];

    public static bool BeginResizable(string title, string name, Vector2 first, Vector2 least, Dictionary<string, (float W, float H)>? sizes = null)
    {
        sizes ??= DialogSizes;
        var size = PlaceResizable(name, first, least, sizes);
        if (!ImGui.BeginPopupModal(title)) return false;
        KeepSize(name, size, sizes);
        return true;
    }

    public static bool BeginResizable(string title, string name, Vector2 first, Vector2 least, Dictionary<string, (float W, float H)> sizes, ref bool open)
    {
        var size = PlaceResizable(name, first, least, sizes);
        if (!ImGui.BeginPopupModal(title, ref open)) return false;
        KeepSize(name, size, sizes);
        return true;
    }

    private static Vector2 PlaceResizable(string name, Vector2 first, Vector2 least, Dictionary<string, (float W, float H)> sizes)
    {
        var viewport = ImGui.GetMainViewport();
        var most = Vector2.Max(viewport.WorkSize, least);
        var size = Vector2.Clamp(sizes.TryGetValue(name, out var kept) ? new Vector2(kept.W, kept.H) : first, least, most);
        ImGui.SetNextWindowPos(viewport.WorkPos + viewport.WorkSize * 0.5f, ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
        ImGui.SetNextWindowSize(size, ImGuiCond.Appearing);
        ImGui.SetNextWindowSizeConstraints(least, most);
        return size;
    }

    private static void KeepSize(string name, Vector2 size, Dictionary<string, (float W, float H)> sizes)
    {
        var now = ImGui.GetWindowSize();
        if (now != size) sizes[name] = (now.X, now.Y);
    }

    private static readonly Dictionary<string, Vector2> Held = [];

    public static bool BeginGrowing(string title, string name, out Vector2 grown)
    {
        grown = Vector2.Zero;
        bool known = Held.TryGetValue(name, out var held);
        if (!BeginResizable(title, name, Vector2.Zero, known ? DialogAround(held) : Vector2.Zero)) return false;
        if (known) grown = Vector2.Max(Vector2.Zero, ImGui.GetContentRegionAvail() - held);
        ImGui.BeginGroup();
        return true;
    }

    public static void EndGrowing(string name, Vector2 grown)
    {
        ImGui.EndGroup();
        Held[name] = ImGui.GetItemRectSize() - grown;
    }

    public static Vector2 DialogAround(Vector2 inside) => inside + ImGui.GetStyle().WindowPadding * 2f + new Vector2(0f, ImGui.GetFrameHeight());

    private static readonly Dictionary<uint, int> DialogOpenedAt = [];

    public static Vector2 DialogRoom
    {
        get
        {
            var style = ImGui.GetStyle();
            return ImGui.GetMainViewport().WorkSize - (style.DisplaySafeAreaPadding + style.WindowPadding) * 2f - new Vector2(style.ScrollbarSize, ImGui.GetFrameHeight());
        }
    }

    public static bool BeginDialog(string title, ImGuiWindowFlags flags = ImGuiWindowFlags.None)
    {
        var viewport = ImGui.GetMainViewport();
        uint id = ImGui.GetID(title);
        int frame = ImGui.GetFrameCount();
        bool settling = DialogOpenedAt.TryGetValue(id, out int openedAt) && frame - openedAt <= 2;
        ImGui.SetNextWindowPos(viewport.WorkPos + viewport.WorkSize * 0.5f, settling ? ImGuiCond.Always : ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
        if (!ImGui.BeginPopupModal(title, ImGuiWindowFlags.AlwaysAutoResize | flags))
        {
            DialogOpenedAt.Remove(id);
            return false;
        }
        if (ImGui.IsWindowAppearing()) DialogOpenedAt[id] = frame;
        return true;
    }

    public const ImGuiWindowFlags BodyScrolls = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;

    private static readonly Dictionary<uint, (Vector2 Size, float Drawn)> Bodies = [];
    private static bool _bodyScrolls;

    public static void BeginBody()
    {
        _bodyScrolls = false;
        if (Bodies.TryGetValue(ImGui.GetID("##body"), out var body))
        {
            float room = DialogRoom.Y - (ImGuiP.GetCurrentWindow().ContentSize.Y - body.Drawn);
            _bodyScrolls = body.Size.Y > room;
            if (_bodyScrolls) ImGui.BeginChild("##body", new Vector2(body.Size.X + ImGui.GetStyle().ScrollbarSize, room), ImGuiChildFlags.NavFlattened, ImGuiWindowFlags.AlwaysVerticalScrollbar);
        }
        ImGui.BeginGroup();
    }

    public static void EndBody()
    {
        ImGui.EndGroup();
        var size = ImGui.GetItemRectSize();
        float drawn = _bodyScrolls ? ImGui.GetWindowHeight() : size.Y;
        if (_bodyScrolls) ImGui.EndChild();
        Bodies[ImGui.GetID("##body")] = (size, drawn);
    }

    private static float ColumnGap => Em(1.4f);

    public static int ColumnsFitting(float width, int most) => Math.Clamp((int)((DialogRoom.X + ColumnGap) / (width + ColumnGap)), 1, most);

    public static bool BeginColumns(string id, int count, float width)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(ColumnGap * 0.5f, ImGui.GetStyle().CellPadding.Y));
        bool open = ImGui.BeginTable(id, count, ImGuiTableFlags.SizingFixedFit, new Vector2(count * (width + ColumnGap) - ColumnGap, 0f));
        ImGui.PopStyleVar();
        for (int column = open ? count : 0; column > 0; column--) ImGui.TableSetupColumn($"##column_{column}", ImGuiTableColumnFlags.WidthFixed, width);
        return open;
    }

    public static void Heading(string text)
    {
        var style = ImGui.GetStyle();
        ImGui.PushStyleVar(ImGuiStyleVar.SeparatorTextPadding, new Vector2(style.SeparatorTextPadding.X, style.FramePadding.Y));
        ImGui.SeparatorText(text);
        ImGui.PopStyleVar();
    }

    public static Vector2 DialogButton => new(Em(6f), 0f);

    private const int MostListed = 12;

    public static void DialogList(IReadOnlyList<string> names)
    {
        ImGui.Indent();
        NameLines(names);
        ImGui.Unindent();
    }

    public static void NameLines(IReadOnlyList<string> names)
    {
        for (int i = 0; i < Math.Min(names.Count, MostListed); i++) ImGui.TextUnformatted(names[i]);
        if (names.Count > MostListed) ImGui.TextUnformatted($"and {names.Count - MostListed} more");
    }

    public static bool DialogOpen => !ImGuiP.GetTopMostAndVisiblePopupModal().IsNull;

    public static bool AnyPopup => ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup);

    public static bool OpenAsked(string popup, ref bool asked)
    {
        if (!asked) return false;
        asked = false;
        ImGui.OpenPopup(popup);
        return true;
    }

    public static bool MessageDialog(string title, string text)
    {
        if (!BeginDialog(title)) return false;
        WrappedText(text, Em(30f));
        ImGui.Spacing();
        bool read = Theme.PrimaryButton("OK", DialogButton) | EnterKey() | EscapePressed();
        if (read) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
        return read;
    }

    public static bool CancelButton()
    {
        if (!ImGui.Button("Cancel", DialogButton) && !EscapePressed()) return false;
        ImGui.CloseCurrentPopup();
        return true;
    }

    public static bool DialogButtons(string accept = "OK", bool ready = true, bool accepted = false, string? problem = null)
    {
        ready &= problem == null;
        ImGui.Spacing();
        ImGui.BeginDisabled(!ready);
        accepted |= Theme.PrimaryButton(accept, DialogButton) | EnterInBox();
        ImGui.EndDisabled();
        if (problem != null) Tip(problem, disabled: true);
        accepted &= ready;
        ImGui.SameLine();
        CancelButton();
        if (accepted) ImGui.CloseCurrentPopup();
        return accepted;
    }

    public static bool DangerButtons(string accept)
    {
        ImGui.Spacing();
        bool accepted = Theme.DangerButton(accept, DialogButton);
        ImGui.SameLine();
        CancelButton();
        ImGui.SetItemDefaultFocus();
        if (accepted) ImGui.CloseCurrentPopup();
        return accepted;
    }
}
