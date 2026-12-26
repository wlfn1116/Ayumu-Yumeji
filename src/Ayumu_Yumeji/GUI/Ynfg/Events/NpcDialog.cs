using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class NpcDialog : SettingsDialog<Npc, NpcPage>
{
    private const uint BodyField = 1;
    private const float Column = 28f;
    private static readonly string[] Kinds = ["Normal NPC", "Chaser, docile at first", "Chaser, aggressive"];
    private static readonly string[] Starts = ["When it's attacked", "When any NPC on the map is attacked", "When the player uses an event"];
    private static readonly string[] Witnesses = ["(nothing)", "Runs away", "Stares at the player"];
    private static readonly string[] Answers = ["(nothing)", "Jumps", "Spins around", "Steps back", "Flashes", "Disappears"];
    private static readonly string[] Deaths = ["Until the player comes back", "Until the player wakes up", "For good"];
    private static readonly string[] Notices = ["Always", "When the player is near", "When it's on the screen"];
    private static readonly string[] Catches = ["Teleport the player", "Wake the player up", "Erase this event", "Nothing"];
    private static readonly string[] Speeds = ["As on its page", .. EventPage.SpeedNames];
    private static readonly (Ability Ability, Setting<Npc> Setting, string Text)[] Reactions =
    [
        (Ability.Kill, NpcSettings.Kill, "Kill it"), (Ability.Scare, NpcSettings.Scare, "Scare it away"), (Ability.Call, NpcSettings.Call, "Call it over"), (Ability.Stop, NpcSettings.Stop, "Stop it"),
        (Ability.Hide, NpcSettings.Hide, "Hide the player"),
    ];

    private readonly int[] _ids;
    private readonly MapEvent[] _others;
    private readonly NpcHabits _habits;
    private readonly IReadOnlyList<NpcPage> _pages;
    private readonly NpcEvents _npcs;
    private readonly NeedField _stops;
    private readonly GraphicPicker _graphics = new();
    private readonly bool _effects;
    private NpcPage? _only;
    private bool _onlyMade, _died;

    public NpcDialog(Workspace workspace, Map map, IEnumerable<MapEvent> events, NewRecords live) : base(workspace, map, live)
    {
        var db = workspace.Game!.Database;
        _ids = [.. events.Select(ev => NpcEvents.WatchedBy(map, ev, db) is > 0 and var owner ? owner : ev.Id).Distinct()];
        (_others, _stops, _effects) = ([.. map.Events.Values.Where(ev => ev.Pages.Exists(NpcEvents.PlayerUses))], new NeedField(workspace), workspace.EffectsOn);
        _habits = new NpcHabits(Live, workspace.EffectSystem, map.Id, _ids[0]);
        _npcs = Read(Live.Draft());
        var drawn = _npcs.Pages.Where(page => !page.Page.UsesTile).ToArray();
        _pages = drawn.Length == 0 && _ids.Length == 1 ? _npcs.Pages : drawn;
        var made = _npcs.Pages.Where(page => page.Made).ToArray();
        _onlyMade = made.Length > 0 && made.Length < _npcs.Pages.Count;
        if (_onlyMade && _ids.Length == 1 && made is [var one]) _only = one;
        Title = made.Length > 0 ? _ids.Length == 1 ? "Edit the NPC" : "Edit the NPCs" : TitleFor(_ids.Length > 1);
        Making = $"{(_ids.Length == 1 ? "the NPC" : Words.Counted(_ids.Length, "NPC"))} on map {map.Id:0000}";
        Choose();
    }

    public static string TitleFor(bool several) => several ? "Make the events NPCs" : "Make the event an NPC";

    protected override float Field => ImGui.GetContentRegionAvail().X;

    public override string Title { get; }

    public override string Making { get; }

    protected override Setting<Npc>[] All => NpcSettings.All;

    private NpcEvents Read(NewRecords draft) => new(draft, work.EffectSystem, _habits, _map.Id, _ids);

    private void Choose()
    {
        NpcPage[] chosen = _only != null ? [_only] : [.. _pages.Where(page => page.Made || !_onlyMade)];
        var usual = _habits.Usual.Copy();
        usual.Chase.OwnCommands = chosen.FirstOrDefault()?.ActsOnTouch == true;
        if (!_effects)
        {
            foreach (var (ability, _, _) in Reactions) usual.Let(ability, false);
            usual.Chase.Start = ChaseStart.EventUsed;
        }
        Show(chosen, usual);
        _stops.Value = _shown.Chase.Stops;
    }

    private static Dictionary<(int Event, int Page), Npc> Wanted(IEnumerable<(NpcPage Of, Npc To)> results) =>
        results.Where(result => !result.To.Equals(result.Of.Settings) && result.Of.HasRoom(result.To)).ToDictionary(result => result.Of.At, result => result.To);

    protected override void Make(NewRecords draft, IReadOnlyList<(NpcPage Of, Npc To)> results) => Read(draft).Make(Wanted(results));

    protected override void MakeAgain(NewRecords draft)
    {
        var npcs = Read(draft);
        npcs.Make(npcs.Pages.Where(page => page.Made).ToDictionary(page => page.At, page => page.Settings), again: true);
    }

    protected override bool Can(NpcPage of, Npc to) =>
        of.HasRoom(to) && to.Problem == null && ((int[])[to.Death.Wakes, to.Chase.Wakes]).All(wakes => wakes == 0 || work.Game!.Database.CommonEvents.ContainsKey(wakes));

    protected override string? Problem
    {
        get
        {
            if (_shown.Chases && !_stops.Ready) return "Pick what stops it.";
            var able = Results.FindAll(result => result.Of.HasRoom(result.To));
            if (able.Count == 0)
                return $"It needs a page with a character graphic{(Results.Count == 0 ? 0 : Results.Min(result => result.Of.SwitchesNeeded(result.To))) switch
                {
                    0 => "", 1 => " and room for one more switch in its conditions", _ => " and room for two more switches in its conditions",
                }}.";
            return !_npcs.HasSquares(Wanted(able)) ? "This map has no free square for the event that watches the player."
                : able.Select(result => result.To.Problem is { } problem && problem != result.Of.Settings.Problem ? problem : null).FirstOrDefault(problem => problem != null);
        }
    }

    protected override void DrawFields(Game game)
    {
        _label = LabelWidth("Starts chasing", "Sees an attack", "Weapons scare it", "Hide the player", "What it does", "Money animation", "Wake-up event", "Sound on noticing", "Can't move for");
        int columns = ColumnsFitting(Em(Column), _effects ? 3 : 2);
        bool wide = columns == 3;
        if (BeginColumns("##parts", columns, MathF.Min(Em(Column), DialogRoom.X)))
        {
            ImGui.TableNextColumn();
            DrawKind();
            if (_effects)
            {
                DrawReactions();
                DrawAttacked();
                if (!wide) DrawDying(game);
                ImGui.TableNextColumn();
            }
            DrawTalking();
            if (wide) DrawDying(game);
            if (wide || !_effects) ImGui.TableNextColumn();
            DrawChasing();
            DrawCatching(game);
            ImGui.EndTable();
        }
        _graphics.Draw(game, work);
    }

    private void DrawKind()
    {
        Heading("NPC");
        Row(NpcSettings.Kind, "Kind", () =>
        {
            bool chased = _shown.Chases;
            if (!Dropdown("##kind", ref _shown.Kind, Kinds) || _shown.Chases == chased || Chosen.Any(page => page.Settings.Dies)) return;
            if (_shown.Chases) _died = _shown.Dies;
            _shown.Let(Ability.Kill, !_shown.Chases && _died);
        });
        Row(NpcSettings.Start, "Starts chasing", () => Dropdown("##starts", ref _shown.Chase.Start, Starts), enabled: _effects);
        Row(NpcSettings.After, "Event", () =>
        {
            string Label(int row) => MapsTab.EventLabel(_others[row].Id, _others[row].Name);
            int after = Array.FindIndex(_others, ev => ev.Id == _shown.Chase.After);
            if (NamePicker.Pick("##after", after < 0 ? Words.None : Label(after), _others.Length, Label, after) is >= 0 and var picked) _shown.Chase.After = _others[picked].Id;
        });
        if (_effects) Row(NpcSettings.Seeing, "Sees an attack", () => Dropdown("##sees", ref _shown.Seeing, Witnesses), "What it does when another NPC on the map is attacked.");
        DrawChosen();
    }

    private void DrawChosen()
    {
        bool one = _ids.Length == 1;
        int Events(IEnumerable<NpcPage> pages) => pages.DistinctBy(page => page.Event.Id).Count();
        var able = Results.Where(result => result.Of.HasRoom(result.To)).Select(result => result.Of).ToArray();
        var made = _pages.Where(page => page.Made).ToArray();
        bool some = made.Length > 0 && made.Length < _pages.Count;
        if (one ? _npcs.Pages.Count > 1 : some)
        {
            string all = _only != null || able.Length == 0 || able.Length == Results.Count ? "All" : $"All with room in their conditions ({able.Length} of {Results.Count})";
            string only = one ? $"Only NPC pages ({made.Length} of {_pages.Count})" : $"Only NPCs ({Events(made)} of {_ids.Length})";
            Row(one ? "Page" : "Events");
            if (FittedCombo("##chosen", _only != null ? PageLine(_only.Page) : _onlyMade ? only : all))
            {
                if (ComboRow(all, _only == null && !_onlyMade)) Pick(null, onlyMade: false);
                if (some && ComboRow(only, _only == null && _onlyMade)) Pick(null, onlyMade: true);
                foreach (var page in one ? _npcs.Pages : [])
                    if (ComboRow(PageLine(page.Page), page == _only)) Pick(page, _onlyMade);
                ImGui.EndCombo();
            }
        }
        int events = _onlyMade ? Events(made) : _ids.Length;
        if (one || able.Length == 0 || Events(able) == events) return;
        FormLabel("Able", _label);
        TextFitted(Yellow, $"{Events(able)} of {events}");
        Tip("The others have no page with a character graphic and room for more switches in its conditions.");
    }

    private void Pick(NpcPage? only, bool onlyMade)
    {
        (_only, _onlyMade) = (only, onlyMade);
        Choose();
    }

    private void DrawReactions()
    {
        Heading("What effects can do to it");
        var items = work.Records(DbSections.Items);
        foreach (var (ability, setting, text) in Reactions)
        {
            bool on = _shown.To(ability);
            bool counts = ability != Ability.Hide || Results.Exists(result => result.Of.HidesFrom(result.To));
            string? help = !counts ? "It doesn't come after the player."
                : ability == Ability.Kill && _shown is { Kind: NpcKind.Docile, Chase.Start: not ChaseStart.EventUsed } ? "The first attack makes it chase the player, and the second one kills it." : null;
            if (Tick(setting, text, "", ref on, help, enabled: counts)) _shown.Let(ability, on);
            ImGui.SameLine(0, InnerGap);
            TextFitted(Gray, work.EffectSystem.WithAbility[ability] is var with && with.Any() ? string.Join(", ", with.Select(items.Name)) : "(no effect yet)");
        }
        Tick(NpcSettings.FearsWeapons, "Weapons scare it", "", ref _shown.FearsWeapons, "It runs away while the player has a weapon equipped.");
    }

    private void DrawTalking()
    {
        Section("When the player talks to it", NpcSettings.Voice);
        Row(NpcSettings.Voice, "Sound", () => _form.Sound("voice", ref _shown.Talk.Voice, Field));
        Row(NpcSettings.Answer, "What it does", () => Dropdown("##answer", ref _shown.Talk.Answer, Answers));
        Row(NpcSettings.TalkRuns, "Common event", () => CommonEvent("##talk_runs", ref _shown.Talk.Runs));
    }

    private void DrawAttacked()
    {
        Section("When it's attacked", NpcSettings.Animation);
        Row(NpcSettings.Animation, "Animation", () => Animation("##hurt_animation", ref _shown.Death.Animation));
        Row(NpcSettings.Scream, "Sound", () => _form.Sound("hurt", ref _shown.Death.Sound, Field));
    }

    private void DrawDying(Game game)
    {
        var death = _shown.Death;
        Section("When it dies", NpcSettings.Money);
        Row(NpcSettings.Money, "Money", () =>
        {
            if (WholeNumber("##money", ref death.Money)) death.Money = Math.Max(0, death.Money);
            ImGui.BeginDisabled(death.Money == 0);
            ImGui.SameLine(0, InnerGap);
            InlineLabel(Gray, "1 time in", InnerGap);
            ImGui.SetNextItemWidth(ShortNumberWidth);
            if (WholeNumber("##odds", ref death.OneIn)) death.OneIn = Math.Max(1, death.OneIn);
            ImGui.EndDisabled();
        }, width: NumberWidth);
        Row(NpcSettings.MoneyAnimation, "Money animation", () => Animation("##money_animation", ref death.MoneyAnimation));
        Row(NpcSettings.DeathRuns, "Common event", () => CommonEvent("##death_runs", ref death.Runs));
        Row(NpcSettings.Stays, "Stays dead", () => Dropdown("##stays", ref death.Stays, Deaths));
        Row(NpcSettings.Revives, "Wake-up event", () => CommonEvent("##death_wakes", ref death.Wakes), "The common event that wakes the player up. It brings the NPC back.");
        Row(NpcSettings.Body, "Leaves behind", () => _graphics.Field(game, work, BodyField, "Leaves behind", GraphicKind.Character, ref death.Body, ref death.BodyPlace));
    }

    private void DrawChasing()
    {
        var chase = _shown.Chase;
        Section("Chasing", NpcSettings.Notices);
        Row(NpcSettings.Notices, "Chases", () => Dropdown("##notices", ref chase.Notices, Notices));
        Row(NpcSettings.Distance, "Distance", () =>
        {
            if (WholeNumber("##distance", ref chase.Distance)) chase.Distance = Math.Max(1, chase.Distance);
            Unit("squares or closer");
        }, width: ShortNumberWidth);
        Tick(NpcSettings.Facing, "", "Only when it's facing the player", ref chase.Facing);
        Tick(NpcSettings.Keeps, "", "Never gives up once it has noticed them", ref chase.Keeps);
        Row(NpcSettings.Stops, "Stops while", () =>
        {
            _stops.Draw("##stops", Field);
            chase.Stops = _stops.Value;
        });
        Row(NpcSettings.Speed, "Speed", () => Dropdown("##speed", ref chase.Speed, Speeds));
        Row(NpcSettings.Noticing, "Sound on noticing", () => _form.Sound("noticing", ref chase.Noticing, Field));
    }

    private void DrawCatching(Game game)
    {
        var chase = _shown.Chase;
        Section("When it catches the player", NpcSettings.Catching);
        Row(NpcSettings.Catching, "Sound", () => _form.Sound("catching", ref chase.Catching, Field));
        Row(NpcSettings.Holds, "Can't move for", () =>
        {
            if (WholeNumber("##holds", ref chase.Holds)) chase.Holds = Math.Max(0, chase.Holds);
            Unit("x0.1 sec");
        }, width: ShortNumberWidth);
        Tick(NpcSettings.OwnCommands, "", "Run the page's own commands", ref chase.OwnCommands);
        Row(NpcSettings.CaughtRuns, "Common event", () => CommonEvent("##caught_runs", ref chase.Runs));
        Row(NpcSettings.Catch, "At the end", () => Dropdown("##catch", ref chase.Catch, Catches));
        if (chase.Catch == ChaseCatch.WakeUp) Row(NpcSettings.Wakes, "Wake-up event", () => CommonEvent("##wakes", ref chase.Wakes), "The common event that wakes the player up.");
        else Row(NpcSettings.Place, "Place", () => Place(game, ref chase.To, Field));
    }
}
