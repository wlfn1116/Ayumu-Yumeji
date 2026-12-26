using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static partial class UI
{
    public static Dictionary<string, (float W, float H)> DialogSizes { get; set; } = [];

    public static bool BeginResizable(string title, string name, Vector2 first, Vector2 least, Dictionary<string, (float W, float H)>? sizes = null)
    {
        sizes ??= DialogSizes;
        var size = PlaceResizable(title, name, first, least, sizes, out uint id, out var flags);
        PushEdges();
        if (!PopEdges(KeepPlace(id, ImGui.BeginPopupModal(title, flags)))) return false;
        KeepSize(name, size, sizes);
        return true;
    }

    public static bool BeginResizable(string title, string name, Vector2 first, Vector2 least, Dictionary<string, (float W, float H)> sizes, ref bool open)
    {
        var size = PlaceResizable(title, name, first, least, sizes, out uint id, out var flags);
        PushEdges();
        if (!PopEdges(KeepPlace(id, ImGui.BeginPopupModal(title, ref open, flags)))) return false;
        KeepSize(name, size, sizes);
        return true;
    }

    private static Vector2 PlaceResizable(string title, string name, Vector2 first, Vector2 least, Dictionary<string, (float W, float H)> sizes, out uint id, out ImGuiWindowFlags flags)
    {
        var most = ImGui.GetMainViewport().WorkSize;
        var (wide, tall) = (least.X > most.X, least.Y > most.Y);
        flags = wide ? ImGuiWindowFlags.HorizontalScrollbar : ImGuiWindowFlags.None;
        if (wide || tall)
        {
            var inside = least - DialogAround(Vector2.Zero);
            ImGui.SetNextWindowContentSize(new Vector2(wide ? inside.X : 0f, tall ? inside.Y : 0f));
            float bar = ImGui.GetStyle().ScrollbarSize;
            least = Vector2.Min(least + new Vector2(tall ? bar : 0f, wide ? bar : 0f), most);
        }
        var size = Vector2.Clamp(sizes.TryGetValue(name, out var kept) ? new Vector2(kept.W, kept.H) : first, least, most);
        ImGui.SetNextWindowSize(size, PlaceDialog(id = ImGui.GetID(title)));
        ImGui.SetNextWindowSizeConstraints(least, most);
        return size;
    }

    private static void KeepSize(string name, Vector2 size, Dictionary<string, (float W, float H)> sizes)
    {
        var now = ImGui.GetWindowSize();
        if (now != size) sizes[name] = (now.X, now.Y);
    }

    public static void PushEdges()
    {
        ImGui.PushStyleColor(ImGuiCol.SeparatorHovered, 0u);
        ImGui.PushStyleColor(ImGuiCol.SeparatorActive, 0u);
    }

    // Draws the edge that is being dragged, because ImGui would blur it over three pixels.
    public static bool PopEdges(bool open)
    {
        ImGui.PopStyleColor(2);
        var window = ImGui.GetCurrentContext().CurrentWindow;
        int held = (sbyte)window.ResizeBorderHeld, side = held < 0 ? (sbyte)window.ResizeBorderHovered : held;
        if (!open || side < 0) return open;
        Vector2 min = window.Pos, max = min + window.Size, rest = window.Size - new Vector2(MathF.Max(2f, MathF.Ceiling(window.WindowRounding * 0.3f)));
        var way = (ImGuiDir)side switch { ImGuiDir.Left => -Vector2.UnitX, ImGuiDir.Right => Vector2.UnitX, ImGuiDir.Up => -Vector2.UnitY, _ => Vector2.UnitY };
        window.DrawList.PushClipRect(min + Vector2.Max(way, Vector2.Zero) * rest, max + Vector2.Min(way, Vector2.Zero) * rest);
        window.DrawList.AddOutline(min, max, ImGui.GetColorU32(held < 0 ? ImGuiCol.SeparatorHovered : ImGuiCol.SeparatorActive), 2f, window.WindowRounding);
        window.DrawList.PopClipRect();
        return true;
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
        Remember(ref CollectionsMarshal.GetValueRefOrAddDefault(Held, name, out _), ImGui.GetItemRectSize() - grown);
    }

    public static Vector2 DialogAround(Vector2 inside) => inside + ImGui.GetStyle().WindowPadding * 2f + new Vector2(0f, ImGui.GetFrameHeight());

    private const int SettlingFrames = 2;

    private static readonly Dictionary<uint, (Vector2 Room, int Since, int Seen, Vector2 Pos, Vector2 Size, Vector2? Dragged)> DialogPlaces = [];

    private static bool Settling(int since) => ImGui.GetFrameCount() - since <= SettlingFrames;

    private static ImGuiCond PlaceDialog(uint id) => PlaceDialog(id, ImGui.GetMainViewport().WorkSize * 0.5f, new Vector2(0.5f, 0.5f));

    public static ImGuiCond PlaceDialog(uint id, Vector2 at, Vector2 pivot)
    {
        var viewport = ImGui.GetMainViewport();
        Vector2 room = viewport.WorkSize;
        int frame = ImGui.GetFrameCount();
        var when = ImGuiCond.Appearing;
        if (DialogPlaces.TryGetValue(id, out var place) && place.Seen == frame - 1)
        {
            if (place.Room != room) DialogPlaces[id] = place = place with { Room = room, Since = frame };
            if (Settling(place.Since)) when = ImGuiCond.Always;
            if (place.Dragged is { } dragged) (at, pivot) = (Vector2.Max(Vector2.Zero, Vector2.Min(dragged - viewport.WorkPos, room - place.Size)), Vector2.Zero);
        }
        ImGui.SetNextWindowPos(viewport.WorkPos + at, when, pivot);
        return when;
    }

    public static bool KeepPlace(uint id, bool open, bool grows = false)
    {
        if (!open) return false;
        Vector2 pos = ImGui.GetWindowPos(), size = ImGui.GetWindowSize();
        int frame = ImGui.GetFrameCount();
        if (ImGui.IsWindowAppearing() || !DialogPlaces.TryGetValue(id, out var place)) place = (ImGui.GetMainViewport().WorkSize, frame, frame, pos, size, null);
        if (place.Dragged != null && place.Size != size && Settling(place.Since)) DrawAgain();
        var dragged = pos != place.Pos && !Settling(place.Since) ? pos : place.Dragged;
        if (grows && InView(pos, size, place.Size) is var seen && seen != pos)
        {
            ImGui.SetWindowPos(pos = seen);
            DrawAgain();
        }
        DialogPlaces[id] = place with { Seen = frame, Pos = pos, Size = size, Dragged = dragged };
        return true;
    }

    private static Vector2 InView(Vector2 pos, Vector2 size, Vector2 before)
    {
        var viewport = ImGui.GetMainViewport();
        Vector2 edge = ImGui.GetStyle().DisplaySafeAreaPadding, first = viewport.WorkPos + edge, last = viewport.WorkPos + viewport.WorkSize - edge - size;
        return new Vector2(size.X > before.X && pos.X > last.X ? MathF.Max(first.X, last.X) : pos.X, size.Y > before.Y && pos.Y > last.Y ? MathF.Max(first.Y, last.Y) : pos.Y);
    }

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
        uint id = ImGui.GetID(title);
        PlaceDialog(id);
        if (ImGuiP.FindWindowByName(title) is { IsNull: false } known && known.ContentSize.X > DialogRoom.X) flags |= ImGuiWindowFlags.HorizontalScrollbar;
        if (!KeepPlace(id, ImGui.BeginPopupModal(title, ImGuiWindowFlags.AlwaysAutoResize | flags), grows: true)) return false;
        if (ImGui.IsWindowAppearing()) _dialogOpened = ImGui.GetFrameCount();
        else if (DialogPlaces[id].Since == ImGui.GetFrameCount()) MeasureAnew();
        return true;
    }

    public static Vector2 PopupRoom => ImGui.GetMainViewport().WorkSize - ImGui.GetStyle().DisplaySafeAreaPadding * 2f;

    public static bool BeginOptions(string id)
    {
        ImGui.SetNextWindowSizeConstraints(Vector2.Zero, PopupRoom);
        return ImGui.BeginPopup(id, ImGuiWindowFlags.HorizontalScrollbar);
    }

    public const ImGuiWindowFlags BodyScrolls = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;

    private static readonly Dictionary<uint, (Vector2 Size, Vector2 Drawn, Vector2 Room)> Bodies = [];
    private static bool _bodyScrolls;
    private static int _dialogOpened;

    public static bool DialogOpening => ImGui.IsWindowAppearing() && Settling(_dialogOpened);

    public static float BodySeen => _bodyScrolls ? ImGui.GetWindowHeight() - ImGuiP.GetCurrentWindow().ScrollbarSizes.Y : float.MaxValue;

    public static void BeginBody()
    {
        _bodyScrolls = false;
        if (Bodies.TryGetValue(ImGui.GetID("##body"), out var body))
        {
            float bar = ImGui.GetStyle().ScrollbarSize;
            var room = new Vector2(DialogRoom.X + bar, DialogRoom.Y - (ImGuiP.GetCurrentWindow().ContentSize.Y - body.Drawn.Y));
            bool across = body.Size.X > DialogRoom.X, down = body.Size.Y + (across ? bar : 0f) > room.Y;
            var bars = (across ? ImGuiWindowFlags.AlwaysHorizontalScrollbar : 0) | (down ? ImGuiWindowFlags.AlwaysVerticalScrollbar : 0);
            var size = Vector2.Min(body.Size + new Vector2(down ? bar : 0f, across ? bar : 0f), room);
            _bodyScrolls = across || down;
            if (_bodyScrolls) ImGui.BeginChild("##body", size, ImGuiChildFlags.NavFlattened, bars);
            if (body.Room != DialogRoom || MathF.Abs(body.Drawn.X - size.X) >= 1f) MeasureAnew();
        }
        ImGui.BeginGroup();
    }

    public static void EndBody()
    {
        ImGui.EndGroup();
        var size = ImGui.GetItemRectSize();
        var drawn = _bodyScrolls ? ImGui.GetWindowSize() : size;
        if (_bodyScrolls) ImGui.EndChild();
        Remember(ref CollectionsMarshal.GetValueRefOrAddDefault(Bodies, ImGui.GetID("##body"), out _), (size, drawn, DialogRoom));
    }

    private static void MeasureAnew()
    {
        var window = ImGuiP.GetCurrentWindow();
        window.ContentRegionRect.Max.X = window.WorkRect.Max.X = window.DC.CursorPos.X;
        DrawAgain();
    }

    private static float ColumnGap => Whole(Em(0.7f)) * 2f;

    public static int ColumnsFitting(float width, int most) => Math.Clamp((int)((DialogRoom.X + ColumnGap) / (width + ColumnGap)), 1, most);

    public static bool BeginColumns(string id, int count, float width)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(ColumnGap * 0.5f, ImGui.GetStyle().CellPadding.Y));
        bool open = ImGui.BeginTable(id, count, ImGuiTableFlags.SizingFixedFit, new Vector2(count * (width + ColumnGap) - ColumnGap, 0f));
        ImGui.PopStyleVar();
        for (int column = 0; open && column < count; column++) ImGui.TableSetupColumn($"##column_{column}", ImGuiTableColumnFlags.WidthFixed, width);
        return open;
    }

    public static void Heading(string text)
    {
        var style = ImGui.GetStyle();
        ImGui.PushStyleVar(ImGuiStyleVar.SeparatorTextPadding, new Vector2(style.SeparatorTextPadding.X, style.FramePadding.Y));
        GroupTitle(text);
        ImGui.PopStyleVar();
    }

    // Draws the lines beside the title, because ImGui would blur them over three pixels.
    public static void GroupTitle(string title)
    {
        ImGui.PushStyleColor(ImGuiCol.Separator, 0u);
        ImGui.SeparatorText(AsLabel(title));
        ImGui.PopStyleColor();
        var style = ImGui.GetStyle();
        Vector2 min = ImGui.GetItemRectMin(), max = ImGui.GetItemRectMax();
        float y = MathF.Ceiling((min.Y + max.Y) * 0.5f) - 1f, text = min.X + style.SeparatorTextPadding.X, after = text + ImGui.CalcTextSize(title, true).X + style.ItemSpacing.X;
        var dl = ImGui.GetWindowDrawList();
        uint color = ImGui.GetColorU32(ImGuiCol.Separator);
        dl.AddHLine(y, min.X, text - style.ItemSpacing.X, color, style.SeparatorTextBorderSize);
        if (after < max.X) dl.AddHLine(y, after, max.X, color, style.SeparatorTextBorderSize);
    }

    public static Vector2 DialogButton => new(Em(6f), 0f);

    public const int MostListed = 12;
    private const float MessageWidth = 30f;

    public static void DialogList(IReadOnlyList<string> names)
    {
        ImGui.Indent();
        NameLines(names);
        ImGui.Unindent();
    }

    public static void NameLines(IReadOnlyList<string> names)
    {
        foreach (string line in Shortlist(names)) ImGui.TextUnformatted(line);
    }

    public static void ProblemLines(IReadOnlyList<string> problems)
    {
        foreach (string line in Shortlist(problems)) WrappedText(Red, line, Em(MessageWidth));
    }

    public static IEnumerable<string> Shortlist(IReadOnlyList<string> names) =>
        names.Count > MostListed ? names.Take(MostListed).Append($"and {names.Count - MostListed} more") : names;

    public static bool DialogOpen => !ImGuiP.GetTopMostAndVisiblePopupModal().IsNull;

    public static bool AnyPopup => ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup);

    public static bool PopupAbove => ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId);

    public static bool UnderPopup(Vector2 min, Vector2 max)
    {
        var windows = ImGui.GetCurrentContext().Windows;
        for (int i = 0; i < windows.Size; i++)
        {
            var window = windows[i];
            if ((window.Flags & (ImGuiWindowFlags.Popup | ImGuiWindowFlags.Tooltip)) == 0 || !window.Active && !window.WasActive || window.Hidden) continue;
            Vector2 from = window.Pos, to = window.Pos + window.Size;
            if (from.X < max.X && from.Y < max.Y && to.X > min.X && to.Y > min.Y) return true;
        }
        return false;
    }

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
        WrappedText(text, Em(MessageWidth));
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
