using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Playtest
{
    public const string Normal = "normal", NewGame = "new", LoadSave = "load", ChangedSave = "changed";
    private static readonly string[] ModeKeys = [Normal, NewGame, LoadSave, ChangedSave];
    private static readonly string[] ModeNames = ["Normal", "New game", "Load savegame", "Load savegame with changes"];

    private const string NeedsPlayer = $"Needs EasyRPG Player. {GetPlayer}";
    private const string StartTick = "Replace party starting position", PartyTick = "Replace initial party";
    private const string ProblemPopup = "Playtest";
    private const uint StartField = 1;

    private readonly DiskCheck _player = new();
    private readonly PlacePicker _place = new();
    private (int Map, int X, int Y, int Version, int Translation) _lineOf = (-1, 0, 0, -1, -1);
    private string _line = "";
    private readonly List<int> _slots = [];
    private string? _slotsProblem;
    private (int Slot, string Text) _save = (0, "");

    private static float TickColumn => MathF.Max(OptionRow.ControlWidth(StartTick, null), OptionRow.ControlWidth(PartyTick, null));

    private static float MemberWidth => Em(8f);
    private static float MembersWidth => MemberWidth * ActorIds.Length + InnerGap * (ActorIds.Length - 1);

    private bool HasPlayer(Workspace work, Game game) =>
        _player.Problem($"{game.Folder}|{work.Settings.EasyRpgPlayer}", () => Player(work, game) == null ? NeedsPlayer : "").Length == 0 && _player.Answered;

    public static void DrawProblem(Workspace work, bool onDialog = false)
    {
        if (work.PlayProblem is not { } problem) return;
        if (!ImGui.IsPopupOpen(ProblemPopup))
        {
            if (AnyPopup && !onDialog) return;
            ImGui.OpenPopup(ProblemPopup);
        }
        if (MessageDialog(ProblemPopup, problem)) work.PlayProblem = null;
    }

    public static void Forget(Config.AppSettings s)
    {
        (s.PlayStart, s.PlayStartMap, s.PlayStartX, s.PlayStartY, s.PlayParty) = (false, 0, 0, 0, false);
        s.PlaySwitchesOn = s.PlaySwitchesOff = s.PlayVariables = "";
        s.PlayPartyActors.Clear();
        s.PlayPartyKits.Clear();
    }

    public void Rows(Workspace work, Game game, bool wraps)
    {
        var s = work.Settings;
        bool easy = HasPlayer(work, game);

        FactName("Playtest", framed: true);
        var screen = new OptionRow(OptionGap, wraps);
        screen.Checkbox("Fullscreen", ref s.PlayFullscreen);
        screen.Checkbox("Display title screen", ref s.PlayTitle);
        Tip("When off, the title screen shows its menu without the title picture.");

        BeginRow("Play mode", easy);
        var mode = new OptionRow(OptionGap, wraps);
        DrawMode(ref mode, s, easy, wraps);
        DrawSlot(ref mode, work, game);
        EndRow(easy ? null : NeedsPlayer);

        BeginRow("Options", easy);
        DrawOptions(s, easy, wraps);
        EndRow(easy ? null : NeedsPlayer);

        if (s.Experiment("changed_save")) DrawChanges(s, easy, wraps);

        bool starts = easy && s.PlayMode != LoadSave, joins = starts && s.PlayMode != ChangedSave;
        string unmet = !easy ? NeedsPlayer : starts ? "A loaded save keeps its own party." : "A loaded save keeps its own position and party.";
        BeginRow("", starts);
        DrawStart(work, game, wraps);
        EndRow(starts ? null : unmet);
        if (_place.Took(StartField, out int map, out int x, out int y)) (s.PlayStartMap, s.PlayStartX, s.PlayStartY) = (map, x, y);

        BeginRow("", joins);
        DrawParty(work, game, wraps);
        EndRow(joins ? null : unmet);
        if (!joins) WrappedText(Gray, unmet);
    }

    private static void BeginRow(string name, bool ready)
    {
        FactName(name, framed: true);
        ImGui.BeginGroup();
        ImGui.BeginDisabled(!ready);
    }

    private static void EndRow(string? tip)
    {
        ImGui.EndDisabled();
        ImGui.EndGroup();
        if (tip != null) Tip(tip, disabled: true);
    }

    private static void DrawMode(ref OptionRow row, Config.AppSettings s, bool easy, bool wraps)
    {
        bool changes = s.Experiment("changed_save");
        int mode = Math.Max(0, Array.IndexOf(ModeKeys, s.PlayMode));
        float width = changes ? ComboWidth(ModeNames) : Em(11f);
        if (wraps) width = MathF.Min(width, ImGui.GetContentRegionAvail().X);
        row.Place(width);
        ImGui.SetNextItemWidth(width);
        if (ImGui.BeginCombo("##play_mode", ModeNames[mode]))
        {
            for (int i = 0; i < ModeNames.Length; i++)
                if ((ModeKeys[i] != ChangedSave || changes) && ComboRow(ModeNames[i], i == mode)) s.PlayMode = ModeKeys[i];
            ImGui.EndCombo();
        }
        if (easy)
            Tip("Normal starts at the title screen.\nNew game starts a new game at once.\nLoad savegame loads the save picked beside it.\n" +
                "Load savegame with changes loads a copy of that save with the changes below. The copy is kept outside the game folder.");
    }

    private void DrawSlot(ref OptionRow row, Workspace work, Game game)
    {
        var s = work.Settings;
        const string label = "Save game";
        float width = Em(5f);
        row.Place(TextWidth(label) + InnerGap + width);
        ImGui.BeginDisabled(s.PlayMode is not (LoadSave or ChangedSave));
        InlineLabel(label, InnerGap);
        ImGui.SetNextItemWidth(width);
        if (_save.Slot != s.PlaySave) _save = (s.PlaySave, s.PlaySave.ToString("00"));
        if (ImGui.BeginCombo("##play_save", _save.Text))
        {
            if (ImGui.IsWindowAppearing())
            {
                _slots.Clear();
                _slots.AddRange(work.Saves(game, out _slotsProblem).Select(save => save.Slot));
            }
            if (_slots.Count == 0) WrappedText(Gray, _slotsProblem ?? "No saves", Em(30f));
            foreach (int slot in _slots)
                if (ComboRow(slot.ToString("00"), slot == s.PlaySave)) s.PlaySave = slot;
            ImGui.EndCombo();
        }
        ImGui.EndDisabled();
    }

    private static void DrawOptions(Config.AppSettings s, bool easy, bool wraps)
    {
        var options = new OptionRow(OptionGap, wraps);
        options.Checkbox("Disable music", ref s.PlayNoMusic);
        options.Checkbox("Disable sound effects", ref s.PlayNoSound);
        options.Checkbox("Disable RTP", ref s.PlayNoRtp);
        if (easy) Tip("Plays without the pictures and sounds of the Runtime Package.");
        options.Checkbox("Disable encounters", ref s.PlayNoEncounters);
        if (easy) Tip("Random battles never start. The game runs from a copy kept outside the game folder.");
    }

    private static void DrawChanges(Config.AppSettings s, bool easy, bool wraps)
    {
        BeginRow("Changes", easy && s.PlayMode == ChangedSave);
        var boxes = new OptionRow(OptionGap, wraps);
        ChangeBox(ref boxes, "Switches on", "##play_switches_on", "12, 40-45", ref s.PlaySwitchesOn);
        ChangeBox(ref boxes, "off", "##play_switches_off", "", ref s.PlaySwitchesOff);
        ChangeBox(ref boxes, "Variables", "##play_variables", "3=10, 7=2", ref s.PlayVariables);
        EndRow("Switches to turn on and off, as numbers or ranges like 40-45, and variables to set, as pairs like 3=10.");
    }

    private static void ChangeBox(ref OptionRow boxes, string label, string id, string hint, ref string value)
    {
        float width = Em(8f);
        boxes.Place(TextWidth(label) + InnerGap + width);
        InlineLabel(label, InnerGap);
        ImGui.SetNextItemWidth(width);
        InputHint(id, hint, ref value);
    }

    private void DrawStart(Workspace work, Game game, bool wraps)
    {
        var s = work.Settings;
        float inner = InnerGap;
        if (Replace(StartTick, ref s.PlayStart, inner) && s.PlayStart &&
            !(game.Tree.Maps.TryGetValue(s.PlayStartMap, out var set) && set.IsMap))
            (s.PlayStartMap, s.PlayStartX, s.PlayStartY) = game.Tree.StartOf(0);
        var start = s.PlayStart ? (s.PlayStartMap, s.PlayStartX, s.PlayStartY) : game.Tree.StartOf(0);
        var of = (start.Item1, start.Item2, start.Item3, work.GameVersion, work.TranslationVersion);
        if (of != _lineOf) (_lineOf, _line) = (of, work.Text?.Place(start.Item1, start.Item2, start.Item3) ?? "");
        ImGui.BeginDisabled(!s.PlayStart);
        const string pick = "...##play_start_pick";
        if (wraps && ImGui.GetContentRegionAvail().X < Em(10f)) ImGui.NewLine();
        float room = wraps ? MathF.Min(MembersWidth, ImGui.GetContentRegionAvail().X) : MembersWidth;
        ImGui.SetNextItemWidth(room - inner - ButtonWidth(pick));
        Input("##play_start", ref _line, ImGuiInputTextFlags.ReadOnly);
        bool ask = DoubleClicked();
        ImGui.SameLine(0, inner);
        ask |= ImGui.Button(pick);
        if (ask) _place.Ask(StartField, "Party starting position", s.PlayStartMap, s.PlayStartX, s.PlayStartY);
        ImGui.EndDisabled();
    }

    private void DrawParty(Workspace work, Game game, bool wraps)
    {
        var s = work.Settings;
        float inner = InnerGap, width = TickColumn + inner + MembersWidth;
        bool scrolls = wraps && width > ImGui.GetContentRegionAvail().X;
        if (scrolls)
        {
            ImGui.SetNextWindowContentSize(new Vector2(width, 0f));
            ImGui.BeginChild("##party", Vector2.Zero, ImGuiChildFlags.AutoResizeY | ImGuiChildFlags.NavFlattened, ImGuiWindowFlags.HorizontalScrollbar);
        }
        if (Replace(PartyTick, ref s.PlayParty, inner) && s.PlayParty && s.PlayPartyActors.Count == 0)
            s.PlayPartyActors.AddRange(InitialParty(game));
        ImGui.BeginDisabled(!s.PlayParty);
        DrawMembers(work, s.PlayParty ? s.PlayPartyActors : InitialParty(game), inner);
        ImGui.EndDisabled();
        if (s.PlayParty) DrawKits(work, game, s.PlayPartyActors, inner);
        if (scrolls) ImGui.EndChild();
    }

    private static bool Replace(string label, ref bool value, float inner)
    {
        bool changed = ImGui.Checkbox(label, ref value);
        ImGui.SameLine(0, inner + TickColumn - OptionRow.ControlWidth(label, null));
        return changed;
    }

    public void Dialogs(Workspace work, Game game) => _place.Draw(game, work);

    public void Release() => _place.Release();
}
