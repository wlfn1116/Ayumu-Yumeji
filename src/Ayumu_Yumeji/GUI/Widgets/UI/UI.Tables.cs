using System.Globalization;
using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static partial class UI
{
    public static void NumberColumn(int most) => TextColumn("No.", TextWidth(most.ToString("0000")));

    public static string NumberedTable(string id, int most) => most < 10000 ? id : Id(id, most.ToString().Length.ToString());

    public const ImGuiTableFlags Grid = ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.BordersInnerV |
                                        ImGuiTableFlags.Resizable | ImGuiTableFlags.SizingFixedFit;

    public static float GridRow => ImGui.GetFrameHeight() + ImGui.GetStyle().CellPadding.Y * 2f;

    public static float GridTextRow => ImGui.GetTextLineHeight() + ImGui.GetStyle().CellPadding.Y * 2f;

    public static float GridTall(int rows) => GridTextRow + rows * GridRow + 2f;

    // ImGui draws the column lines half a pixel past the table's bottom, and for scrolling tables in a separate window on top,
    // so the outline is drawn here after the table, one pixel taller.
    public static void EndGrid()
    {
        var rows = ImGui.GetWindowDrawList();
        ImGui.EndTable();
        Vector2 min = ImGui.GetItemRectMin(), max = ImGui.GetItemRectMax() + new Vector2(0f, 1f);
        var clip = ImGuiP.GetCurrentWindow().ClipRect;
        if (max.Y > clip.Max.Y && max.Y <= clip.Max.Y + 1.5f) max.Y = clip.Max.Y;
        rows.PushClipRect(Vector2.Max(min, clip.Min), Vector2.Min(max, clip.Max), false);
        rows.AddOutline(min, max, ImGui.GetColorU32(ImGuiCol.TableBorderStrong));
        rows.PopClipRect();
    }

    private static readonly Dictionary<string, float> ColumnLeasts = [];

    public static void TextColumn(string label, float widest, ImGuiTableColumnFlags flags = ImGuiTableColumnFlags.None, float least = 0f)
    {
        ImGui.TableSetupColumn(label, flags | ImGuiTableColumnFlags.WidthFixed, MathF.Max(widest, HeaderWidth(label)));
        if (least > 0f) ColumnLeasts[label] = least;
    }

    public static float HeaderWidth(string label) => TextWidth(label) is var text and > 0f ? text + SortRoom : 0f;

    public static void ControlColumn(string label, float width, bool stretch = false, float weight = 0f, ImGuiTableColumnFlags flags = ImGuiTableColumnFlags.None)
    {
        ImGui.TableSetupColumn(label, flags | (stretch ? ImGuiTableColumnFlags.WidthStretch : ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize),
                               stretch ? weight : MathF.Max(width, HeaderWidth(label)));
        if (stretch) ColumnLeasts[label] = width;
    }

    private static readonly Dictionary<(uint Table, int Column), (float Wanted, float Shown, float Font)> CutColumns = [];

    private static unsafe ImGuiTableColumnPtr TableColumn(ImGuiTablePtr table, int column) => table.Columns.Data + column;

    // ImGui gives new columns their widths only when it lays the table out, which is after HeadersRow has fitted them.
    private static void SetUpNewColumns(ImGuiTablePtr table)
    {
        if (!table.IsReconcileMode) return;
        ImGuiP.TableReconcileColumns(table);
        for (int i = 0; i < table.ColumnsCount; i++)
            if (TableColumn(table, i) is { IsJustCreated: true } column)
                ImGuiP.TableInitColumnDefaults(table, column, (ImGuiTableColumnFlags)ImGuiTableFlags.Resizable);
    }

    private static int DraggedBorder(ImGuiTablePtr table)
    {
        uint active = ImGuiP.GetActiveID();
        for (int i = 0; active != 0 && i < table.ColumnsCount; i++)
            if (active == ImGuiP.TableGetColumnResizeID(table, i, 0)) return i;
        return -1;
    }

    private static void Uncut(ImGuiTablePtr table, Span<float> wanted)
    {
        bool dragging = DraggedBorder(table) >= 0;
        for (int i = 0; i < wanted.Length; i++)
        {
            var column = TableColumn(table, i);
            if (CutColumns.Remove((table.ID, i), out var cut) && !dragging && ImGui.GetFontSize() / cut.Font is var scale && column.WidthRequest == cut.Shown * scale)
                column.WidthRequest = cut.Wanted * scale;
            wanted[i] = column.WidthRequest;
        }
    }

    public static void HeadersRow(string? sort = null)
    {
        var table = ImGuiP.GetCurrentTable();
        SetUpNewColumns(table);
        int count = table.ColumnsCount;
        Span<float> wanted = stackalloc float[count];
        Uncut(table, wanted);
        // table.MinColumnWidth is still 0 before the table's first layout.
        float narrowest = MathF.Max(1f, ImGui.GetStyle().FramePadding.X);
        Span<float> least = stackalloc float[count];
        float room = table.WorkRect.Max.X - table.WorkRect.Min.X - table.OuterPaddingX * 2f - (table.CellSpacingX1 + table.CellSpacingX2) * (count - 1) -
                     table.CellPaddingX * 2f * count, over = -room;
        for (int i = 0; i < count; i++)
        {
            if ((ImGui.TableGetColumnFlags(i) & ImGuiTableColumnFlags.WidthStretch) != 0)
                least[i] = MathF.Ceiling(MathF.Max(ColumnLeasts.Count > 0 ? ColumnLeasts.GetValueOrDefault(ImGui.TableGetColumnNameS(i)) : 0f, narrowest));
            over += least[i] > 0f ? least[i] : MathF.Max(TableColumn(table, i).WidthRequest, 0f);
        }
        foreach (bool toLeast in (ReadOnlySpan<bool>)[true, false])
            for (int i = count - 1; i >= 0 && over > 0f; i--)
            {
                if (least[i] > 0f || (ImGui.TableGetColumnFlags(i) & ImGuiTableColumnFlags.NoResize) != 0) continue;
                var column = TableColumn(table, i);
                float floor = toLeast && ColumnLeasts.Count > 0 ? ColumnLeasts.GetValueOrDefault(ImGui.TableGetColumnNameS(i)) : 0f;
                float cut = MathF.Min(over, column.WidthRequest - MathF.Max(floor, narrowest));
                if (cut <= 0f) continue;
                column.WidthRequest -= cut;
                if (column.IsJustCreated) column.InitStretchWeightOrWidth = column.WidthRequest;
                CutColumns[(table.ID, i)] = (wanted[i], column.WidthRequest, ImGui.GetFontSize());
                over -= cut;
            }
        ColumnLeasts.Clear();
        for (int i = 0; i < count; i++)
            if (least[i] == 0f) room -= MathF.Max(TableColumn(table, i).WidthRequest, 0f);
        Hold(table, least, room);
        Span<float> kept = stackalloc float[count * 2];
        bool pinned = Pin(table, least, room, kept);
        Headers(table, sort);
        if (pinned) Unpin(table, least, kept);
    }

    public static void StartAtTop<T>(ref T listed, T now)
    {
        if (EqualityComparer<T>.Default.Equals(listed, now)) return;
        listed = now;
        ImGui.SetScrollY(0f);
    }

    public static Dictionary<string, (string Column, bool Down)> Sorts { get; set; } = [];

    public static readonly StringComparer Natural = StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);

    public static Comparison<int> ByText(int count, Func<int, string> text)
    {
        var texts = new string[count];
        for (int i = 0; i < count; i++) texts[i] = text(i);
        return (a, b) => Natural.Compare(texts[a], texts[b]);
    }

    private sealed class Order
    {
        public string? Clicked;
        public (string Column, bool Down)? By;
        public bool Waiting;
        public object? Built, Shown;
        public readonly HashSet<string> Columns = [];
    }

    private static readonly Dictionary<string, Order> Orders = [];

    public static void ForgetRows()
    {
        foreach (var order in Orders.Values) (order.Built, order.Shown) = (null, null);
    }

    public static void HeadersRow<T>(string sort, List<T> rows, bool fresh, Func<string, Comparison<T>?> compare)
    {
        HeadersRow(sort);
        var order = Orders[sort];
        var by = Sorts.TryGetValue(sort, out var wanted) && order.Columns.Contains(wanted.Column) ? wanted : ((string Column, bool Down)?)null;
        if (order.Built is not List<T> built || order.Shown is not List<T> shown)
        {
            (order.Built, order.Shown) = (built = [], shown = []);
            fresh = true;
        }
        bool editing = ImGui.IsAnyItemActive();
        fresh |= !rows.SequenceEqual(shown);
        if (fresh)
        {
            built.Clear();
            built.AddRange(rows);
            if (by != null && by == order.By && editing && rows.Count == shown.Count && new HashSet<T>(shown).SetEquals(rows))
            {
                rows.Clear();
                rows.AddRange(shown);
                order.Waiting = true;
                return;
            }
        }
        else if (by == order.By && (!order.Waiting || editing)) return;
        (order.By, order.Waiting) = (by, false);
        rows.Clear();
        rows.AddRange(built);
        if (by is { } sorted && compare(sorted.Column) is { } compared) Stable(rows, compared, sorted.Down);
        shown.Clear();
        shown.AddRange(rows);
    }

    public static List<int> Sorted(string sort, int count, Func<string, Comparison<int>?> compare)
    {
        var rows = new List<int>(count);
        for (int i = 0; i < count; i++) rows.Add(i);
        if (Sorts.TryGetValue(sort, out var by) && compare(by.Column) is { } compared) Stable(rows, compared, by.Down);
        return rows;
    }

    private static void Stable<T>(List<T> rows, Comparison<T> compare, bool down)
    {
        var placed = new (T Row, int At)[rows.Count];
        for (int i = 0; i < placed.Length; i++) placed[i] = (rows[i], i);
        Array.Sort(placed, (a, b) => compare(a.Row, b.Row) is var c and not 0 ? down ? -c : c : a.At.CompareTo(b.At));
        for (int i = 0; i < placed.Length; i++) rows[i] = placed[i].Row;
    }

    private static void Headers(ImGuiTablePtr table, string? sort)
    {
        var order = sort == null ? null : Orders.TryGetValue(sort, out var kept) ? kept : Orders[sort] = new Order();
        if (order?.Clicked is { } clicked)
        {
            order.Clicked = null;
            if (!Sorts.TryGetValue(sort!, out var now) || now.Column != clicked) Sorts[sort!] = (clicked, false);
            else if (!now.Down) Sorts[sort!] = (clicked, true);
            else Sorts.Remove(sort!);
        }
        order?.Columns.Clear();
        var by = sort != null && Sorts.TryGetValue(sort, out var chosen) ? chosen : default;
        float height = ImGuiP.TableGetHeaderRowHeight(), room = SortRoom;
        ImGui.TableNextRow(ImGuiTableRowFlags.Headers, height);
        float top = ImGui.GetCursorScreenPos().Y;
        uint plain = ImGui.GetColorU32(ImGuiCol.TableHeaderBg);
        int count = table.ColumnsCount;
        for (int i = 0; i < count; i++)
        {
            if (!ImGui.TableSetColumnIndex(i)) continue;
            var flags = ImGui.TableGetColumnFlags(i);
            string label = (flags & ImGuiTableColumnFlags.NoHeaderLabel) != 0 ? "" : ImGui.TableGetColumnNameS(i);
            ImGui.PushID(i);
            if (order == null || (flags & ImGuiTableColumnFlags.NoSort) != 0 || TextWidth(label) == 0f)
            {
                ImGui.PushStyleColor(ImGuiCol.HeaderHovered, plain);
                ImGui.PushStyleColor(ImGuiCol.HeaderActive, plain);
                ImGui.TableHeader(label);
                ImGui.PopStyleColor(2);
                ImGui.PopID();
                continue;
            }
            float x = ImGui.GetCursorScreenPos().X;
            string shown = Fit(label, ImGui.GetContentRegionAvail().X - (by.Column == label ? room : 0f));
            ImGui.TableHeader(Id(shown, "###", label));
            var column = TableColumn(table, i);
            column.ContentMaxXHeadersIdeal = MathF.Max(column.ContentMaxXHeadersIdeal, x + TextWidth(label) + room);
            var source = ImGui.GetCurrentContext().ActiveIdSource;
            if (ImGui.IsItemDeactivated() && source == ImGuiInputSource.Mouse && MouseOver() || ImGui.IsItemActivated() && source != ImGuiInputSource.Mouse)
                order.Clicked = label;
            if (!ReferenceEquals(shown, label) && ImGui.IsItemHovered()) WrappedTooltip(label);
            order.Columns.Add(label);
            if (by.Column == label) SortArrow(by.Down);
            ImGui.PopID();
        }
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Right) && ImGui.TableGetHoveredColumn() == count && ImGui.GetMousePos().Y is var y && y >= top && y < top + height)
            ImGuiP.TableOpenContextMenu(count);
    }

    private static int ArrowSide => (int)MathF.Round(ImGui.GetFontSize() * 0.25f) * 2 + 1;

    private static float SortRoom => InnerGap + ArrowSide;

    private static void SortArrow(bool down)
    {
        Vector2 min = ImGui.GetItemRectMin(), max = ImGui.GetItemRectMax();
        int side = ArrowSide, rows = side / 2 + 1;
        float left = Whole(max.X - ImGui.GetStyle().CellPadding.X) - side, top = Whole((min.Y + max.Y - rows) * 0.5f);
        var draw = ImGui.GetWindowDrawList();
        uint color = ImGui.GetColorU32(ImGuiCol.Text);
        for (int row = 0; row < rows; row++)
        {
            int inset = down ? row : rows - 1 - row;
            draw.AddRectFilled(new Vector2(left + inset, top + row), new Vector2(left + side - inset, top + row + 1), color);
        }
    }

    private static void Hold(ImGuiTablePtr table, ReadOnlySpan<float> least, float room)
    {
        int count = least.Length, dragged = DraggedBorder(table);
        float total = 0f;
        for (int i = 0; i < count; i++)
        {
            if (least[i] == 0f) continue;
            var column = TableColumn(table, i);
            if ((ImGui.TableGetColumnFlags(i) & ImGuiTableColumnFlags.NoResize) != 0 && column.StretchWeight > 0f)
                column.InitStretchWeightOrWidth = column.StretchWeight;
            total += column.StretchWeight > 0f ? column.StretchWeight : column.InitStretchWeightOrWidth;
        }
        int next = dragged + 1;
        while (next < count && (ImGui.TableGetColumnFlags(next) & ImGuiTableColumnFlags.IsEnabled) == 0) next++;
        if (dragged < 0 || next >= count || least[dragged] == 0f || least[next] == 0f || room <= 0f) return;
        var (left, right) = (TableColumn(table, dragged), TableColumn(table, next));
        float pair = left.StretchWeight + right.StretchWeight, unit = total / room, leftLeast = least[dragged] * unit, rightLeast = least[next] * unit;
        if (left.StretchWeight <= 0f || right.StretchWeight <= 0f || pair - leftLeast < rightLeast) return;
        right.StretchWeight = Math.Clamp(right.StretchWeight, rightLeast, pair - leftLeast);
        left.StretchWeight = pair - right.StretchWeight;
        foreach (var column in (ReadOnlySpan<ImGuiTableColumnPtr>)[left, right])
            if ((column.Flags & ImGuiTableColumnFlags.NoResize) != 0) column.InitStretchWeightOrWidth = column.StretchWeight;
    }

    private static bool Pin(ImGuiTablePtr table, ReadOnlySpan<float> least, float room, Span<float> kept)
    {
        int count = least.Length;
        Span<float> weight = stackalloc float[count];
        Span<bool> held = stackalloc bool[count];
        float total = 0f;
        for (int i = 0; i < count; i++)
        {
            if (least[i] == 0f) continue;
            var column = TableColumn(table, i);
            bool own = column.StretchWeight > 0f && (ImGui.TableGetColumnFlags(i) & ImGuiTableColumnFlags.NoResize) == 0;
            total += weight[i] = own ? column.StretchWeight : column.InitStretchWeightOrWidth > 0f ? column.InitStretchWeightOrWidth : 1f;
        }
        float free = room, loose = total;
        bool any = false;
        for (bool again = true; again && loose > 0f;)
        {
            again = false;
            for (int i = 0; i < count; i++)
                if (least[i] > 0f && !held[i] && free * weight[i] / loose < least[i])
                {
                    (held[i], again, any) = (true, true, true);
                    (free, loose) = (free - least[i], loose - weight[i]);
                }
        }
        if (!any) return false;
        float shared = 0f;
        for (int i = 0; i < count; i++)
            if (least[i] > 0f) shared += weight[i] = held[i] ? least[i] : MathF.Max(free, 0f) * weight[i] / loose;
        for (int i = 0; i < count; i++)
        {
            if (least[i] == 0f) continue;
            var column = TableColumn(table, i);
            (kept[i * 2], kept[i * 2 + 1]) = (column.StretchWeight, column.InitStretchWeightOrWidth);
            column.StretchWeight = column.InitStretchWeightOrWidth = MathF.Max(weight[i] * total / shared, 1e-3f);
        }
        return true;
    }

    private static void Unpin(ImGuiTablePtr table, ReadOnlySpan<float> least, ReadOnlySpan<float> kept)
    {
        for (int i = 0; i < least.Length; i++)
        {
            if (least[i] == 0f) continue;
            var column = TableColumn(table, i);
            (column.StretchWeight, column.InitStretchWeightOrWidth) = (kept[i * 2], kept[i * 2 + 1]);
        }
    }

    // ImGui's selectable highlight stops short of a table row's edges, more so in rows a box or button makes taller.
    // framed aligns the label like a box's text, and overlap lets controls drawn later in the row take the mouse.
    public static bool RowSelectable(string label, bool selected = false, bool framed = false, bool overlap = false, float tall = 0f)
    {
        var style = ImGui.GetStyle();
        if (framed) ImGui.AlignTextToFramePadding();
        float inner = framed ? style.FramePadding.Y : 0f;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(style.ItemSpacing.X, (style.CellPadding.Y + inner) * 2f));
        ImGui.PushStyleColor(ImGuiCol.Header, 0u);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, 0u);
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, 0u);
        bool clicked = ImGui.Selectable(label, selected,
            ImGuiSelectableFlags.SpanAllColumns | (overlap ? ImGuiSelectableFlags.AllowOverlap : ImGuiSelectableFlags.None), new Vector2(0f, MathF.Max(0f, tall - inner * 2f)));
        ImGui.PopStyleColor(3);
        ImGui.PopStyleVar();
        bool hovered = ImGui.IsItemHovered();
        if (selected || hovered)
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1,
                ImGui.GetColorU32(hovered && ImGui.IsItemActive() ? ImGuiCol.HeaderActive : hovered ? ImGuiCol.HeaderHovered : ImGuiCol.Header));
        return clicked;
    }

    public static bool ShiftedOnto()
    {
        var context = ImGui.GetCurrentContext();
        return context.NavJustMovedToId == ImGui.GetItemID() && (context.NavJustMovedToKeyMods & (int)ImGuiKey.ModShift) != 0;
    }

    public static void FocusRow()
    {
        ImGuiP.ClearActiveID();
        ImGuiP.SetFocusID(ImGui.GetItemID(), ImGuiP.GetCurrentWindow());
        ImGuiP.ScrollToItem(ImGuiScrollFlags.None);
        ImGui.SetNavCursorVisible(true);
    }

    public static bool RowDoubleClicked() => DoubleClicked() && ImGui.GetCurrentContext().HoveredIdPreviousFrame == ImGui.GetItemID();
}
