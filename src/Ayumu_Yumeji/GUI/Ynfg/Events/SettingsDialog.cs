using System.Diagnostics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal abstract class SettingsDialog<T, TOf>(Workspace workspace, Map map, NewRecords live) : EventDialog(workspace, map, live) where T : ISettings<T>, new() where TOf : IHasSettings<T>
{
    private const int TryingPerFrame = 8, MostNamed = 4;
    private const string Different = "(different)";

    private readonly HashSet<Setting<T>> _given = [], _differing = [], _touched = [], _used = [];
    private readonly Dictionary<Setting<T>, string> _blocked = [];
    private List<Setting<T>>? _untried;
    private List<Planned>? _byHand;
    private EventPlan? _plan;
    private T _start = new();
    private T? _settled;
    private string? _problem;
    private bool _checked;
    private int _droppedBefore;

    protected T _shown = new();

    protected abstract Setting<T>[] All { get; }

    protected abstract string? Problem { get; }

    protected IReadOnlyList<TOf> Chosen { get; private set; } = [];

    protected List<(TOf Of, T To)> Results { get; } = [];

    protected abstract void DrawFields(Game game);

    protected abstract bool Can(TOf of, T to);

    protected abstract void Make(NewRecords draft, IReadOnlyList<(TOf Of, T To)> results);

    protected sealed override void Make(NewRecords draft) => Make(draft, Results);

    protected void Changed() => (_plan, _checked) = (null, false);

    protected override void Restart()
    {
        base.Restart();
        (_byHand, _untried) = (null, null);
        _blocked.Clear();
        _dropped.Clear();
    }

    protected void Show(IEnumerable<TOf> chosen, T usual)
    {
        Chosen = [.. chosen];
        _given.UnionWith(_touched);
        _differing.Clear();
        var before = _shown;
        _shown = usual.Copy();
        foreach (var setting in All)
        {
            var read = Chosen.Where(one => one.Holds(setting) && setting.Used(one.Settings)).Select(one => one.Settings).ToList();
            if (read.Count == 0) continue;
            setting.Take(_shown, read[0]);
            if (read.Exists(other => !setting.Same(read[0], other))) _differing.Add(setting);
        }
        _start = _shown.Copy();
        foreach (var setting in _given) setting.Take(_shown, before);
        _settled = default;
        Settle();
    }

    private void Settle()
    {
        if (_settled != null && _shown.Equals(_settled)) return;
        _settled = _shown.Copy();
        _touched.Clear();
        _touched.UnionWith(All.Where(setting => _given.Contains(setting) || !setting.Same(_shown, _start)));
        Results.Clear();
        Results.AddRange(Chosen.Select(one => (one, one.Wanted(_shown, _touched.Contains))));
        _used.Clear();
        _used.UnionWith(All.Where(setting => Results.Exists(result => setting.Used(result.To))));
        Changed();
    }

    protected sealed override string? Fields(Game game)
    {
        Settle();
        DrawFields(game);
        Settle();
        if (!_checked) (_problem, _checked) = (Problem, true);
        return _problem;
    }

    private bool Differs(Setting<T> setting) => _differing.Contains(setting) && !_touched.Contains(setting);

    private void Give(Setting<T> setting)
    {
        _given.Add(setting);
        _settled = default;
    }

    protected void Section(string text, Setting<T> setting)
    {
        ImGui.BeginDisabled(!_used.Contains(setting));
        Heading(text);
        ImGui.EndDisabled();
    }

    private string? Begin(Setting<T> setting, string text, bool enabled)
    {
        string? blocked = _blocked.GetValueOrDefault(setting);
        ImGui.BeginDisabled(!enabled || blocked != null || !_used.Contains(setting));
        FormLabel(text, _label);
        return blocked;
    }

    private static void End(string? tip)
    {
        ImGui.EndDisabled();
        if (tip != null) Tip(tip, disabled: true);
    }

    protected void Row(Setting<T> setting, string text, Action draw, string? help = null, float width = 0f, bool enabled = true)
    {
        string? blocked = Begin(setting, text, enabled);
        ImGui.BeginGroup();
        if (Differs(setting))
        {
            ImGui.PushID(Array.IndexOf(All, setting));
            if (FieldButton(Different, MathF.Max(width > 0f ? width : Field, ButtonWidth(Different)))) Give(setting);
            ImGui.PopID();
            help = "Click it to give all of them the same.";
        }
        else
        {
            ImGui.SetNextItemWidth(width > 0f ? width : Field);
            draw();
        }
        ImGui.EndGroup();
        End(blocked ?? help);
    }

    protected bool Tick(Setting<T> setting, string text, string label, ref bool on, string? help = null, bool enabled = true)
    {
        string? blocked = Begin(setting, text, enabled);
        bool mixed = Differs(setting), shown = on && !mixed;
        ImGui.PushItemFlag((ImGuiItemFlags)ImGuiItemFlagsPrivate.MixedValue, mixed);
        bool clicked = ImGui.Checkbox(Id(label, "##", text), ref shown);
        ImGui.PopItemFlag();
        End(blocked ?? help);
        if (!clicked) return false;
        on = shown;
        if (mixed) Give(setting);
        return true;
    }

    protected sealed override void DrawByHand(string? problem)
    {
        _byHand ??= [.. Unchanged().Places.Where(place => place.ByHand)];
        if (_byHand.Count == 0) return;
        if (_droppedBefore != _dropped.Count) (_droppedBefore, _untried, _plan) = (_dropped.Count, null, null);
        FindBlocked();
        if (problem == null && !ImGui.IsAnyItemActive()) _plan ??= Planned(Make);
        List<Planned> keep = _plan?.Places.Where(place => place.Clashes).ToList() ?? [], lose = _plan?.Places.Where(place => place.ByHand && !place.Kept).ToList() ?? [];
        ImGui.Spacing();
        if (keep.Count + lose.Count == 0) TextFitted(Gray, $"Changed by hand: {Named(_byHand)}");
        else TextFitted(Yellow, string.Join(" ", ((IEnumerable<string>)[Said(keep, "keep"), Said(lose, "lose")]).Where(said => said.Length > 0)));
        if (keep.Count > 0) Tip("Some of the new settings need other commands there. To use them, untick Keep under Show changes.");
    }

    private static string Said(List<Planned> places, string does) =>
        places.Count == 0 ? "" : $"{Words.Capital(Named(places))} {does}{(places.Count == 1 ? "s" : "")} what was changed by hand.";

    private static string Named(List<Planned> places) => Words.Listed(places.Select(place => place.Label), MostNamed);

    private void FindBlocked()
    {
        if (_untried == null)
        {
            _blocked.Clear();
            _untried = [.. All];
        }
        for (var clock = Stopwatch.StartNew(); _untried.Count > 0 && clock.ElapsedMilliseconds < TryingPerFrame; _untried.RemoveAt(0))
        {
            var setting = _untried[0];
            var turned = Chosen.Where(one => one.Made && setting.Used(one.Settings)).Select(one => (one, Turned(one.Settings))).Where(one => Can(one.one, one.Item2)).ToList();
            if (turned.Count == 0) continue;
            var places = Planned(draft => Make(draft, turned)).Places;
            if (places.All(place => place.Step == PlanStep.None) && places.FirstOrDefault(place => place.Clashes) is { } keeps)
                _blocked[setting] = $"{Words.Capital(keeps.Label)} was changed by hand here. To use this setting, untick Keep under Show changes.";

            T Turned(T settings)
            {
                var other = settings.Copy();
                setting.Take(other, settings.Turned());
                return other;
            }
        }
    }
}
