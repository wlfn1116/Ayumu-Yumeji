using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static partial class UI
{
    public static float NumberWidth => Em(7f);

    public static float ShortNumberWidth => MathF.Floor(Em(4.5f));

    private static uint _typeInto, _pressed;
    private static double _pressedFrom;

    public static float NumberFits(float width, long least, long most) =>
        MathF.Max(width, MathF.Max(TextWidth(least.ToString()), TextWidth(most.ToString())) + ImGui.GetStyle().FramePadding.X * 2f);

    // ImGui.InputInt turns numbers that don't fit into other ones.
    // While a box shows another number than its value, ImGui calls it changed in every frame.
    public static unsafe bool WholeNumber(string id, ref int value, int least = int.MinValue, int most = int.MaxValue)
    {
        long read = value;
        return ImGui.InputScalar(id, ImGuiDataType.S64, &read, null, null, "%lld") && Changes(ref value, (int)Math.Clamp(read, least, most));
    }

    public static unsafe bool TwoNumbers(string id, ref int first, ref int second, int least, int most)
    {
        long* read = stackalloc long[] { first, second };
        return ImGui.InputScalarN(id, ImGuiDataType.S64, read, 2, null, null, "%lld") &&
               Changes(ref first, (int)Math.Clamp(read[0], least, most)) | Changes(ref second, (int)Math.Clamp(read[1], least, most));
    }

    public static bool Changes(ref int value, int now)
    {
        if (value == now) return false;
        value = now;
        return true;
    }

    public static bool NumberInput(string id, ref int value, string? note, int least = int.MinValue, int most = int.MaxValue)
    {
        BeginNote(note);
        bool typed = WholeNumber(id, ref value, least, most);
        EndNote(note);
        return typed;
    }

    public static void BeginNote(string? note)
    {
        if (note != null) ImGui.PushStyleColor(ImGuiCol.Text, Theme.Beyond);
    }

    public const int LongText = 1 << 16;

    private static readonly TextHistory LongHistory = new();

    public static nuint Room(string label, string value, int more = 1024)
    {
        // ImGui takes the size of a box when it becomes active or takes a new text, and must see the same size in between.
        var context = ImGui.GetCurrentContext();
        return context.ActiveId != 0 && context.InputTextState.ID == context.ActiveId && ImGui.GetID(label) == context.ActiveId && context.InputTextState.WantReloadUserBuf == 0
            ? (nuint)context.InputTextState.BufCapacity : (nuint)(Encoding.UTF8.GetByteCount(value) + more);
    }

    public static bool Input(string label, ref string value, ImGuiInputTextFlags flags = ImGuiInputTextFlags.None)
    {
        value ??= "";
        return ImGui.InputText(label, ref value, Room(label, value), flags);
    }

    public static bool InputLongLine(string label, ref string value) => InputLong(LongHistory, label, ref value, null, LongText, ImGuiInputTextFlags.None);

    public static bool InputLines(string label, ref string value, Vector2 size, ImGuiInputTextFlags flags = ImGuiInputTextFlags.None) =>
        InputLong(LongHistory, label, ref value, size, LongText, flags);

    public static bool InputLong(TextHistory history, string label, ref string value, Vector2? size, int more, ImGuiInputTextFlags flags, ImGuiInputTextCallback? callback = null)
    {
        var window = ImGuiP.GetCurrentWindow().RootWindow;
        if (window.Appearing && window.Flags.HasFlag(ImGuiWindowFlags.Popup)) LongHistory.Clear();
        uint id = ImGui.GetID(label);
        bool writes = (flags & ImGuiInputTextFlags.ReadOnly) == 0, typing = writes && ImGui.GetCurrentContext().ActiveId == id;
        bool moved = typing && StepBack(history, ref value);
        string before = value;
        nuint room = Room(label, value, more);
        flags |= ImGuiInputTextFlags.NoUndoRedo;
        bool typed = size is { } lines ? ImGui.InputTextMultiline(label, ref value, room, lines, flags, callback) : ImGui.InputText(label, ref value, room, flags, callback);
        if (moved) ImGuiP.MarkItemEdited(id);
        if (writes && !typing && ImGui.IsItemActive())
        {
            history.Start(id, before);
            typing = true;
        }
        if (typing) history.Add(value);
        return typed || moved;
    }

    public static void ReplaceLines(string label, ref string value, string now)
    {
        LongHistory.Start(ImGui.GetID(label), value);
        LongHistory.Add(now);
        value = now;
    }

    private static bool StepBack(TextHistory history, ref string value)
    {
        if (!CtrlNotAltGr) return false;
        bool shift = ImGui.GetIO().KeyShift, back = ImGui.IsKeyPressed(ImGuiKey.Z);
        int? cursor = back && !shift ? history.Undo(ref value) : back || !shift && ImGui.IsKeyPressed(ImGuiKey.Y) ? history.Redo(ref value) : null;
        if (cursor is { } at) TakeText(value, at, at);
        return cursor != null;
    }

    public static void TakeText(string text, int from, int to)
    {
        ref var box = ref ImGui.GetCurrentContext().InputTextState;
        (box.WantReloadUserBuf, box.CursorFollow) = (1, 1);
        (box.ReloadSelectionStart, box.ReloadSelectionEnd) = (Encoding.UTF8.GetByteCount(text.AsSpan(0, from)), Encoding.UTF8.GetByteCount(text.AsSpan(0, to)));
    }

    public static float LinesTall(int lines) => ImGui.GetTextLineHeight() * lines + ImGui.GetStyle().FramePadding.Y * 2f;

    public static bool SliderBox(string id, ref int value, int least, int most, float width)
    {
        ImGui.SetNextItemWidth(width - NumberWidth - InnerGap);
        bool moved = SliderInt(Id("##slide", id), ref value, least, most, "");
        ImGui.SameLine(0, InnerGap);
        ImGui.SetNextItemWidth(NumberWidth);
        return WholeNumber(id, ref value) || moved;
    }

    public static bool SliderInt(string label, ref int value, int min, int max, string format = "%d")
    {
        uint id = BeforeTyping(label);
        int before = value;
        bool changed = ImGui.SliderInt(label, ref value, min, max, format);
        if (AfterSlider(id, before) is double back)
        {
            value = (int)back;
            changed = true;
        }
        TypeMenu(id);
        return changed;
    }

    private static uint BeforeTyping(string label)
    {
        uint id = ImGui.GetID(label);
        if (_typeInto == id)
        {
            _typeInto = 0;
            ImGui.SetKeyboardFocusHere();
        }
        return id;
    }

    private static double? AfterSlider(uint id, double before)
    {
        bool twice = ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
        if (ImGui.IsItemActivated() && !twice)
        {
            _pressed = id;
            _pressedFrom = before;
        }
        if (!twice || !ImGui.IsItemHovered()) return null;
        _typeInto = id;
        return _pressed == id ? _pressedFrom : before;
    }

    private static void TypeMenu(uint id)
    {
        if (!ImGui.BeginPopupContextItem()) return;
        if (ImGui.MenuItem("Type in value")) _typeInto = id;
        ImGui.EndPopup();
    }

    public static string FittingHint(params ReadOnlySpan<string> hints) =>
        Fitting(ImGui.CalcItemWidth() - ImGui.GetStyle().FramePadding.X * 2f, hints);

    public static bool FittedCombo(string id, string preview, ImGuiComboFlags flags = ImGuiComboFlags.None)
    {
        float padding = ImGui.GetStyle().FramePadding.X, room = ImGui.CalcItemWidth() - ImGui.GetFrameHeight() - padding;
        string shown = ImGui.CalcTextSize(OneLine(preview)).X <= room ? preview : Fit(preview, room - padding);
        if (ImGui.CalcItemWidth() > PopupRoom.X) ImGui.SetNextWindowSize(new Vector2(PopupRoom.X, 0f));
        if (ImGui.BeginCombo(id, AsLabel(shown), flags)) return true;
        if (!ReferenceEquals(shown, preview) && ImGui.IsItemHovered()) WrappedTooltip(preview);
        return false;
    }

    private const int RowsAboveCurrent = 4;

    public static bool ComboRow(string text, bool current, int id = 0)
    {
        float top = ImGui.GetCursorPosY(), room = DialogRoom.X;
        string shown = text.Length * ImGui.GetFontSize() <= room ? text : Fit(text, room);
        ImGui.PushID(id);
        bool picked = ImGui.Selectable(Id(AsLabel(shown), "###", AsLabel(text)), current);
        ImGui.PopID();
        if (!ReferenceEquals(shown, text) && ImGui.IsItemHovered()) WrappedTooltip(text);
        if (!current || !ImGui.IsWindowAppearing()) return picked;
        ImGui.SetItemDefaultFocus();
        ImGui.SetScrollY(MathF.Max(0f, top - ImGuiP.GetCurrentWindow().WindowPadding.Y - RowsAboveCurrent * ImGui.GetTextLineHeightWithSpacing()));
        return picked;
    }

    public static bool Dropdown(string id, ref int value, string[] names, int first = 0)
    {
        int before = value, at = value - first;
        if (!FittedCombo(id, at >= 0 && at < names.Length ? names[at] : value.ToString(), ImGuiComboFlags.HeightLarge)) return false;
        for (int i = 0; i < names.Length; i++)
            if (ComboRow(names[i], i == at, i)) value = i + first;
        ImGui.EndCombo();
        return value != before;
    }

    public static bool Dropdown(string id, ref int value, ReadOnlySpan<int> values, Func<int, string> name)
    {
        int before = value;
        if (!FittedCombo(id, name(value), ImGuiComboFlags.HeightLarge)) return false;
        foreach (int other in values)
            if (ComboRow(name(other), other == before, other)) value = other;
        ImGui.EndCombo();
        return value != before;
    }

    public static bool Dropdown<T>(string id, ref T value, string[] names) where T : unmanaged, Enum => Dropdown(id, ref Unsafe.As<T, int>(ref value), names);

    public static bool Pick(string id, ref string key, string[] names, string[] keys, float width)
    {
        int at = Math.Max(0, Array.IndexOf(keys, key));
        ImGui.SetNextItemWidth(width);
        if (!Dropdown(id, ref at, names)) return false;
        key = keys[at];
        return true;
    }

    public static float ComboWidth(string[] names)
    {
        float widest = 0f;
        foreach (string name in names) widest = MathF.Max(widest, TextWidth(name));
        return widest + ImGui.GetStyle().FramePadding.X * 2f + ImGui.GetFrameHeight();
    }

    public static string Fitting(float room, params ReadOnlySpan<string> labels)
    {
        foreach (string label in labels)
            if (TextWidth(label) <= room) return label;
        return labels[^1];
    }

    public static bool PlayButton(string id, bool playing)
    {
        float side = ImGui.GetFrameHeight();
        bool clicked = ImGui.Button(id, new Vector2(side, side));
        float inset = MathF.Floor(side * 0.3f), over = MathF.Round(side * 0.04f), tall = side - (inset - over) * 2f;
        Vector2 min = Snap(ImGui.GetItemRectMin()) + new Vector2(inset), tip = min - new Vector2(0f, over);
        uint color = ImGui.GetColorU32(ImGuiCol.Text);
        var dl = ImGui.GetWindowDrawList();
        if (playing) dl.AddRectFilled(min, min + new Vector2(side - inset * 2f), color);
        else dl.AddTriangleFilled(tip, tip + new Vector2(0f, tall), tip + new Vector2(tall * 0.9f, tall * 0.5f), color);
        return clicked;
    }

    public static float ClearButtonSize => ImGui.GetFrameHeight();

    // ImGui pins a label larger than the padded box to its top left, so the padding leaves the label just its own room to keep the glyph centred.
    public static bool GlyphButton(string label, float size)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(0f, MathF.Max(0f, (size - ImGui.GetFontSize()) * 0.5f)));
        bool clicked = ImGui.Button(label, new Vector2(size, size));
        ImGui.PopStyleVar();
        return clicked;
    }

    public static bool ClearButton(string clearId, string clearTooltip, ref string value)
    {
        ImGui.BeginDisabled(string.IsNullOrEmpty(value));
        bool clicked = GlyphButton(clearId, ClearButtonSize);
        if (clicked) value = "";
        bool hovered = HelpHovered();
        ImGui.EndDisabled();
        if (hovered) WrappedTooltip(clearTooltip);
        return clicked;
    }

    public static bool ColorSquare(string label, ref string color)
    {
        var picked = FromHex(color);
        if (!ImGui.ColorEdit3(label, ref picked, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoOptions)) return false;
        color = $"#{(int)MathF.Round(picked.X * 255f):X2}{(int)MathF.Round(picked.Y * 255f):X2}{(int)MathF.Round(picked.Z * 255f):X2}";
        return true;
    }

    public static float BrowseWidth => Glyphs.Width("Browse...", Glyph.Browse);

    public static bool BrowseButton(string id, ref string folder, string? from = null)
    {
        if (!Glyphs.Button(Id("Browse...##", id), Glyph.Browse) || !NativeDialogs.PickFolder(folder.Length > 0 ? folder : from, out string picked)) return false;
        folder = picked;
        return true;
    }

    public static bool FieldButton(string label, float width)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.ButtonTextAlign, new Vector2(0f, 0.5f));
        ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.FrameBg));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGui.GetColorU32(ImGuiCol.FrameBgHovered));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, ImGui.GetColorU32(ImGuiCol.FrameBgActive));
        bool clicked = ImGui.Button(label, new Vector2(width, 0f));
        ImGui.PopStyleColor(3);
        ImGui.PopStyleVar();
        return clicked;
    }

    public static bool AskField(string id, string line, float width)
    {
        float inner = InnerGap;
        ImGui.SetNextItemWidth(width - ButtonWidth("...") - inner);
        Input(id, ref line, ImGuiInputTextFlags.ReadOnly);
        bool ask = DoubleClicked();
        ImGui.SameLine(0, inner);
        return ImGui.Button("...") || ask;
    }
}
