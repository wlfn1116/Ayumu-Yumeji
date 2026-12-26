using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class RareDialog : SettingsDialog<Rare, RareEvent>
{
    private const int MostRows = 8, MostWeight = 9999;
    private static readonly string[] Kinds = ["It only appears sometimes", "It sometimes does something else", "One of its pages appears"];
    private static readonly string[] SeveralKinds = ["They only appear sometimes", "They sometimes do something else", "One of them appears"];
    private static readonly string[] Rolls = ["On every visit to the map", "Once per dream"], RollsOnUse = ["Every time it's used"];
    private static readonly string[] Ends = ["Any number of times", "Until the player uses it", "Once per save"], EndsOnUse = ["Any number of times", "Once per save"];

    private static (int Usual, int Better) _chances = (20, 5);

    private readonly int[] _ids;
    private readonly NeedField _better;
    private RareEvents _rolls;
    private RareEvent[] _made;
    private RareEvent? _only;
    private bool _anew, _typing, _edited, _hereOnly = true;
    private (int[] All, HashSet<int>? Run)? _leaving;

    public RareDialog(Workspace workspace, Map map, IEnumerable<MapEvent> events, NewRecords live) : base(workspace, map, live)
    {
        (_ids, _better) = ([.. events.Select(ev => ev.Id)], new NeedField(workspace));
        _rolls = Read(Live.Draft());
        _made = Made();
        if (_made is [var one]) _only = one;
        int count = _made.Length > 0 ? _made.Length : _ids.Length;
        Title = _made.Length > 0 ? count == 1 ? "Edit the rare event" : "Edit the rare events" : TitleFor(count > 1);
        Making = $"{(count == 1 ? "the rare event" : Words.Counted(count, "rare event"))} on map {map.Id:0000}";
        Choose();
    }

    public static string TitleFor(bool several) => several ? "Make the events rare" : "Make the event rare";

    protected override float Widest => Em(38f);

    private static float Short => MathF.Max(ComboWidth(Rolls), ComboWidth(Ends));

    public override string Title { get; }

    public override string Making { get; }

    protected override Setting<Rare>[] All => RareSettings.All;

    private RareEvents Read(NewRecords draft) => new(draft, work.EffectSystem, _map.Id, _ids, _anew);

    private RareEvent[] Made() => [.. _rolls.Units.Where(unit => unit.Made)];

    private void Choose()
    {
        RareEvent[] chosen = _only != null ? [_only] : _anew || _made.Length == 0 ? [.. _rolls.Units] : _made;
        var usual = chosen[0].Settings.Copy();
        if (!chosen[0].Made) (usual.Chance, usual.BetterChance) = _chances;
        Show(chosen, usual);
        _better.Value = _shown.Better;
    }

    private void Pick(RareEvent? only, bool anew)
    {
        int at = Array.IndexOf(_made, only);
        if (_anew != anew)
        {
            _anew = anew;
            _rolls = Read(Live.Draft());
            if (!anew) _made = Made();
            Restart();
        }
        _only = at < 0 ? null : _made[at];
        Choose();
    }

    public override void Apply(EventPlan plan)
    {
        if (!Chosen[0].Made && !_shown.Weighs) _chances = (_shown.Chance, _shown.BetterChance);
        base.Apply(plan);
    }

    protected override void Make(NewRecords draft, IReadOnlyList<(RareEvent Of, Rare To)> results)
    {
        var rolls = Read(draft);
        foreach (var (unit, shown) in rolls.Units.Zip(_rolls.Units))
            if (results.FirstOrDefault(result => result.Of == shown) is { Of: not null, To: var to }) unit.Plan = shown.Plan with { To = to };
        rolls.Make(_hereOnly ? _leaving?.Run : null);
    }

    protected override void MakeAgain(NewRecords draft) => Read(draft).Make(again: true);

    protected override bool Can(RareEvent of, Rare to)
    {
        var before = of.To;
        of.To = to;
        bool can = of.Problem == null;
        of.To = before;
        return can;
    }

    protected override string? Problem
    {
        get
        {
            foreach (var (unit, to) in Results) unit.To = to;
            return !_shown.Weighs && !_better.Ready ? "Pick what makes it more likely." : Results.Select(result => result.Of.Problem).FirstOrDefault(problem => problem != null);
        }
    }

    protected override void DrawFields(Game game)
    {
        if (_leaving == null)
        {
            var run = LeavingMap.CommonEventsRunOn(game.Database, _map, work.Index?.BattleCalls ?? []);
            _leaving = (LeavingMap.CommonEvents(game.Database, _map.Id), run);
            _hereOnly = run == null || !_rolls.ClearedOutside(run);
        }
        foreach (var (unit, to) in Results) unit.To = to;
        _label = LabelWidth("What happens", "Common event", "Chance", "After every miss", "More likely while", "Rolled", "Happens", "Variable for the roll");
        if (_made.Length > 0) DrawRoll();
        bool responds = _shown.Kind == RareKind.Responds;
        Row(RareSettings.Kind, "What happens", () => Dropdown("##kind", ref _shown.Kind, Chosen.Count > 1 || Chosen[0].Several ? SeveralKinds : Kinds));
        Row(RareSettings.Runs, "Common event", () => CommonEvent("##runs", ref _shown.Runs));
        DrawChance(game);
        DrawRolled(responds);
        Row(RareSettings.End, "Happens", () =>
        {
            int end = responds && _shown.End != RareEnd.Never ? 1 : (int)_shown.End;
            if (Dropdown("##end", ref end, responds ? EndsOnUse : Ends)) _shown.End = responds && end > 0 ? RareEnd.Appeared : (RareEnd)end;
        }, width: Short);
        if (Chosen.Count == 1)
        {
            Row(RareSettings.Variable, "Variable for the roll", () =>
            {
                if (WholeNumber("##variable", ref _shown.Variable)) _shown.Variable = Math.Clamp(_shown.Variable, 1, work.Records(DbSections.Variables).Most);
            }, width: NumberWidth);
            ImGui.SameLine();
            TextSlot(Gray, work.Records(DbSections.Variables).Name(_shown.Variable) is { Length: > 0 } named ? named : "(no name)", Em(16f));
        }
        DrawPages();
        if (Results.Exists(result => result.To is { Kind: not RareKind.Responds, PerDream: false })) DrawCommonEvents();
    }

    private void DrawRoll()
    {
        string Name(RareEvent unit) => work.Label(DbSections.Variables, unit.Settings.Variable);
        const string anew = "A new one";
        string all = $"All ({_made.Length})";
        Row("Roll");
        if (!FittedCombo("##roll", _anew ? anew : _only == null ? all : Name(_only))) return;
        if (_made.Length > 1 && ComboRow(all, !_anew && _only == null)) Pick(null, anew: false);
        foreach (var (at, unit) in _made.Index())
            if (ComboRow(Name(unit), !_anew && _only == unit, at)) Pick(unit, anew: false);
        if (ComboRow(anew, _anew)) Pick(null, anew: true);
        ImGui.EndCombo();
    }

    private void DrawChance(Game game)
    {
        const string OneIn = "1 time in";
        float number = NumberWidth;
        var before = _shown.Copy();
        Row(RareSettings.Chance, "Chance", () =>
        {
            InlineLabel(Gray, OneIn, InnerGap);
            ImGui.SetNextItemWidth(number);
            if (NumberInput("##chance", ref _shown.Chance, game.Runtime.Note(Measure.Variable, _shown.Chance))) _shown.Chance = Math.Max(2, _shown.Chance);
            _typing = ImGui.IsItemActive();
        }, width: Short);
        Row(RareSettings.Grows, "After every miss", () =>
        {
            InlineLabel(Gray, "the chance goes up by", InnerGap);
            ImGui.SetNextItemWidth(ShortNumberWidth);
            WholeNumber("##grows", ref _shown.Grows);
            Unit($"in {_shown.Chance}");
        }, width: Short);
        Row(RareSettings.Better, "More likely while", () =>
        {
            _better.Draw("##better", Beside(number + TextWidth(OneIn) + InnerGap));
            _shown.Better = _better.Value;
            ImGui.SameLine(0, InnerGap);
            ImGui.BeginDisabled(!_better.Picked);
            InlineLabel(Gray, OneIn, InnerGap);
            ImGui.SetNextItemWidth(number);
            WholeNumber("##better_chance", ref _shown.BetterChance);
            ImGui.EndDisabled();
        });
        _edited |= _shown != before;
        if (!_edited || _typing) return;
        (_shown.Grows, _shown.BetterChance, _edited) = (Math.Clamp(_shown.Grows, 0, _shown.Chance), Math.Clamp(_shown.BetterChance, 1, _shown.Chance), false);
    }

    private void DrawRolled(bool responds) => Row(RareSettings.Rolled, "Rolled", () =>
    {
        int rolls = _shown.PerDream && !responds ? 1 : 0;
        ImGui.SetNextItemWidth(Short);
        if (Dropdown("##rolls", ref rolls, responds ? RollsOnUse : Rolls)) _shown.PerDream = rolls == 1;
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(!_shown.PerDream);
        ImGui.SetNextItemWidth(Beside(Short));
        CommonEvent("##wakes", ref _shown.Wakes);
        ImGui.EndDisabled();
        Tip("The common event that wakes the player up. It clears the roll, so the next dream rolls again.", disabled: true);
    });

    private void DrawPages()
    {
        ImGui.Spacing();
        if (!ImGui.BeginTable("##pages", 5, Grid | ImGuiTableFlags.ScrollY, new Vector2(_label + Field, GridTall(Math.Min(Chosen.Sum(unit => unit.Pages.Length), MostRows))))) return;
        TextColumn("Page", ImGui.GetFrameHeight() + InnerGap + TextWidth("EV0000 page 00"));
        ControlColumn("Condition", 1f, stretch: true, weight: 1f);
        ControlColumn("It also needs", 1f, stretch: true, weight: 2f);
        ControlColumn("Weight", ShortNumberWidth);
        TextColumn("Chance", TextWidth("100.0%"));
        ImGui.TableSetupScrollFreeze(0, 1);
        HeadersRow();
        foreach (var (at, unit) in Chosen.Index())
            foreach (var (row, page) in unit.Pages.Index())
            {
                ImGui.PushID(at << 16 | row);
                DrawPage(unit, page);
                ImGui.PopID();
            }
        EndGrid();
    }

    private void DrawPage(RareEvent unit, RarePage page)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        bool takes = unit.Takes(page), on = page.On && takes;
        ImGui.BeginDisabled(!takes);
        if (ImGui.Checkbox($"{MapEvent.DefaultName(page.Event.Id)} page {page.Page.Number}", ref on))
        {
            page.On = on;
            Changed();
        }
        ImGui.EndDisabled();
        Cell(work.Text!.PageCondition(page.Condition), Gray);
        Cell(!takes ? "No room: it already has two switches" : on ? Needs(unit, page) : "", takes ? TextColor : Yellow);
        ImGui.TableNextColumn();
        bool holds = unit.HoldsWeight(page);
        int weight = page.Weight;
        ImGui.BeginDisabled(!holds);
        ImGui.SetNextItemWidth(Fill);
        if (WholeNumber("##weight", ref weight))
        {
            page.Weight = Math.Clamp(weight, 1, MostWeight);
            Changed();
        }
        ImGui.EndDisabled();
        Cell(!on || unit.To.Weighs && !holds ? "" : $"{(unit.To.Weighs ? 100f * page.Weight : 100f) / unit.Highest:0.#}%", Gray);
    }

    private static void Cell(string text, Vector4 color)
    {
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        TextFitted(color, text);
    }

    private string Needs(RareEvent unit, RarePage page) =>
        unit.To.Kind == RareKind.Responds ? "Nothing: the roll comes before its commands"
        : unit.SwitchFor(page) is var (id, name) ? $"Switch {(id > 0 ? work.Text!.Switch(id) : $"[{name}]")} is ON"
        : work.Text!.PageCondition(PageCondition.None.WithVariable(unit.To.Variable, unit.Shows(page).From));

    private void DrawCommonEvents()
    {
        var (all, run) = _leaving!.Value;
        if (all.Length == 0) return;
        ImGui.Spacing();
        int[] here = run == null ? all : [.. all.Where(run.Contains)];
        if (here.Length < all.Length && ImGui.Checkbox("Only common events that can run on this map", ref _hereOnly)) Changed();
        int[] clearing = _hereOnly ? here : all;
        ImGui.TextDisabled(clearing.Length == 0 ? "No common events clear the roll." : "Common events that clear the roll before they teleport the player:");
        ImGui.BeginChild("##commons", new Vector2(_label + Field, MathF.Min(clearing.Length, MostRows) * ImGui.GetTextLineHeightWithSpacing()));
        foreach (int id in clearing) TextFitted(Gray, work.Label(DbSections.CommonEvents, id));
        ImGui.EndChild();
    }
}
