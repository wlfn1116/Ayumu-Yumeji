using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private void DrawTroopPages(Bound troop, string[] enemies, long path)
    {
        var def = LcfSchema.Struct("TroopPage");
        var pages = troop.Records("pages");
        bool was = _form.Touched;
        ChunkList? first = pages.Count == 0 ? [] : null;
        int picked = _troopPage.Path == path ? _troopPage.Number : 0;
        bool changed = DrawTroopStrip(pages, first, path, ref picked);
        _troopPage = (path, picked);

        if ((pages.GetValueOrDefault(picked) ?? first) is { } page)
        {
            ImGui.PushID(picked);
            var condition = _form.Nested(def, page, "condition");
            _form.Touched = false;
            ColoredText(Gray, "Conditions");
            DrawTroopConditions(_form.On(LcfSchema.Struct("TroopPageCondition"), condition), enemies);
            bool set = _form.Touched;
            if (set) _form.StoreNested(def, page, "condition", condition);
            set |= _form.DrawCommands(def.Field("event_commands")!, page, HashCode.Combine(path, picked), Rest(Em(6f), 1), battle: true);
            ImGui.PopID();
            if (set && pages.Count == 0) pages[1] = page;
            changed |= set;
        }
        if (changed) troop.Store("pages", pages);
        _form.Touched = was || changed;
    }

    private bool DrawTroopStrip(SortedDictionary<int, ChunkList> pages, ChunkList? first, long path, ref int picked)
    {
        int index = 0, last = 1, at = 0;
        if (first != null) picked = 1;
        else
        {
            index = -1;
            foreach (int number in pages.Keys)
            {
                if (index < 0 && (number == picked || !pages.ContainsKey(picked))) (index, picked) = (at, number);
                (last, at) = (number, at + 1);
            }
        }
        if (_troopPagesListed != (Math.Max(1, pages.Count), last))
        {
            _troopPagesListed = (Math.Max(1, pages.Count), last);
            _troopPageLabels.Clear();
            if (first != null) _troopPageLabels.Add("1");
            else
                foreach (int number in pages.Keys) _troopPageLabels.Add(number.ToString());
        }
        if (_troopPageShown != (path, picked))
        {
            _troopPageShown = (path, picked);
            _troopPageStrip.Reveal(index);
        }
        float gap = ImGui.GetStyle().ItemSpacing.X, buttons = ButtonWidth("Create new") + ButtonWidth("Copy") + ButtonWidth("Paste") + ButtonWidth("Delete") + InnerGap * 3f;
        float room = Inner - buttons - gap, end = ImGui.GetCursorPosX() + room;
        int clicked = _troopPageStrip.Draw("##pages", _troopPageLabels, index, room);
        if (clicked >= 0 && first == null) picked = pages.Keys.ElementAt(clicked);
        ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(end + gap);
        return DrawTroopButtons(pages, first, ref picked);
    }

    private bool DrawTroopButtons(SortedDictionary<int, ChunkList> pages, ChunkList? first, ref int picked)
    {
        bool changed = false;
        ImGui.BeginDisabled(work.ReadOnly);
        bool create = ImGui.SmallButton("Create new");
        ImGui.EndDisabled();
        if (create)
        {
            if (first != null) pages[1] = first;
            picked = TroopInsertPage(pages, picked, []);
            changed = true;
        }
        ImGui.SameLine(0, InnerGap);
        if (ImGui.SmallButton("Copy") && work.Game is { } game) Clips.Put(TroopPageClip.Copy(game, pages.GetValueOrDefault(picked) ?? first ?? []));
        ImGui.SameLine(0, InnerGap);
        var copied = Clips.Held(TroopPageClip.Kind, TroopPageClip.Of);
        ImGui.BeginDisabled(copied == null || work.ReadOnly);
        if (ImGui.SmallButton("Paste") && copied != null && PastedTroopPage(copied) is { } pasted)
        {
            if (first != null) pages[1] = first;
            picked = TroopInsertPage(pages, picked, pasted);
            changed = true;
        }
        ImGui.EndDisabled();
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(pages.Count <= 1 || work.ReadOnly);
        if (ImGui.SmallButton("Delete") && RecordForm.RemoveRecord(pages, picked))
        {
            picked = Math.Min(picked, pages.Count);
            changed = true;
        }
        ImGui.EndDisabled();
        return changed;
    }

    private static int TroopInsertPage(SortedDictionary<int, ChunkList> pages, int after, ChunkList page)
    {
        int at = pages.ContainsKey(after) ? after + 1 : pages.Count == 0 ? 1 : pages.Keys.Max() + 1;
        foreach (int later in pages.Keys.Where(number => number >= at).OrderDescending().ToList())
        {
            pages[later + 1] = pages[later];
            pages.Remove(later);
        }
        pages[at] = page;
        return at;
    }

    // Copies every field's bytes. A page sharing them with the original would be read as the same struct and change with it.
    private ChunkList? PastedTroopPage(TroopPageClip clip)
    {
        if (work.Game is not { } game) return null;
        if (work.Unpacked(game, "troop page", clip.For, out var lost, out var lacks) is not { } page) return null;
        work.LogPasted("troop page", lost, lacks);
        return TroopPageCopy(page);
    }

    private static ChunkList TroopPageCopy(ChunkList page)
    {
        var copy = new ChunkList();
        foreach (var chunk in page) copy.Add(new Chunk(chunk.Id, chunk.Data.ToArray()));
        return copy;
    }

    private void DrawTroopConditions(Bound condition, string[] enemies)
    {
        if (!RecordForm.OpenRows("##conditions")) return;
        string percents = _form.Is2003 ? "% and" : "% ~";
        float inner = InnerGap, number = NumberFits(ShortNumberWidth, 0, PlayerLimits.MostInt);
        float said = MathF.Max(TextWidth("is ON"), TextWidth(_form.Is2003 ? "'s turn count is" : "'s HP is")), sign = MathF.Max(TextWidth("x+"), TextWidth(percents));
        float range = number + inner + sign + inner + number;

        TroopCondition(condition, "Switch##a", 0);
        float from = ImGui.GetCursorPosX(), list = MathF.Max(Em(6f), ImGui.GetContentRegionAvail().X - (inner + said + inner + range + inner + TextWidth("%")));
        float words = from + list + inner, first = words + said + inner;
        condition.Pick("switch_a_id", list);
        TroopText(words, "is ON");
        ImGui.EndDisabled();

        TroopCondition(condition, "Switch##b", 1);
        condition.Pick("switch_b_id", list);
        TroopText(words, "is ON");
        ImGui.EndDisabled();

        TroopCondition(condition, "Variable", 2);
        condition.Pick("variable_id", list);
        TroopText(words, "is");
        SkipTo(first);
        condition.Number("variable_value", -PlayerLimits.MostInt, PlayerLimits.MostInt, range - inner - TextWidth("or more"));
        Unit("or more");
        ImGui.EndDisabled();

        TroopCondition(condition, "Turn No.", 3);
        TroopRange(condition, "turn_a", "turn_b", from, number, sign, "x+", "");
        ImGui.EndDisabled();

        TroopCondition(condition, "Party HP", 4);
        TroopRange(condition, "fatigue_min", "fatigue_max", from, number, sign, percents, "%");
        ImGui.EndDisabled();

        TroopCondition(condition, "Enemy", 5);
        condition.Choice("enemy_id", enemies, list);
        TroopText(words, "'s HP is");
        SkipTo(first);
        TroopRange(condition, "enemy_hp_min", "enemy_hp_max", first, number, sign, percents, "%");
        ImGui.EndDisabled();

        TroopCondition(condition, _form.Is2003 ? "Actors" : "Actor", 6);
        condition.Pick("actor_id", list);
        TroopText(words, "'s HP is");
        SkipTo(first);
        TroopRange(condition, "actor_hp_min", "actor_hp_max", first, number, sign, percents, "%");
        ImGui.EndDisabled();

        if (_form.Is2003)
        {
            TroopCondition(condition, "Battle command", 9);
            condition.Pick("command_actor_id", list);
            TroopText(words, "'s");
            SkipTo(first);
            condition.Pick("command_id", range + inner + TextWidth("%") - inner - TextWidth("selected"));
            Unit("selected");
            ImGui.EndDisabled();

            TroopCondition(condition, "Enemies", 7);
            condition.Choice("turn_enemy_id", enemies, list);
            TroopText(words, "'s turn count is");
            SkipTo(first);
            TroopRange(condition, "turn_enemy_a", "turn_enemy_b", first, number, sign, "x+", "");
            ImGui.EndDisabled();

            TroopCondition(condition, "Actors##turn", 8);
            condition.Pick("turn_actor_id", list);
            TroopText(words, "'s turn count is");
            SkipTo(first);
            TroopRange(condition, "turn_actor_a", "turn_actor_b", first, number, sign, "x+", "");
            ImGui.EndDisabled();
        }
        RecordForm.CloseRows();
    }

    private void TroopCondition(Bound condition, string label, int bit)
    {
        var flags = condition.Def.Field("flags")!;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        bool on = LcfValue.Bit(condition.Record, flags, bit);
        ImGui.BeginDisabled(condition.Locked);
        bool ticked = ImGui.Checkbox(label, ref on);
        ImGui.EndDisabled();
        if (ticked)
        {
            LcfValue.SetBit(condition.Record, flags, bit, on, _form.Is2003 ? TroopFlags2003 : TroopFlags2000);
            _form.Touched = true;
        }
        ImGui.TableNextColumn();
        ImGui.BeginDisabled(!on);
    }

    private static void TroopText(float at, string text)
    {
        SkipTo(at);
        ColoredText(Gray, text);
    }

    private static void TroopRange(Bound condition, string least, string most, float from, float number, float sign, string between, string after)
    {
        float inner = InnerGap;
        int top = after.Length > 0 ? 100 : PlayerLimits.MostInt;
        condition.Number(least, 0, top, number);
        Unit(between);
        SkipTo(from + number + inner + sign + inner);
        condition.Number(most, 0, top, number);
        if (after.Length > 0) Unit(after);
    }
}
