using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class PlayerSettings
{
    private const string Title = "Player settings", RuntimeFile = "RPG_RT.ini", PlayerFile = RuntimeLimits.PlayerFile, PatchSection = RuntimeLimits.PatchSection,
                         DestinyFile = "Destiny.dll";
    private const int DefaultWidth = 320, DefaultHeight = 240, MostSize = PlayerLimits.MostShort;
    private bool _open;
    private string _failed = "";
    private readonly Dictionary<string, int> _values = [], _was = [];
    private string _engine = "", _enginePath = "", _wasEngine = "", _wasEnginePath = "";
    private Players _players, _wasPlayers;
    private bool _overridden;

    private enum Kind { Tick, Switch, Variable }

    private sealed record Entry(string File, string Section, string Key, string Label, Kind Kind, string Note = "")
    {
        public string Id => $"{Section}.{Key}";
    }

    private static readonly Entry NewGame = new(PlayerFile, "Game", "NewGame", "Start new game", Kind.Tick, "Skips the title screen and starts a new game directly."),
        FakeResolution = new(PlayerFile, "Game", "FakeResolution", "Fake resolution", Kind.Tick, "Makes games run on higher resolutions, with some success."),
        ScreenWidth = new(RuntimeFile, "RPG_RT", "WinW", "Screen width", Kind.Tick), ScreenHeight = new(RuntimeFile, "RPG_RT", "WinH", "Screen height", Kind.Tick);

    private static Entry Patch(string key, string label, Kind kind, string note = "") => new(PlayerFile, PatchSection, key, label, kind, note);

    private static readonly Entry[] Ticks =
    [
        Patch("EasyRPG", "EasyRPG extensions", Kind.Tick, "Turns on the EasyRPG engine extensions."),
        Patch("DynRPG", "DynRPG", Kind.Tick),
        Patch("Maniac", "Maniac Patch", Kind.Tick),
        Patch("CommonThisEvent", "This Event in common events", Kind.Tick, "Supports This Event in common events."),
        Patch("PicUnlock", "Pictures during messages", Kind.Tick, "Allows picture commands while a message is shown."),
        Patch("KeyPatch", "Ineluki Key Patch", Kind.Tick),
        Patch("RPG2k3Commands", "RPG Maker 2003 commands", Kind.Tick, "Turns on the RPG Maker 2003 event commands."),
        Patch("PowerMode2003", "Power Mode 2003", Kind.Tick),
    ];

    private static readonly Entry[] Pickers =
    [
        Patch("AntiLagSwitch", "Anti-lag switch", Kind.Switch, "Event pages are not refreshed while this switch is on."),
        Patch("EncounterAlert.Switch", "Encounter alert switch", Kind.Switch, "Turns on for a random battle, which is then skipped. The troop is stored in the variable beside it."),
        Patch("EncounterAlert.Var", "Encounter alert variable", Kind.Variable, "Holds the troop of a random battle, which is then skipped."),
        Patch("DirectMenu", "Direct menu", Kind.Variable, "Opens the menu at a subscreen. This variable holds the subscreen and the next one the actor."),
        Patch("BetterAEP", "BetterAEP", Kind.Variable, "Emulates BetterAEP, often used for custom title screens."),
        Patch("MonSca.MaxHP", "Monster HP", Kind.Variable, "Scales enemy HP by the value of this variable."),
        Patch("MonSca.MaxSP", "Monster MP", Kind.Variable, "Scales enemy MP by the value of this variable."),
        Patch("MonSca.Attack", "Monster attack", Kind.Variable, "Scales enemy attack by the value of this variable."),
        Patch("MonSca.Defense", "Monster defense", Kind.Variable, "Scales enemy defense by the value of this variable."),
        Patch("MonSca.Spirit", "Monster spirit", Kind.Variable, "Scales enemy spirit by the value of this variable."),
        Patch("MonSca.Agility", "Monster agility", Kind.Variable, "Scales enemy agility by the value of this variable."),
        Patch("MonSca.Experience", "Monster EXP", Kind.Variable, "Scales the EXP an enemy gives by the value of this variable."),
        Patch("MonSca.Money", "Monster money", Kind.Variable, "Scales the money an enemy gives by the value of this variable."),
        Patch("MonSca.ItemId", "Monster item", Kind.Variable, "Scales the item an enemy gives by the value of this variable."),
        Patch("MonSca.ItemDropRate", "Monster item drop rate", Kind.Variable, "Scales the item drop rate by the value of this variable."),
        Patch("MonSca.LevelScaling", "Monster level scaling", Kind.Variable, "Scales enemies with the alternate formula."),
        Patch("MonSca.Plus", "Monster scaling by position", Kind.Variable, "Scales enemies individually, by their place in the troop."),
        Patch("EXPlus.VarExpBoost", "EXP boost", Kind.Variable, "Boosts the EXP of the party by the percentage in this variable."),
        Patch("EXPlus.VarActorInParty", "Actor in party", Kind.Variable, "Sets the party place of the actors given to this variable."),
        Patch("GuardRevamp.NormalDefense", "Normal defense", Kind.Variable, "Changes the damage calculation for a normal defense."),
        Patch("GuardRevamp.StrongDefense", "Strong defense", Kind.Variable, "Changes the damage calculation for a strong defense."),
    ];

    private static readonly Entry[] Boxes = [NewGame, FakeResolution, .. Ticks], Written = [.. Boxes, .. Pickers];

    private static readonly (string Value, string Name)[] Engines = [("", "Automatic"), .. RuntimeLimits.Engines];

    public void Ask(Game game, Workspace work) => _open = Load(game, work);

    private static int Parse(string? text) =>
        text == null ? 0 : int.TryParse(text, out int number) ? number : text.ToLowerInvariant() is "true" or "yes" or "on" ? 1 : 0;

    private bool Load(Game game, Workspace work)
    {
        if (work.TryRead("the player settings", () => (IniText[])[game.Ini(RuntimeFile), game.Ini(PlayerFile)]) is not [var runtime, var player]) return false;
        var encoding = game.IniEncoding;
        string? Read(Entry entry) => (entry.File == RuntimeFile ? runtime : player).Get(entry.Section, entry.Key, encoding);
        _values.Clear();
        _was.Clear();
        foreach (var entry in Written)
            _was[entry.Id] = _values[entry.Id] = Parse(Read(entry));
        _was[ScreenWidth.Id] = _values[ScreenWidth.Id] = Read(ScreenWidth) is { } width ? Parse(width) : DefaultWidth;
        _was[ScreenHeight.Id] = _values[ScreenHeight.Id] = Read(ScreenHeight) is { } height ? Parse(height) : DefaultHeight;
        _engine = _wasEngine = player.Get("Game", "Engine", encoding) ?? "";
        _enginePath = _wasEnginePath = player.Get("Game", "EnginePath", encoding) ?? "";
        _overridden = Array.Exists(RuntimeLimits.PatchKeys, key => player.Get(PatchSection, key, encoding) != null);
        if (!_overridden)
            foreach (var (key, _) in game.Runtime.Detected)
                if (Array.Find(Ticks, entry => entry.Key == key) is { } found) _was[found.Id] = _values[found.Id] = 1;
        _players = _wasPlayers = game.Runtime.Targets;
        _failed = "";
        return true;
    }

    private bool Changed(Entry entry) => _values[entry.Id] != _was[entry.Id];

    private bool PatchEdited => Array.Exists(Ticks, Changed) || Array.Exists(Pickers, Changed);

    private bool EngineAdded => _engine.Length > 0 && _wasEngine.Length == 0;

    private bool DestinyKept(Game game) =>
        !_overridden && !PatchEdited && !(EngineAdded && game.Runtime.Detected.Keys.Any(key => _values.GetValueOrDefault($"{PatchSection}.{key}") != 0));

    private static Players Toggle(Players players, Players one, bool on) =>
        (on ? players | one : players & ~one) is var next && next != Players.None ? next : players;

    private string? Apply(Workspace work, Game game)
    {
        const string runsOnFailed = "Could not save which players the game runs on: ", settingsFailed = "Could not write the player settings: ";
        if (_players != _wasPlayers)
        {
            try { work.Data.SetRunsOn(_players); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                work.Log.LogError(runsOnFailed + ex.Message);
                return ex.Message;
            }
            game.Players = _wasPlayers = _players;
            work.GameChanged();
            work.Solved(runsOnFailed);
            work.Log.Log("Changed which players the game runs on.");
        }
        var edits = new List<(string File, string Section, string Key, string Value)>();
        foreach (var entry in Written)
            if (Changed(entry)) edits.Add((entry.File, entry.Section, entry.Key, entry.Kind == Kind.Tick ? (_values[entry.Id] != 0 ? "1" : "0") : _values[entry.Id].ToString()));
        if (_engine != _wasEngine) edits.Add((PlayerFile, "Game", "Engine", _engine));
        if (_enginePath != _wasEnginePath) edits.Add((PlayerFile, "Game", "EnginePath", _enginePath));
        if (_values[ScreenWidth.Id] != _was[ScreenWidth.Id] || _values[ScreenHeight.Id] != _was[ScreenHeight.Id])
            foreach (var entry in (Entry[])[ScreenWidth, ScreenHeight]) edits.Add((entry.File, entry.Section, entry.Key, _values[entry.Id].ToString()));
        if (!_overridden && (PatchEdited || EngineAdded))
            foreach (var (key, value) in game.Runtime.Detected)
                if (!edits.Exists(edit => edit.Section == PatchSection && edit.Key == key) && _values.GetValueOrDefault($"{PatchSection}.{key}") != 0)
                    edits.Add((PlayerFile, PatchSection, key, value.ToString()));
        if (edits.Count == 0 || work.ReadOnly) return null;
        try
        {
            foreach (var file in edits.Select(edit => edit.File).Distinct())
                game.EditIni(file, ini =>
                {
                    foreach (var (_, section, key, value) in edits.Where(edit => edit.File == file)) ini.Set(section, key, game.IniEncoding.GetBytes(value));
                }, work.Settings.SaveBackups);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError(settingsFailed + ex.Message);
            return ex.Message;
        }
        work.GameChanged();
        work.Solved(settingsFailed);
        work.Log.Log("Changed the player settings.");
        return null;
    }

    public void Draw(Game game, Workspace work)
    {
        bool appearing = OpenAsked(Title, ref _open);
        if (!BeginDialog(Title)) return;
        bool destiny = game.FileOf(DestinyFile) != null;

        DrawTargets(game);
        ImGui.BeginDisabled(work.ReadOnly);
        DrawScreen(appearing);
        ImGui.Spacing();
        GroupTitle("Patches");
        DrawPatches(game, destiny);
        GroupTitle("Switches and variables");
        DrawPickers(work);
        ImGui.EndDisabled();

        if (destiny && !_overridden && !DestinyKept(game)) ColoredText(Yellow, "EasyRPG Player stops using Destiny.dll once EasyRPG.ini sets a patch.");
        if (_failed.Length > 0) ColoredText(Red, _failed);
        ImGui.Spacing();
        if (Theme.PrimaryButton("OK", DialogButton) | EnterInBox())
        {
            _failed = Apply(work, game) ?? "";
            if (_failed.Length == 0) ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
    }

    private const float PathBeside = 48f, PickerName = 9f;

    private static float WideGap => ImGui.GetStyle().ItemSpacing.X * 2f;

    private void DrawTargets(Game game)
    {
        var runtime = game.Runtime;
        InlineLabel("Runs on", InnerGap);
        Tip("The players the game is meant to run on. Lavender notes in the editor name the ones that won't run something.");
        ImGui.BeginDisabled(!runtime.HasRpgRt);
        bool own = (_players & Players.RpgRt) != 0;
        if (ImGui.Checkbox("This game's RPG_RT", ref own)) _players = Toggle(_players, Players.RpgRt, own);
        ImGui.EndDisabled();
        ImGui.SameLine(0, InnerGap);
        ColoredText(Gray, runtime.HasRpgRt ? runtime.RpgRtName : game.FileOf("RPG_RT.exe") != null ? "Its RPG_RT.exe is EasyRPG Player" : "No RPG_RT.exe in the game folder");
        ImGui.SameLine(0, WideGap);
        bool easy = (_players & Players.EasyRpg) != 0;
        if (ImGui.Checkbox("EasyRPG Player", ref easy)) _players = Toggle(_players, Players.EasyRpg, easy);
        Tip("With the engine and patches below. Without a patch setting in EasyRPG.ini, EasyRPG Player finds the patches itself, as ticked.");
    }

    private void DrawScreen(bool appearing)
    {
        InlineLabel("Screen size", InnerGap);
        DrawSize(ScreenWidth);
        ImGui.SameLine(0, InnerGap);
        InlineLabel("x", InnerGap);
        DrawSize(ScreenHeight);

        ImGui.SameLine(0, WideGap);
        InlineLabel("Engine", InnerGap);
        int engine = Array.FindIndex(Engines, known => known.Value.Equals(_engine, StringComparison.OrdinalIgnoreCase));
        ImGui.SetNextItemWidth(Em(14f));
        if (FittedCombo("##player_engine", engine >= 0 ? Engines[engine].Name : _engine))
        {
            foreach (var (value, name) in Engines)
                if (ComboRow(name, value.Equals(_engine, StringComparison.OrdinalIgnoreCase))) _engine = value;
            ImGui.EndCombo();
        }
        Tip("The engine the game was made with. Automatic reads it from the game's RPG_RT.exe.");

        if (DialogRoom.X > Em(PathBeside)) ImGui.SameLine(0, WideGap);
        InlineLabel("Engine path", InnerGap);
        ImGui.SetNextItemWidth(Fill);
        if (appearing) ImGui.SetKeyboardFocusHere();
        InputHint("##player_engine_path", "RPG_RT.exe", ref _enginePath);
        Tip("The program the engine is detected from, instead of the game's RPG_RT.exe.");
    }

    private void DrawPatches(Game game, bool destiny)
    {
        if (!ImGui.BeginTable("##player_ticks", ColumnsFitting(Widest(Boxes, entry => OptionRow.ControlWidth(entry.Label, null)), 3), ImGuiTableFlags.SizingFixedFit)) return;
        foreach (var entry in Boxes)
        {
            ImGui.TableNextColumn();
            DrawTick(entry);
        }
        if (destiny)
        {
            ImGui.TableNextColumn();
            bool kept = DestinyKept(game);
            ImGui.BeginDisabled();
            ImGui.Checkbox("Destiny Patch", ref kept);
            ImGui.EndDisabled();
            Tip("EasyRPG Player uses the game's Destiny.dll only while EasyRPG.ini sets no patch.", disabled: true);
        }
        ImGui.EndTable();
    }

    private static float Widest(Entry[] entries, Func<Entry, float> width)
    {
        float widest = 0f;
        foreach (var entry in entries) widest = MathF.Max(widest, width(entry));
        return widest;
    }

    private void DrawPickers(Workspace work)
    {
        float picker = InnerGap + NumberWidth + InnerGap + Em(PickerName);
        int across = ColumnsFitting(Widest(Pickers, entry => TextWidth(entry.Label)) + picker, 2);
        if (!ImGui.BeginTable("##player_pickers", across * 2, ImGuiTableFlags.SizingFixedFit)) return;
        foreach (var entry in Pickers)
        {
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(entry.Label);
            Tip(entry.Note);
            ImGui.TableNextColumn();
            int value = _values[entry.Id];
            var names = work.Records(entry.Kind == Kind.Switch ? DbSections.Switches : DbSections.Variables);
            if (NamePicker.Number(entry.Id, ref value, names, Em(PickerName), zero: Words.None)) _values[entry.Id] = value;
        }
        ImGui.EndTable();
    }

    private void DrawSize(Entry entry)
    {
        int value = _values[entry.Id];
        ImGui.SetNextItemWidth(ShortNumberWidth);
        ImGui.PushID(entry.Id);
        if (WholeNumber("##size", ref value)) _values[entry.Id] = Math.Clamp(value, 1, MostSize);
        ImGui.PopID();
    }

    private void DrawTick(Entry entry)
    {
        bool on = _values[entry.Id] != 0;
        if (ImGui.Checkbox(entry.Label, ref on)) _values[entry.Id] = on ? 1 : 0;
        if (entry.Note.Length > 0) Tip(entry.Note);
    }
}
