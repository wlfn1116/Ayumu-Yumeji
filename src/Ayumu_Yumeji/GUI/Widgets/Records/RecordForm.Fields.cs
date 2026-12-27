using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class RecordForm
{
    public bool Touched;

    public bool Locked => work.ReadOnly;

    public bool Is2003 => Db.Is2003;

    private readonly ByBytes<short[]> _shorts = new();

    public Bound On(StructDef def, ChunkList record) => new(this, def, record);

    private static FieldDef Field(StructDef def, string key) =>
        def.Field(key) ?? throw new ArgumentException($"{def.Name} has no field called {key}.");

    public int Int(StructDef def, ChunkList c, string key) => LcfValue.Int(c, Field(def, key), Is2003);

    public string Str(StructDef def, ChunkList c, string key) => Text(c, Field(def, key));

    public void Set(StructDef def, ChunkList c, string key, int value)
    {
        if (!Locked) Put(c, Field(def, key), value);
    }

    public void Set(StructDef def, ChunkList c, string key, string value)
    {
        if (!Locked) Put(c, Field(def, key), value);
    }

    private bool Put(ChunkList c, FieldDef f, int value)
    {
        LcfValue.SetInt(c, f, value);
        return Touched = true;
    }

    private bool Put(ChunkList c, FieldDef f, string text)
    {
        LcfValue.SetText(c, f, work.Stored(text), Db.Encoding);
        return Touched = true;
    }

    public short[] Shorts(StructDef def, ChunkList c, string key)
    {
        if (c.Get(Field(def, key).Id) is not { } data) return [];
        if (_shorts.Find(data) is not { } values) _shorts.Put(data, values = LcfIO.Numbers<short>(data));
        return values;
    }

    public void SetShorts(StructDef def, ChunkList c, string key, short[] values)
    {
        if (Locked) return;
        byte[] data = LcfIO.NumberBytes<short>(values);
        c.Set(Field(def, key).Id, data);
        _shorts.Put(data, values);
        Touched = true;
    }

    public static bool OpenRows(string id = "##rows", float name = 0f, float width = 0f) => BeginFacts(id, name, width);

    public static void Row(string label) => FactName(label, framed: true);

    public static void CloseRows() => EndFacts();

    public bool TextBox(StructDef def, ChunkList c, string key, float width = Fill, string? hint = null)
    {
        var f = Field(def, key);
        string was = Text(c, f), text = was;
        ImGui.SetNextItemWidth(width);
        ImGui.BeginDisabled(Locked);
        bool typed = hint == null ? Input(Id("##", key), ref text) : InputHint(Id("##", key), hint, ref text);
        ImGui.EndDisabled();
        if (!typed || work.Stored(text) == was) return false;
        if (hint == null || text.Length > 0) return Put(c, f, text);
        c.Drop(f.Id);
        return Touched = true;
    }

    public bool Number(StructDef def, ChunkList c, string key, int least, int most, float width = 0f)
    {
        var f = Field(def, key);
        int value = LcfValue.Int(c, f, Is2003);
        ImGui.SetNextItemWidth(width != 0f ? width : NumberWidth);
        ImGui.BeginDisabled(Locked);
        bool typed = NumberInput(Id("##", key), ref value, _game!.Runtime.Note(RuntimeLimits.Of(def.Name, key), value), least, most);
        ImGui.EndDisabled();
        return typed && Put(c, f, value);
    }

    public bool Optional(StructDef def, ChunkList c, string key, int least, int most, int usual, string hint)
    {
        var f = Field(def, key);
        int value = LcfValue.Int(c, f, Is2003);
        string text = value == usual ? "" : value.ToString();
        ImGui.SetNextItemWidth(Fill);
        ImGui.BeginDisabled(Locked);
        bool typed = InputHint(Id("##", key), hint, ref text, ImGuiInputTextFlags.CharsDecimal);
        ImGui.EndDisabled();
        if (!typed) return false;
        int to = usual;
        if (text.Length > 0)
        {
            if (!double.TryParse(text, out double parsed)) return false;
            to = (int)Math.Clamp(parsed, least, most);
        }
        return to != value && Put(c, f, to);
    }

    public bool Slider(StructDef def, ChunkList c, string key, int least, int most, float width = Fill, bool past = false)
    {
        var f = Field(def, key);
        int value = LcfValue.Int(c, f, Is2003), shown = value;
        ImGui.SetNextItemWidth(width);
        ImGui.BeginDisabled(Locked);
        bool moved = SliderInt(Id("##", key), ref shown, least, most);
        ImGui.EndDisabled();
        return moved && Changes(ref value, Math.Clamp(shown, least, past ? PlayerLimits.MostInt : most)) && Put(c, f, value);
    }

    public bool Check(StructDef def, ChunkList c, string key, string label)
    {
        var f = Field(def, key);
        bool on = LcfValue.Int(c, f, Is2003) != 0;
        ImGui.BeginDisabled(Locked);
        bool ticked = ImGui.Checkbox(Id(label, "##", key), ref on);
        ImGui.EndDisabled();
        return ticked && Put(c, f, on ? 1 : 0);
    }

    public bool Choice(StructDef def, ChunkList c, string key, string[] labels, float width = Fill, int first = 0)
    {
        var f = Field(def, key);
        int value = LcfValue.Int(c, f, Is2003);
        ImGui.SetNextItemWidth(width);
        ImGui.BeginDisabled(Locked);
        bool picked = Dropdown(Id("##", key), ref value, labels, first);
        ImGui.EndDisabled();
        return picked && Put(c, f, value);
    }

    public bool Radios(StructDef def, ChunkList c, string key, string[] labels, bool down = false, int first = 0)
    {
        var f = Field(def, key);
        int value = LcfValue.Int(c, f, Is2003) - first, to = value;
        ImGui.PushID(f.Id);
        ImGui.BeginDisabled(Locked);
        if (down)
        {
            for (int i = 0; i < labels.Length; i++)
                if (ImGui.RadioButton(labels[i], i == value)) to = i;
        }
        else OptionRow.Radios(labels, ref to);
        ImGui.EndDisabled();
        ImGui.PopID();
        return to != value && Put(c, f, to + first);
    }

    public bool Pick(StructDef def, ChunkList c, string key, float width = Fill, bool none = false)
    {
        var f = Field(def, key);
        int value = LcfValue.Int(c, f, Is2003);
        return Pick(Id("##", key), f.Of, ref value, width, none) && Put(c, f, value);
    }

    public bool Pick(string id, string table, ref int value, float width = Fill, bool none = false)
    {
        ImGui.SetNextItemWidth(width);
        ImGui.BeginDisabled(Locked);
        bool picked = NamePicker.Record(id, ref value, work.Records(table), none ? Words.None : "");
        ImGui.EndDisabled();
        return picked;
    }

    public bool File(StructDef def, ChunkList c, string key)
    {
        var f = Field(def, key);
        string text = Text(c, f);
        ImGui.SetNextItemWidth(Fill);
        ImGui.BeginDisabled(Locked);
        bool named = NamePicker.File(Id("##", key), ref text, work, ResourceUses.FolderOf(def, f, c), Words.None);
        ImGui.EndDisabled();
        return named && Put(c, f, text);
    }

    public bool Sound(StructDef def, ChunkList c, string key)
    {
        var f = Field(def, key);
        var sound = Struct(c.Get(f.Id));
        if (!Sound(key, f.Of, sound, ImGui.GetContentRegionAvail().X)) return false;
        Store(c, f.Id, sound);
        return Touched = true;
    }

    public bool Sound(string key, ref Sound sound, float width, bool music = false)
    {
        var record = sound.ToRecord(Db);
        if (!Sound(key, music ? "Music" : "Sound", record, width)) return false;
        sound = Lcf.Sound.Of(record, Db);
        return true;
    }

    private bool Sound(string key, string folder, ChunkList sound, float width)
    {
        bool changed = false;
        ImGui.SetNextItemWidth(width - ImGui.GetFrameHeight() - InnerGap);
        ImGui.BeginDisabled(Locked);
        if (FittedCombo(Id("##", key), Text(sound, LcfSchema.Struct(folder).Field("name")!), ImGuiComboFlags.HeightLargest))
        {
            changed = SoundList(key, folder, sound);
            ImGui.EndCombo();
        }
        ImGui.EndDisabled();
        ImGui.SameLine(0, InnerGap);
        SoundButton.Draw(work, Id("##play_", key), folder, Lcf.Sound.Of(sound, Db), _game!);
        return changed;
    }

    private bool SoundList(string key, string folder, ChunkList sound)
    {
        var parts = LcfSchema.Struct(folder);
        var file = parts.Field("name")!;
        string name = Text(sound, file);
        bool changed = false;
        ImGui.PushID(key);
        foreach (var part in parts.Fields)
        {
            if (part.Kind != FieldKind.Number) continue;
            InlineLabel(Gray, part.Label, InnerGap);
            int value = LcfValue.Int(sound, part, Is2003);
            ImGui.SetNextItemWidth(ShortNumberWidth);
            var (least, most) = PlayerLimits.OfSound(part.Key);
            if (WholeNumber(Id("##", part.Key), ref value, least, most))
            {
                LcfValue.SetInt(sound, part, value);
                changed = true;
            }
            ImGui.SameLine();
        }
        SoundButton.Draw(work, "##play", folder, Lcf.Sound.Of(sound, Db), _game!);
        if (NamePicker.FileInside(ref name, work, folder, Words.Silence))
        {
            LcfValue.SetText(sound, file, work.Stored(name), Db.Encoding);
            changed = true;
        }
        ImGui.PopID();
        return changed;
    }

    public bool RankList(StructDef def, ChunkList c, string key, float height)
    {
        var f = Field(def, key);
        var names = work.Records(f.Index);
        int count = names.Count, change = -1, to = 0, usual = RecordFields.UsualRank(f);
        int[] ranks = LcfValue.Numbers(c, f);
        var style = ImGui.GetStyle();
        ImGui.BeginChild(Id("##", key), new Vector2(0f, height), ImGuiChildFlags.Borders);
        ImGui.BeginDisabled(Locked);
        float letter = TextWidth("A") + style.ItemSpacing.X, left = ImGui.GetCursorPosX();
        float line = ImGui.GetTextLineHeightWithSpacing();
        var (columns, rows, width) = Flow(names, letter, line);
        foreach (var (i, column) in Flowed(count, columns, rows, left, width, line))
        {
            int rank = i < ranks.Length ? Math.Clamp(ranks[i], 0, 4) : usual;
            ImGui.PushID(i);
            if (ImGui.Selectable("##rank", false, ImGuiSelectableFlags.AllowOverlap, new Vector2(width - style.ItemSpacing.X, 0f)))
                (change, to) = (i, (rank + (ImGui.GetIO().KeyShift && EnterKey() ? 4 : 1)) % 5);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) (change, to) = (i, (rank + 4) % 5);
            ImGui.SameLine(left + column * width);
            ColoredText(rank == usual ? Gray : Theme.Mark, RecordFields.Ranks[rank]);
            ImGui.SameLine(left + column * width + letter);
            TextFitted(names.Name(i + 1));
            ImGui.PopID();
        }
        ImGui.EndDisabled();
        ImGui.EndChild();
        if (change < 0) return false;
        var all = new int[Math.Max(count, ranks.Length)];
        System.Array.Fill(all, usual);
        ranks.CopyTo(all, 0);
        all[change] = to;
        LcfValue.SetNumbers(c, f, all.AsSpan().TrimEnd(usual));
        return Touched = true;
    }

    internal static (int Columns, int Rows, float Width) Flow(RecordNames names, float before, float line)
    {
        Vector2 room = ImGui.GetContentRegionAvail();
        float bar = ImGui.GetStyle().ScrollbarSize, whole = room.X + (ImGuiP.GetCurrentWindow().ScrollbarY ? bar : 0f);
        int count = names.Count, fit = Math.Max(1, (int)(room.Y / line));
        var flow = In(whole);
        return flow.Rows * line - ImGui.GetStyle().ItemSpacing.Y > room.Y ? In(whole - bar) : flow;

        (int Columns, int Rows, float Width) In(float width)
        {
            int most = Math.Max(1, (int)(width / (before + names.Widest + Em(1.5f)))), columns = Math.Clamp((count + fit - 1) / fit, 1, most);
            return (columns, Math.Max(1, (count + columns - 1) / columns), MathF.Floor(width / columns));
        }
    }

    internal static IEnumerable<(int Index, int Column)> Flowed(int count, int columns, int rows, float left, float width, float line)
    {
        foreach (int row in VisibleRows(rows, line))
            for (int column = 0; column < columns && column * rows + row < count; column++)
            {
                if (column > 0) ImGui.SameLine(left + column * width);
                yield return (column * rows + row, column);
            }
    }

    public bool Checks(StructDef def, ChunkList c, string key, float height)
    {
        var f = Field(def, key);
        var names = work.Records(f.Index);
        int count = names.Count, change = -1;
        var bits = c.Get(f.Id) is { } stored ? stored.Span : default;
        ImGui.BeginChild(Id("##", key), new Vector2(0f, height), ImGuiChildFlags.Borders);
        ImGui.BeginDisabled(Locked);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 1f));
        float left = ImGui.GetCursorPosX();
        float line = ImGui.GetFrameHeightWithSpacing();
        var (columns, rows, width) = Flow(names, ImGui.GetFrameHeight() + InnerGap, line);
        foreach (var (i, _) in Flowed(count, columns, rows, left, width, line))
        {
            bool on = i < bits.Length && bits[i] != 0;
            ImGui.PushID(i);
            if (ImGui.Checkbox(AsLabel(names.Name(i + 1)), ref on)) change = i;
            ImGui.PopID();
        }
        ImGui.PopStyleVar();
        ImGui.EndDisabled();
        ImGui.EndChild();
        if (change >= 0) Flip(c, f, bits, count, change, missing: 0);
        return change >= 0;
    }

    public void Flip(ChunkList c, FieldDef f, ReadOnlySpan<byte> bits, int count, int change, int missing)
    {
        var all = new int[Math.Max(count, bits.Length)];
        System.Array.Fill(all, missing);
        for (int i = 0; i < bits.Length; i++) all[i] = bits[i];
        all[change] = all[change] != 0 ? 0 : 1;
        LcfValue.SetNumbers(c, f, missing == 0 ? all.AsSpan().TrimEnd(0) : all);
        Touched = true;
    }

    public SortedDictionary<int, ChunkList> Records(StructDef def, ChunkList c, string key) => Array(c.Get(Field(def, key).Id));

    public void StoreRecords(StructDef def, ChunkList c, string key, SortedDictionary<int, ChunkList> records)
    {
        if (Locked) return;
        Store(c, Field(def, key).Id, records);
        Touched = true;
    }

    public ChunkList Nested(StructDef def, ChunkList c, string key) => Struct(c.Get(Field(def, key).Id));

    public void StoreNested(StructDef def, ChunkList c, string key, ChunkList nested)
    {
        if (Locked) return;
        Store(c, Field(def, key).Id, nested);
        Touched = true;
    }

    public static int AddRecord(SortedDictionary<int, ChunkList> records) => Add(records);

    public static bool RemoveRecord(SortedDictionary<int, ChunkList> records, int id) => Remove(records, id);
}
