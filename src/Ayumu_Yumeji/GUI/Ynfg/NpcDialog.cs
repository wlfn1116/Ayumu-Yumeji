using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class NpcDialog : EventDialog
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
    private static readonly (Ability Ability, string Text)[] Reactions =
        [(Ability.Kill, "Kill it"), (Ability.Scare, "Scare it away"), (Ability.Call, "Call it over"), (Ability.Stop, "Stop it"), (Ability.Hide, "Hide the player")];

    private readonly Npc _npc;
    private readonly IReadOnlyList<MapEvent> _events;
    private readonly MapEvent[] _others;
    private readonly NeedField _stops;
    private readonly GraphicPicker _graphics = new();
    private readonly bool _effects;

    public NpcDialog(Workspace workspace, Map map, IReadOnlyList<MapEvent> events) : base(workspace, events.Count == 1 ? "Make the event an NPC" : "Make the events NPCs")
    {
        (_events, _others, _stops, _effects) = (events, [.. map.Events.Values], new NeedField(workspace), workspace.EffectsOn);
        _npc = new Npc(workspace.Game!, workspace.FullIndex!, workspace.EffectSystem.Abilities, map, events);
        _npc.Chase.To = (map.Id, events[0].X, events[0].Y);
        Making = $"{(events.Count == 1 ? "the NPC" : Words.Counted(events.Count, "NPC"))} on map {map.Id:0000}";
        if (_effects) return;
        _npc.To.Clear();
        _npc.Chase.Start = ChaseStart.EventUsed;
    }

    protected override float Field => ImGui.GetContentRegionAvail().X;

    public override string Making { get; }

    public override List<EventChange> Make(NewRecords records)
    {
        _npc.Chase.Stops = _stops.Of(records);
        return _npc.Make(records);
    }

    protected override string? Fields(Game game)
    {
        _label = LabelWidth("Starts chasing", "Sees an attack", "Weapons scare it", "Hide the player", "What it does", "Money animation", "Wake-up event", "Sound on noticing", "Can't move for");
        bool wide = _effects && ImGui.GetMainViewport().WorkSize.X > Em(Column * 3f + 6f);
        if (BeginColumns("##parts", wide ? 3 : 2, Em(Column)))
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
            ImGui.BeginDisabled(_npc.Kind == NpcKind.Normal);
            DrawChasing(_npc.Chase);
            DrawCatching(game, _npc.Chase);
            ImGui.EndDisabled();
            ImGui.EndTable();
        }
        _graphics.Draw(game, work);
        _npc.Chase.Stops = _stops.Shape;
        return _stops.Ready ? _npc.Problem : "Pick what stops it.";
    }

    private void DrawKind()
    {
        Heading("NPC");
        Row("Kind");
        int kind = (int)_npc.Kind, start = (int)_npc.Chase.Start, seeing = (int)_npc.Seeing;
        if (Dropdown("##kind", ref kind, Kinds)) _npc.Kind = (NpcKind)kind;
        ImGui.BeginDisabled(_npc.Kind != NpcKind.Docile);
        ImGui.BeginDisabled(!_effects);
        Row("Starts chasing");
        if (Dropdown("##starts", ref start, Starts)) _npc.Chase.Start = (ChaseStart)start;
        ImGui.EndDisabled();
        ImGui.BeginDisabled(_npc.Chase.Start != ChaseStart.EventUsed);
        Row("Event");
        string Label(int row) => MapsTab.EventLabel(_others[row].Id, _others[row].Name);
        int after = _npc.Chase.After == null ? -1 : Array.IndexOf(_others, _npc.Chase.After);
        if (NamePicker.Pick("##after", after < 0 ? Words.None : Label(after), _others.Length, Label, after) is >= 0 and var picked) _npc.Chase.After = _others[picked];
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        if (_effects)
        {
            ImGui.BeginDisabled(_npc.Kind != NpcKind.Normal);
            Row("Sees an attack");
            if (Dropdown("##sees", ref seeing, Witnesses)) _npc.Seeing = (NpcWitness)seeing;
            Tip("What it does when another NPC on the map is attacked.", disabled: true);
            ImGui.EndDisabled();
        }
        if (_npc.Pages.Count > 1) DrawPage();
        if (_npc.Able is > 0 and var able && able < _events.Count)
        {
            FormLabel("Events", _label);
            TextFitted(Yellow, $"{able} of {_events.Count}");
            Tip("The others have no page with a character graphic and room for more switches in its conditions.");
        }
    }

    private void DrawPage()
    {
        var (able, drawn) = _npc.AllPages;
        string all = able == 0 || able == drawn ? "All" : $"All with room in their conditions ({able} of {drawn})";
        Row("Page");
        if (!FittedCombo("##page", _npc.Only == null ? all : PageLine(_npc.Only))) return;
        if (ComboRow(all, _npc.Only == null)) _npc.Only = null;
        foreach (var page in _npc.Pages)
            if (ComboRow(PageLine(page), page == _npc.Only)) _npc.Only = page;
        ImGui.EndCombo();
    }

    private void DrawReactions()
    {
        Heading("What effects can do to it");
        var items = work.Records(DbSections.Items);
        foreach (var (ability, text) in Reactions)
        {
            bool on = _npc.To.Contains(ability);
            FormLabel(text, _label);
            if (ImGui.Checkbox(Id("##", text), ref on))
                if (on) _npc.To.Add(ability);
                else _npc.To.Remove(ability);
            if (ability == Ability.Kill && _npc is { Kind: NpcKind.Docile, Chase.Start: not ChaseStart.EventUsed }) Tip("The first attack makes it chase the player, and the second one kills it.");
            ImGui.SameLine(0, InnerGap);
            TextFitted(Gray, work.EffectSystem.WithAbility[ability] is var with && with.Any() ? string.Join(", ", with.Select(items.Name)) : "(no effect yet)");
        }
        ImGui.BeginDisabled(_npc.Kind != NpcKind.Normal || !_npc.Dies);
        FormLabel("Weapons scare it", _label);
        ImGui.Checkbox("##fears", ref _npc.FearsWeapons);
        Tip("It runs away while the player has a weapon equipped.", disabled: true);
        ImGui.EndDisabled();
    }

    private void DrawTalking()
    {
        var talk = _npc.Talk;
        ImGui.BeginDisabled(!_npc.Talks);
        Heading("When the player talks to it");
        SoundRow("Sound", "voice", ref talk.Voice);
        Row("What it does");
        int answer = (int)talk.Answer;
        if (Dropdown("##answer", ref answer, Answers)) talk.Answer = (NpcAnswer)answer;
        CommonEventRow("Common event", "##talk_runs", ref talk.Runs);
        ImGui.EndDisabled();
    }

    private void DrawAttacked()
    {
        ImGui.BeginDisabled(!_npc.Struck);
        Heading("When it's attacked");
        AnimationRow("Animation", "##hurt_animation", ref _npc.Death.Animation);
        SoundRow("Sound", "hurt", ref _npc.Death.Sound);
        ImGui.EndDisabled();
    }

    private void DrawDying(Game game)
    {
        var death = _npc.Death;
        ImGui.BeginDisabled(!_npc.Dies);
        Heading("When it dies");
        Row("Money", NumberWidth);
        if (ImGui.InputInt("##money", ref death.Money, 0, 0)) death.Money = Math.Max(0, death.Money);
        ImGui.BeginDisabled(death.Money == 0);
        ImGui.SameLine(0, InnerGap);
        InlineLabel(Gray, "1 time in", InnerGap);
        ImGui.SetNextItemWidth(ShortNumberWidth);
        if (ImGui.InputInt("##odds", ref death.OneIn, 0, 0)) death.OneIn = Math.Max(1, death.OneIn);
        AnimationRow("Money animation", "##money_animation", ref death.MoneyAnimation);
        ImGui.EndDisabled();
        CommonEventRow("Common event", "##death_runs", ref death.Runs);
        Row("Stays dead");
        int stays = (int)death.Stays;
        if (Dropdown("##stays", ref stays, Deaths)) death.Stays = (StaysDead)stays;
        ImGui.BeginDisabled(death.Stays != StaysDead.ThisDream);
        CommonEventRow("Wake-up event", "##death_wakes", ref death.Wakes);
        Tip("The common event that wakes the player up. It brings the NPC back.", disabled: true);
        ImGui.EndDisabled();
        ImGui.BeginDisabled(death.Stays == StaysDead.ThisVisit);
        FormLabel("Leaves behind", _label);
        _graphics.Field(game, work, BodyField, "Leaves behind", GraphicKind.Character, ref death.Body, ref death.BodyPlace);
        ImGui.EndDisabled();
        ImGui.EndDisabled();
    }

    private void DrawChasing(Chase chase)
    {
        Heading("Chasing");
        Row("Chases");
        int notices = (int)chase.Notices;
        if (Dropdown("##notices", ref notices, Notices)) chase.Notices = (ChaseNotices)notices;
        ImGui.BeginDisabled(chase.Notices != ChaseNotices.Near);
        Row("Distance", ShortNumberWidth);
        if (ImGui.InputInt("##distance", ref chase.Distance, 0, 0)) chase.Distance = Math.Max(1, chase.Distance);
        Unit("squares or closer");
        ImGui.EndDisabled();
        FormLabel("", _label);
        ImGui.Checkbox("Only when it's facing the player", ref chase.Facing);
        FormLabel("", _label);
        ImGui.BeginDisabled(chase.Notices == ChaseNotices.Always && !chase.Facing);
        ImGui.Checkbox("Never gives up once it has noticed them", ref chase.Keeps);
        ImGui.EndDisabled();
        FormLabel("Stops while", _label);
        _stops.Draw("##stops", Field);
        Row("Speed");
        Dropdown("##speed", ref chase.Speed, Speeds);
        SoundRow("Sound on noticing", "noticing", ref chase.Noticing);
    }

    private void DrawCatching(Game game, Chase chase)
    {
        Heading("When it catches the player");
        SoundRow("Sound", "catching", ref chase.Catching);
        Row("Can't move for", ShortNumberWidth);
        if (ImGui.InputInt("##holds", ref chase.Holds, 0, 0)) chase.Holds = Math.Max(0, chase.Holds);
        Unit("x0.1 sec");
        FormLabel("", _label);
        ImGui.Checkbox("Run the page's own commands", ref chase.OwnCommands);
        CommonEventRow("Common event", "##caught_runs", ref chase.Runs);
        Row("At the end");
        int how = (int)chase.Catch;
        if (Dropdown("##catch", ref how, Catches)) chase.Catch = (ChaseCatch)how;
        bool wakes = chase.Catch == ChaseCatch.WakeUp;
        FormLabel(wakes ? "Wake-up event" : "Place", _label);
        Destination(game, wakes, chase.Catch == ChaseCatch.Transfer, ref chase.Wakes, ref chase.To, Field);
    }
}
