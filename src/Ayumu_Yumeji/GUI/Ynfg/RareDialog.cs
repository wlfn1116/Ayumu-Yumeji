using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class RareDialog(Workspace workspace, Map map, IReadOnlyList<MapEvent> events, int variable)
    : EventDialog(workspace, events.Count == 1 ? "Make the event rare" : "Make the events rare")
{
    private const int MostRows = 8, MostWeight = 9999;
    private static readonly string[] Kinds = ["It only appears sometimes", "It sometimes does something else", "One of its pages appears"];
    private static readonly string[] SeveralKinds = ["They only appear sometimes", "They sometimes do something else", "One of them appears"];
    private static readonly string[] Rolls = ["On every visit to the map", "Once per dream"], RollsOnUse = ["Every time it's used"];
    private static readonly string[] Ends = ["Any number of times", "Until the player uses it", "Once per save"], EndsOnUse = ["Any number of times", "Once per save"];

    private static (int Usual, int Better) _chances = (20, 5);

    private readonly RareEvent _rare = new(map, events)
        { Variable = variable, Wakes = DreamEvents.WakingUp(workspace.Game!.Database), Chance = _chances.Usual, BetterChance = _chances.Better };
    private readonly NeedField _better = new(workspace);
    private bool _hereOnly = true;
    private (int Variable, int[] All, int[] Here)? _commons;

    protected override float Field => Em(38f);
    private static float Short => MathF.Max(ComboWidth(Rolls), ComboWidth(Ends));
    private bool Weighs => _rare.Kind == RareKind.Variants;

    private int[] CommonEvents => _commons is not { } commons || _rare.Kind == RareKind.Responds || _rare.PerDream ? [] : _hereOnly ? commons.Here : commons.All;

    public override string Making => $"making {Words.Counted(events.Count, "event")} on map {map.Id:0000} rare";

    public override List<EventChange> Make(NewRecords records)
    {
        _chances = (_rare.Chance, _rare.BetterChance);
        _rare.Better = _better.Of;
        int[] commons = CommonEvents;
        var changes = _rare.Make(records, commons, out int cleared);
        string?[] places =
        [
            cleared > 0 ? $"{Words.Counted(cleared, "event")} on this map" : null,
            commons.Length > 0 ? $"common event{(commons.Length == 1 ? "" : "s")} {string.Join(", ", commons.Select(id => id.ToString("0000")))}" : null,
        ];
        if (places.Any(place => place != null))
            work.Log.Log($"Variable {_rare.Variable:0000} is set to 0 before teleports that leave map {map.Id:0000}, in {string.Join(" and ", places.OfType<string>())}, so a new visit never starts with the last roll.");
        return changes;
    }

    protected override string? Fields(Game game)
    {
        _label = LabelWidth("What happens", "Common event", "Chance", "After every miss", "More likely while", "Rolled", "Happens", "Variable for the roll");
        bool responds = _rare.Kind == RareKind.Responds;
        Row("What happens");
        int kind = (int)_rare.Kind;
        if (Dropdown("##kind", ref kind, _rare.Several ? SeveralKinds : Kinds)) _rare.Kind = (RareKind)kind;
        ImGui.BeginDisabled(!responds);
        CommonEventRow("Common event", "##runs", ref _rare.Runs);
        ImGui.EndDisabled();
        ImGui.BeginDisabled(Weighs);
        DrawChance(game);
        ImGui.EndDisabled();
        ImGui.BeginDisabled(responds);
        DrawRolls(responds);
        ImGui.EndDisabled();
        ImGui.BeginDisabled(Weighs);
        Row("Happens", Short);
        int end = responds && _rare.End != RareEnd.Never ? 1 : (int)_rare.End;
        if (Dropdown("##end", ref end, responds ? EndsOnUse : Ends)) _rare.End = responds && end > 0 ? RareEnd.Appeared : (RareEnd)end;
        ImGui.EndDisabled();
        Row("Variable for the roll", NumberWidth);
        if (ImGui.InputInt("##variable", ref _rare.Variable, 0, 0)) _rare.Variable = Math.Clamp(_rare.Variable, 1, FileLimits.Names);
        ImGui.SameLine();
        TextSlot(Gray, work.Records(DbSections.Variables).Name(_rare.Variable) is { Length: > 0 } named ? named : "(no name)", Em(16f));
        DrawPages();
        DrawCommonEvents(game.Database, shown: !responds && !_rare.PerDream);
        return Weighs || _better.Ready ? _rare.Problem : "Pick what makes it more likely.";
    }

    private void DrawChance(Game game)
    {
        const string OneIn = "1 time in";
        float number = NumberWidth;
        FormLabel("Chance", _label);
        InlineLabel(Gray, OneIn, InnerGap);
        ImGui.SetNextItemWidth(number);
        if (NumberInput("##chance", ref _rare.Chance, game.Runtime.Note(Measure.Variable, _rare.Chance))) _rare.Chance = Math.Max(2, _rare.Chance);
        bool typing = ImGui.IsItemActive();
        FormLabel("After every miss", _label);
        InlineLabel(Gray, "the chance goes up by", InnerGap);
        ImGui.SetNextItemWidth(ShortNumberWidth);
        ImGui.InputInt("##grows", ref _rare.Grows, 0, 0);
        Unit($"in {_rare.Chance}");
        FormLabel("More likely while", _label);
        _better.Draw("##better", Field - number - TextWidth(OneIn) - InnerGap * 2f);
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(!_better.Picked);
        InlineLabel(Gray, OneIn, InnerGap);
        ImGui.SetNextItemWidth(number);
        ImGui.InputInt("##better_chance", ref _rare.BetterChance, 0, 0);
        ImGui.EndDisabled();
        if (!typing) (_rare.Grows, _rare.BetterChance) = (Math.Clamp(_rare.Grows, 0, _rare.Chance), Math.Clamp(_rare.BetterChance, 1, _rare.Chance));
    }

    private void DrawRolls(bool responds)
    {
        int rolls = _rare.PerDream && !responds ? 1 : 0;
        Row("Rolled", Short);
        if (Dropdown("##rolls", ref rolls, responds ? RollsOnUse : Rolls)) _rare.PerDream = rolls == 1;
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(!_rare.PerDream);
        ImGui.SetNextItemWidth(Field - Short - InnerGap);
        NamePicker.Record("##wakes", ref _rare.Wakes, work.Records(DbSections.CommonEvents), Words.None);
        ImGui.EndDisabled();
        Tip("The common event that wakes the player up. It clears the roll, so the next dream rolls again.", disabled: true);
    }

    private void DrawPages()
    {
        ImGui.Spacing();
        float height = (MathF.Min(_rare.Pages.Length, MostRows) + 1f) * (ImGui.GetFrameHeight() + ImGui.GetStyle().CellPadding.Y * 2f) + 2f;
        if (!ImGui.BeginTable("##pages", 5, Grid | ImGuiTableFlags.ScrollY, new Vector2(_label + Field, height))) return;
        TextColumn("Page", ImGui.GetFrameHeight() + InnerGap + TextWidth("EV0000 page 00"));
        ControlColumn("Condition now", 1f, stretch: true, weight: 1f);
        ControlColumn("It also needs", 1f, stretch: true, weight: 1f);
        ControlColumn("Weight", ShortNumberWidth);
        TextColumn("Chance", TextWidth("100.0%"));
        ImGui.TableSetupScrollFreeze(0, 1);
        HeadersRow();
        foreach (var (row, page) in _rare.Pages.Index())
        {
            ImGui.PushID(row);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            bool takes = _rare.Takes(page), on = page.On && takes;
            ImGui.BeginDisabled(!takes);
            if (ImGui.Checkbox($"{MapEvent.DefaultName(page.Event.Id)} page {page.Page.Number}", ref on)) page.On = on;
            ImGui.EndDisabled();
            Cell(work.Text!.PageCondition(page.Page.Condition), Gray);
            Cell(!takes ? "No room: it already has two switches" : on ? Needs(page) : "", takes ? ImGui.GetStyle().Colors[(int)ImGuiCol.Text] : Yellow);
            ImGui.TableNextColumn();
            bool holds = _rare.HoldsWeight(page);
            ImGui.BeginDisabled(!holds);
            ImGui.SetNextItemWidth(Fill);
            if (ImGui.InputInt("##weight", ref page.Weight, 0, 0)) page.Weight = Math.Clamp(page.Weight, 1, MostWeight);
            ImGui.EndDisabled();
            Cell(!on || Weighs && !holds ? "" : $"{(Weighs ? 100f * page.Weight : 100f) / _rare.Highest:0.#}%", Gray);
            ImGui.PopID();
        }
        EndGrid();
    }

    private static void Cell(string text, Vector4 color)
    {
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        TextFitted(color, text);
    }

    private string Needs(RarePage page) =>
        _rare.Kind == RareKind.Responds ? "Nothing: the roll comes before its commands"
        : _rare.SwitchFor(page) is { } name ? $"Switch [{name}] is ON"
        : work.Text!.PageCondition(PageCondition.None.WithVariable(_rare.Variable, _rare.Shows(page).From));

    private void DrawCommonEvents(Database db, bool shown)
    {
        if (!shown) return;
        if (_commons is not { } commons || commons.Variable != _rare.Variable)
        {
            var reset = _rare.Resets(db);
            var run = LeavingMap.CommonEventsRunOn(db, map, work.Index?.BattleCalls ?? []);
            int[] all = LeavingMap.CommonEvents(db, map.Id, reset);
            _commons = commons = (_rare.Variable, all, run == null ? all : LeavingMap.CommonEvents(db, map.Id, reset, run));
        }
        if (commons.All.Length == 0) return;
        ImGui.Spacing();
        if (commons.Here.Length < commons.All.Length) ImGui.Checkbox("Only common events that can run on this map", ref _hereOnly);
        int[] changing = CommonEvents;
        ImGui.TextDisabled(changing.Length == 0 ? "No common events will change." : "Common events that will change:");
        ImGui.BeginChild("##commons", new Vector2(_label + Field, MathF.Min(changing.Length, MostRows) * ImGui.GetTextLineHeightWithSpacing()));
        foreach (int id in changing) TextFitted(Gray, work.Label(id, db.CommonEventName(id)));
        ImGui.EndChild();
    }
}
