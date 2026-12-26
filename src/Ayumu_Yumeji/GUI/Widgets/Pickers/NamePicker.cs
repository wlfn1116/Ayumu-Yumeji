using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class NamePicker
{
    private static string _filter = "", _applied = "\0";
    private static readonly List<int> Rows = [];
    private static readonly RowKeys Keys = new();
    private static int _shown = -1;

    private static bool Begin(string id, string preview, string? note = null)
    {
        BeginNote(note);
        bool open = FittedCombo(id, preview, ImGuiComboFlags.HeightLargest);
        EndNote(note);
        return open;
    }

    private static int List(int count, Func<int, string> label, int current, Func<int, Texture?>? picture = null, int first = 1, int most = 0, int around = -1, Func<int, bool>? offers = null)
    {
        var style = ImGui.GetStyle();
        float rowHeight = ImGui.GetTextLineHeightWithSpacing();
        float width = picture == null ? MathF.Max(ImGui.GetContentRegionAvail().X, Em(20f)) : Em(20f);
        float pictureWidth = MathF.Min(Whole(Em(28.5f)), MathF.Max(0f, MathF.Floor(DialogRoom.X - width - style.ItemSpacing.X)));
        ImGui.SetNextItemWidth(picture == null ? width : width + style.ItemSpacing.X + pictureWidth);
        if (ImGui.IsWindowAppearing()) (_filter, _applied, _shown) = ("", "\0", current);
        FilterBox("##filter", "Filter by name or number", ref _filter);
        bool entered = EnterPressed();
        bool intoRows = ImGui.IsItemFocused() && ImGui.GetCurrentContext().NavMoveDir == ImGuiDir.Down;
        if (intoRows) ImGuiP.NavMoveRequestCancel();
        string filter = _filter.Trim();
        if (filter != _applied)
        {
            _applied = filter;
            Rows.Clear();
            if (int.TryParse(filter, out int typed) && typed >= count + first && typed <= most) Rows.Add(typed - first);
            for (int i = 0; i < count; i++)
                if (offers?.Invoke(i) != false && (filter.Length == 0 || label(i).Contains(filter, StringComparison.OrdinalIgnoreCase))) Rows.Add(i);
            if (!Rows.Contains(_shown)) _shown = Rows.Count > 0 ? Rows[0] : -1;
        }

        int picked = entered && filter.Length > 0 && Rows.Count > 0 ? Rows[0] : -1;
        float height = rowHeight * (picture == null ? Math.Clamp(Rows.Count, 1, 14) : 14);
        BeginRowChild("##rows", width: width, height: height, child: ImGuiChildFlags.NavFlattened);
        if (Rows.Count == 0) ColoredText(Gray, "Nothing matches.");
        Keys.Begin(Rows.Count, row => label(Rows[row]), () => Math.Max(0, Rows.IndexOf(around >= 0 ? around : current)));
        if (intoRows && Rows.Count > 0) Keys.Jump(Math.Max(0, Rows.IndexOf(current)));
        foreach (int row in VisibleRows(Rows.Count, rowHeight, Keys.Shown))
        {
            int i = Rows[row];
            ImGui.PushID(i);
            if (ImGui.Selectable("##row", i == current) || EnterOnItem()) picked = i;
            Keys.Row(row);
            if (ImGui.IsItemHovered() || ImGui.IsItemFocused()) _shown = i;
            ImGui.SameLine(0, 0);
            TextFitted(label(i));
            ImGui.PopID();
        }
        Keys.Center(0, rowHeight);
        EndRowChild();
        if (picture != null)
        {
            ImGui.SameLine();
            Vector2 at = ImGui.GetCursorScreenPos(), box = new(pictureWidth, height);
            ImGui.Dummy(box);
            var dl = ImGui.GetWindowDrawList();
            dl.AddRectFilled(at, at + box, ImGui.GetColorU32(ImGuiCol.FrameBg));
            if (_shown >= 0 && _shown < count && picture(_shown) is { } texture) Previews.DrawFitted(dl, texture, at, box);
        }
        if (picked >= 0)
        {
            PickedAt = ImGui.GetFrameCount();
            ImGui.CloseCurrentPopup();
        }
        return picked;
    }

    public static int PickedAt { get; private set; } = -10;

    private static int Listed(RecordNames names, int current, string zero, Func<int, Texture?>? picture = null, Func<int, bool>? offers = null)
    {
        int none = zero.Length > 0 ? 1 : 0, first = 1 - none;
        return List(names.Offered + none, row => row < none ? zero : names.Line(row + first), current,
                    picture == null ? null : row => row < none ? null : picture(row + first), first, names.Most, offers: offers == null ? null : row => row < none || offers(row + first));
    }

    private static int Listed(RecordNames names, List<int> ids, int current, string zero)
    {
        int none = zero.Length > 0 ? 1 : 0;
        return List(ids.Count + none, row => row < none ? zero : names.Line(ids[row - none]), current);
    }

    public static int Inside(RecordNames names) => Listed(names, -1, "") + 1;

    public static int Inside(RecordNames names, List<int> ids) => Listed(names, ids, -1, "") is >= 0 and var row ? ids[row] : 0;

    public static int Pick(string id, string preview, int count, Func<int, string> label, int current, int around = -1)
    {
        if (!Begin(id, preview)) return -1;
        int picked = List(count, label, current, around: around);
        ImGui.EndCombo();
        return picked;
    }

    public static bool Record(string id, ref int value, RecordNames names, string zero = "", bool needed = false, Func<int, bool>? offers = null)
    {
        if (!Begin(id, names.Shown(value, zero))) return false;
        int least = zero.Length > 0 && !needed ? 0 : 1, picked = Listed(names, Math.Max(value, 0) - least, least == 0 ? zero : "", offers: offers);
        ImGui.EndCombo();
        if (picked < 0 || picked + least == value) return false;
        value = picked + least;
        return true;
    }

    public static bool Among(string id, ref int value, RecordNames names, List<int> ids, string zero = Words.None)
    {
        if (!Begin(id, names.Shown(value, zero))) return false;
        int none = zero.Length > 0 ? 1 : 0;
        int current = value <= 0 ? none - 1 : ids.IndexOf(value) is var at and >= 0 ? at + none : -1, picked = Listed(names, ids, current, zero);
        ImGui.EndCombo();
        if (picked < 0 || picked == current) return false;
        value = picked < none ? 0 : ids[picked - none];
        return true;
    }

    public static bool Number(string id, ref int value, RecordNames names, float width, Func<int, Texture?>? picture = null, string zero = "")
    {
        ImGui.PushID(id);
        int before = value, least = zero.Length > 0 ? 0 : 1;
        float inner = InnerGap;
        var row = new OptionRow(inner);
        row.Place(NumberWidth);
        ImGui.SetNextItemWidth(NumberWidth);
        WholeNumber("##number", ref value, least, Math.Max(1, names.Most));
        if (width > 0f) ImGui.SameLine(0, inner);
        else row.Place(NumberWidth - width);
        ImGui.SetNextItemWidth(width);
        if (Begin("##name", value == 0 && least == 0 ? zero : names.Name(value)))
        {
            int picked = Listed(names, value - least, zero, picture);
            if (picked >= 0) value = picked + least;
            ImGui.EndCombo();
        }
        ImGui.PopID();
        return value != before;
    }

    private static bool Silent(string folder, string name) => name.Length == 0 || name == Words.Silence && Resources.IsSound(folder);

    public static bool File(string id, ref string value, Workspace work, string folder, string none, string? note = null)
    {
        if (!Begin(id, Silent(folder, value) ? none : value, note)) return false;
        bool picked = FileInside(ref value, work, folder, none);
        ImGui.EndCombo();
        return picked;
    }

    public static bool FileInside(ref string value, Workspace work, string folder, string none)
    {
        var game = work.Game!;
        var names = game.FileNames(folder, fresh: ImGui.IsWindowAppearing());
        string now = value;
        int current = Silent(folder, now) ? 0 : names.FindIndex(name => string.Equals(name, now, StringComparison.OrdinalIgnoreCase)) is var at and >= 0 ? at + 1 : -1;
        int picked = List(names.Count + 1, row => row == 0 ? none : names.Label(names[row - 1]), current,
                          Resources.IsSound(folder) ? null : row => row == 0 ? null : work.Previews.Get(game, folder, names[row - 1]));
        if (picked < 0 || picked == current) return false;
        value = picked > 0 ? names[picked - 1] : none == Words.Silence ? none : "";
        return true;
    }
}
