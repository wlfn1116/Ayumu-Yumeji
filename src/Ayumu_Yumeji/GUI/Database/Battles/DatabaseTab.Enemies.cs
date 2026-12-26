using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly (string Label, string Key, int Least, int Most)[] EnemyStats =
    [
        ("Maximum HP", "max_hp", 1, PlayerLimits.MostInt), ("Attack", "attack", 1, PlayerLimits.MostInt), ("Mind", "spirit", 1, PlayerLimits.MostInt),
        ("Maximum MP", "max_sp", 0, PlayerLimits.MostInt), ("Defense", "defense", 1, PlayerLimits.MostInt), ("Agility", "agility", 1, PlayerLimits.MostInt),
    ];

    private static readonly string[] EnemyKinds = LcfSchema.Choices("EnemyAction_Kind");
    private static readonly string[] EnemyBasics = LcfSchema.Choices("EnemyAction_Basic");
    private static readonly string[] EnemyConditions = LcfSchema.Choices("EnemyAction_ConditionType");
    private static readonly string[] EnemyConditions2003 = LcfSchema.Choices("EnemyAction_ConditionType", is2003: true);

    private string[] EnemyConditionNames => _form.Is2003 ? EnemyConditions2003 : EnemyConditions;

    private (long Path, int Number) _enemyPattern;
    private readonly List<(int Number, string Behaviour, string Condition, string Rating)> _enemyRows = [];
    private ReadOnlyMemory<byte>? _enemyRowsOf;
    private int _enemyRowsVersion = -1;
    private float _enemyUnder;
    private (long Path, string Name, int Shown, int Next) _enemyHue;

    private void DrawEnemy(Game game, Database db, ChunkList record, long path)
    {
        var def = LcfSchema.Struct("Enemy");
        var enemy = _form.On(def, record);
        BeginPage(58f, 1f);

        Panel([145f, 169f, 425f], [0f, 0f, 0f, 0f, 1f], 9f);
        Box("Name", 0, 0, 2);
        enemy.TextBox("name", EasyRest);
        DrawEasyButton(enemy, EasyEnemy, EasyEnemyLists);
        EndBox();
        float gap = ImGui.GetStyle().CellPadding.X * 2f;
        DrawEnemyStats(enemy, gap);
        DrawEnemyRewards(enemy, gap);
        Box("Critical %", 0, 3);
        enemy.Check("critical_hit", "One in");
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(enemy.Int("critical_hit") == 0);
        enemy.Number("critical_hit_chance", 1, PlayerLimits.MostInt, Fill);
        ImGui.EndDisabled();
        EndBox();
        Box("Options", 1, 3);
        enemy.Check("miss", "Normal attacks miss");
        EndBox();
        Box("State rate", 0, 4);
        enemy.RankList("state_ranks", Rest(Em(3f)));
        EndBox();
        Box("Element rate", 1, 4);
        enemy.RankList("attribute_ranks", Rest(Em(3f)));
        EndBox();
        DrawEnemyGraphic(game, enemy, path);
        Box("Attack patterns", 2, 2, 1, 3);
        DrawEnemyPatterns(enemy, record.Get(def.Field("actions")!.Id), ShownVersion(db), path);
        EndBox();
        EndPage();
    }

    private void DrawEnemyStats(Bound enemy, float gap)
    {
        Box("Battler stats", 0, 1, 2);
        float left = ImGui.GetCursorPosX(), third = MathF.Floor((Inner - gap * 2f) / 3f);
        for (int first = 0; first < EnemyStats.Length; first += 3)
        {
            if (first > 0) ImGui.Spacing();
            for (int i = 0; i < 3; i++)
            {
                if (i > 0) SkipTo(left + i * (third + gap));
                ColoredText(Gray, EnemyStats[first + i].Label);
            }
            for (int i = 0; i < 3; i++)
            {
                var stat = EnemyStats[first + i];
                if (i > 0) ImGui.SameLine(0, gap);
                enemy.Number(stat.Key, stat.Least, stat.Most, i < 2 ? third : Fill);
            }
        }
        EndBox();
    }

    private void DrawEnemyRewards(Bound enemy, float gap)
    {
        Box("Rewards", 0, 2, 2);
        float left = ImGui.GetCursorPosX(), half = MathF.Floor((Inner - gap) / 2f);
        ColoredText(Gray, "Experience");
        SkipTo(left + half + gap);
        ColoredText(Gray, _form.Is2003 ? "Item" : "Items");
        enemy.Number("exp", 0, PlayerLimits.MostInt, half);
        ImGui.SameLine(0, gap);
        enemy.Pick("drop_id", none: true);
        ImGui.Spacing();
        ColoredText(Gray, "Money");
        SkipTo(left + half + gap);
        ColoredText(Gray, "Item drop rate");
        enemy.Number("gold", 0, PlayerLimits.MostInt, half);
        ImGui.SameLine(0, gap);
        UnitNumber(enemy, "drop_prob", 0, 100, "%");
        EndBox();
    }

    private int ShownHue(Game game, long path, string name, int hue)
    {
        if ((_enemyHue.Path, _enemyHue.Name) != (path, name)) _enemyHue = (path, name, hue, hue);
        else if (work.Previews.Get(game, "Monster", name, keyed: true, _enemyHue.Next) != null) (_enemyHue.Shown, _enemyHue.Next) = (_enemyHue.Next, hue);
        return _enemyHue.Shown;
    }

    private void DrawEnemyGraphic(Game game, Bound enemy, long path)
    {
        Box("Graphic", 2, 0, 1, 2);
        if (PartLine("##graphic", 2))
        {
            ImGui.TableSetupColumn("##picture", ImGuiTableColumnFlags.WidthStretch, 188f);
            ImGui.TableSetupColumn("##shown", ImGuiTableColumnFlags.WidthStretch, 221f);
            ImGui.TableNextColumn();
            PictureField(game, enemy, "Graphic", "battler_name", "Monster", Rest(Em(4f), 1), keyed: true, hue: ShownHue(game, path, enemy.Str("battler_name"), enemy.Int("battler_hue")));
            ImGui.TableNextColumn();
            enemy.Check("transparent", "Transparent");
            enemy.Check("levitate", "Flying");
            Labelled("Hue");
            enemy.Slider("battler_hue", 0, 359);
            EndPartLine();
        }
        EndBox();
    }

    private void EnemyRows(ReadOnlyMemory<byte>? data, SortedDictionary<int, ChunkList> patterns, int version)
    {
        if (Nullable.Equals(data, _enemyRowsOf) && version == _enemyRowsVersion && _enemyRows.Count == patterns.Count) return;
        (_enemyRowsOf, _enemyRowsVersion) = (data, version);
        _enemyRows.Clear();
        var def = LcfSchema.Struct("EnemyAction");
        var said = _form.Said;
        foreach (var (number, record) in patterns)
            _enemyRows.Add((number, said.Behaviour(record), said.Condition(record), _form.Int(def, record, "rating").ToString()));
    }

    private void DrawEnemyPatterns(Bound enemy, ReadOnlyMemory<byte>? data, int version, long path)
    {
        var def = LcfSchema.Struct("EnemyAction");
        var patterns = enemy.Records("actions");
        int picked = _enemyPattern.Path == path ? _enemyPattern.Number : 0;
        if (!patterns.ContainsKey(picked)) picked = patterns.Count > 0 ? patterns.Keys.First() : 0;
        bool was = _form.Touched;
        _form.Touched = false;
        EnemyRows(data, patterns, version);
        bool deleteRow = false;
        if (ImGui.BeginTable("##patterns", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY,
                             new Vector2(0f, MathF.Max(Em(4f), ImGui.GetContentRegionAvail().Y - _enemyUnder))))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Behaviour", ImGuiTableColumnFlags.WidthStretch, 164f);
            ImGui.TableSetupColumn("Condition", ImGuiTableColumnFlags.WidthStretch, 168f);
            ImGui.TableSetupColumn("Rating", ImGuiTableColumnFlags.WidthFixed, Em(4f));
            HeadersRow("enemy_actions", _enemyRows, false, column => column switch
            {
                "Behaviour" => (a, b) => Natural.Compare(a.Behaviour, b.Behaviour),
                "Condition" => (a, b) => Natural.Compare(a.Condition, b.Condition),
                "Rating" => (a, b) => Natural.Compare(a.Rating, b.Rating),
                _ => null,
            });
            foreach (var line in _enemyRows)
            {
                int number = line.Number;
                ImGui.PushID(number);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (RowSelectable("##pattern", number == picked)) picked = number;
                if (DeleteOnItem())
                {
                    picked = number;
                    deleteRow = true;
                }
                ImGui.SameLine(0, 0);
                TextFitted(line.Behaviour);
                ImGui.TableNextColumn();
                TextFitted(line.Condition);
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(line.Rating);
                ImGui.PopID();
            }
            EndGrid();
        }
        float under = ImGui.GetCursorPosY();
        ImGui.BeginDisabled(work.ReadOnly);
        bool add = ImGui.Button("Add");
        ImGui.EndDisabled();
        if (add)
        {
            picked = RecordForm.AddRecord(patterns);
            _form.On(def, patterns[picked]).Set("basic", 0);
        }
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(!patterns.ContainsKey(picked) || work.ReadOnly);
        if ((ImGui.Button("Delete") || deleteRow && !work.ReadOnly) && RecordForm.RemoveRecord(patterns, picked))
        {
            picked = Math.Min(picked, patterns.Count);
            _form.Touched = true;
        }
        ImGui.EndDisabled();
        if (patterns.TryGetValue(picked, out var shown)) DrawEnemyPattern(_form.On(def, shown), picked);
        Remember(ref _enemyUnder, ImGui.GetCursorPosY() - under);
        if (_form.Touched) enemy.Store("actions", patterns);
        _form.Touched |= was;
        _enemyPattern = (path, picked);
    }

    private void DrawEnemyPattern(Bound pattern, int number)
    {
        float gap = ImGui.GetStyle().CellPadding.X * 2f;
        float left = ImGui.GetCursorPosX(), half = MathF.Floor((Inner - gap) / 2f), right = left + half + gap;
        float use = OptionRow.ControlWidth("Use", null), conditions = MathF.Max(use, MathF.Max(TextWidth("Type"), TextWidth("Rating"))), behaviour = use;
        foreach (string kind in EnemyKinds) behaviour = MathF.Max(behaviour, OptionRow.ControlWidth(kind, null));
        ImGui.PushID(number);
        ImGui.Spacing();
        ColoredText(Gray, _form.Is2003 ? "Condition" : "Conditions");
        SkipTo(right);
        ColoredText(Gray, "Behaviour");
        if (RecordForm.OpenRows("##conditions", conditions, half))
        {
            RecordForm.Row("Type");
            pattern.Choice("condition_type", EnemyConditionNames);
            RecordForm.Row("Rating");
            pattern.Number("rating", 1, PlayerLimits.MostInt, Fill);
            RecordForm.Row("");
            DrawEnemyCondition(pattern);
            RecordForm.CloseRows();
        }
        ImGui.SameLine(0, gap);
        if (RecordForm.OpenRows("##behaviour", behaviour))
        {
            int kind = pattern.Int("kind");
            for (int i = 0; i < EnemyKinds.Length; i++)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.BeginDisabled(pattern.Locked);
                if (ImGui.RadioButton(EnemyKinds[i], kind == i) && kind != i) pattern.Set("kind", i);
                ImGui.EndDisabled();
                ImGui.TableNextColumn();
                ImGui.BeginDisabled(kind != i);
                if (i == 0) pattern.Choice("basic", EnemyBasics);
                else pattern.Pick(i == 1 ? "skill_id" : "enemy_id");
                ImGui.EndDisabled();
            }
            RecordForm.CloseRows();
        }
        ColoredText(Gray, "Switch ON after action");
        SkipTo(right);
        ColoredText(Gray, "Switch OFF after action");
        DrawEnemySwitch(pattern, "switch_on", "switch_on_id", conditions, half);
        ImGui.SameLine(0, gap);
        DrawEnemySwitch(pattern, "switch_off", "switch_off_id", behaviour, 0f);
        ImGui.PopID();
    }

    private static void DrawEnemyCondition(Bound pattern)
    {
        int type = pattern.Int("condition_type");
        if (type == 1)
        {
            pattern.Pick("switch_id");
            return;
        }
        if (type is < 2 or > 7)
        {
            ImGui.Dummy(new Vector2(0f, ImGui.GetFrameHeight()));
            return;
        }
        string first = type == 2 ? "x+" : type is 3 or 6 ? "~" : "% ~", second = type is 4 or 5 or 7 ? "%" : "";
        float inner = InnerGap, signs = TextWidth(first) + inner * 2f;
        if (second.Length > 0) signs += TextWidth(second) + inner;
        float number = MathF.Max(Em(3f), MathF.Floor((ImGui.GetContentRegionAvail().X - signs) / 2f));
        int most = second.Length > 0 ? 100 : PlayerLimits.MostInt;
        pattern.Number("condition_param1", 0, most, number);
        Unit(first);
        ImGui.SameLine(0, inner);
        pattern.Number("condition_param2", 0, most, number);
        if (second.Length > 0) Unit(second);
    }

    private static void DrawEnemySwitch(Bound pattern, string use, string which, float name, float width)
    {
        if (!RecordForm.OpenRows(Id("##", use), name, width)) return;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        pattern.Check(use, "Use");
        ImGui.TableNextColumn();
        ImGui.BeginDisabled(pattern.Int(use) == 0);
        pattern.Pick(which);
        ImGui.EndDisabled();
        RecordForm.CloseRows();
    }
}
