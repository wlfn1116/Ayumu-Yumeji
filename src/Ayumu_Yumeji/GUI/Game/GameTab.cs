using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class GameTab(Workspace work) : ITab
{
    public string Title => "Game";

    private string _folder = work.Settings.GameFolder;
    private (int Save, int Game, int Translation, int Files) _savesFor = (-1, -1, -1, -1);
    private readonly List<SaveRow> _saves = [];

    private bool _readOnly;
    private readonly Playtest _playtest = new();
    private readonly BgmTest _bgm = new();
    private readonly ResourceManager _resources = new();
    private readonly PlayerSettings _playerSettings = new();
    private readonly List<(string Name, string Value)> _info = [];
    private (int Game, int Translation) _infoFor = (-1, -1);
    private readonly string[] _starts = ["", "", "", ""];
    private readonly PlacePicker _places = new();

    public void Draw()
    {
        ImGui.BeginChild("##game_scroll");
        float width = ImGui.GetContentRegionAvail().X;
        DrawFolder(width);
        if (work.Game is { } game)
        {
            DrawInfo(game, width);
            DrawSaves(game, width);
        }
        ImGui.EndChild();
    }

    public void Dispose() => _importing.Stop();

    private string GamesFolder =>
        work.Game is { } open && Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(open.Folder)) is { Length: > 0 } beside
            ? beside : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    private static string SafeFolderName(string title) =>
        string.Concat(title.Trim().Select(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c)).TrimEnd('.', ' ');

    private static string TakenProblem(string folder)
    {
        try
        {
            return File.Exists(folder) ? "A file with this name already exists."
                : Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any() ? "A folder with this name already exists and isn't empty."
                : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "A folder with this name already exists and can't be opened."; }
    }

    private void DrawFolder(float width)
    {
        BeginCard("##game_folder", width, "Game folder");
        DrawFolderBox();
        if (work.Settings.RecentGames.Count > 0) DrawRecent();
        ImGui.Spacing();
        DrawFolderButtons();
        DrawDreamStart();
        DrawNewGame();
        DrawImport();
        DrawRename();
        EndCard();
    }

    private void DrawFolderBox()
    {
        FormLabel("Game folder", LabelCol);
        float buttons = Glyphs.Width("Open...", Glyph.Open) + OptionRow.ControlWidth("Read-only", null) + ImGui.GetStyle().ItemSpacing.X * 2f;
        ImGui.SetNextItemWidth(-buttons);
        InputHint("##game_folder", "Folder with RPG_RT.ldb or EASY_RT.edb", ref _folder);
        bool entered = EnterPressed();
        ImGui.SameLine();
        if (Glyphs.Button("Open...", Glyph.Open, filled: true) && NativeDialogs.PickFolder(_folder, out string picked))
        {
            _folder = picked;
            entered = true;
        }
        Tip("Pick the game's folder to open it. A folder typed or pasted in the box opens with Enter.");
        string typed = OnDisk.Typed(_folder, GamesFolder);
        bool looks = Game.LooksLikeGame(typed);
        if (entered && looks)
        {
            (string folder, bool readOnly) = (_folder = typed, _readOnly);
            work.Guard(() => work.OpenGame(folder, readOnly));
        }
        ImGui.SameLine();
        var current = work.Game;
        if (current != null) _readOnly = current.ReadOnly;
        if (ImGui.Checkbox("Read-only", ref _readOnly) && current != null) current.ReadOnly = _readOnly;
        Tip("While this is on, nothing in the game can be saved.");
        if (typed.Length > 0 && !looks) ColoredText(Yellow, "Not a game folder: it has neither RPG_RT.ldb and RPG_RT.lmt nor EASY_RT.edb and EASY_RT.emt.");
    }

    private void DrawRecent()
    {
        FormLabel("Recent", LabelCol);
        ImGui.SetNextItemWidth(Fill);
        if (!FittedCombo("##recent", work.Game?.Folder ?? "Pick a recent folder")) return;
        foreach (string recent in work.Settings.RecentGames.ToArray())
            if (ComboRow(recent, recent == work.Game?.Folder))
            {
                (_folder, bool readOnly) = (recent, _readOnly);
                work.Guard(() => work.OpenGame(recent, readOnly));
            }
        ImGui.EndCombo();
    }

    private void DrawFolderButtons()
    {
        if (Glyphs.Button("New game...", Glyph.Add)) AskNewGame();
        Tip("Creates an empty RPG Maker 2000 or 2003 game in a new folder and opens it.");
        ImGui.SameLine();
        if (ImGui.Button("Import project...")) AskImport();
        Tip("Creates an EasyRPG Editor project from an RPG Maker game in a new folder and opens it.");
        ImGui.SameLine();
        ImGui.BeginDisabled(work.Game == null || work.ReadOnly);
        if (ImGui.Button("Rename...") && work.Game is { } named) AskRename(named);
        ImGui.EndDisabled();
        Tip("Changes the open game's title and the name of its folder.", disabled: true);
        if (!work.Settings.Experiment("dream_start")) return;
        ImGui.SameLine();
        ImGui.BeginDisabled(work.Game == null || work.ReadOnly);
        if (ImGui.Button("Add a dream start...")) ImGui.OpenPopup("Add a dream start");
        ImGui.EndDisabled();
        Tip("Adds a bedroom, a dream room, a nexus, and a first world, connected by doors, like the start of Yume Nikki.", disabled: true);
    }

    private void DrawDreamStart()
    {
        if (!BeginDialog("Add a dream start")) return;
        ImGui.PushTextWrapPos(Em(30f));
        ImGui.TextUnformatted("Adds four maps to the top of the map tree: a bedroom with a bed to fall asleep in and a diary to save with, " +
                              "a dream room whose bed wakes the player up, a nexus, and a first world, connected by doors. New games will start in the bedroom.");
        ImGui.PopTextWrapPos();
        if (DialogButtons("Add") && work.Game is { } dreaming) work.Guard(() => DreamStart.Add(work, dreaming));
        ImGui.EndPopup();
    }

    private void DrawInfo(Game game, float width)
    {
        BeginCard("##game_info", width, game.Title);
        if (_infoFor != (work.GameVersion, work.TranslationVersion))
        {
            _infoFor = (work.GameVersion, work.TranslationVersion);
            var db = game.Database;
            _info.Clear();
            _info.Add(("Engine", db.Is2003 ? "RPG Maker 2003" : "RPG Maker 2000"));
            _info.Add(("Text encoding", $"code page {game.Encoding.CodePage} ({game.Encoding.EncodingName})"));
            _info.Add(("Maps", $"{Words.Counted(game.MapFiles.Count, "file")}, {Words.Counted(game.Tree.Maps.Values.Count(m => m.Type == 2), "area")}"));
            _info.Add(("Database", $"{Words.Counted(db.SwitchCount, "switch")}, {Words.Counted(db.VariableCount, "variable")}, " +
                                   $"{Words.Counted(db.Items.Count, "item")}, {Words.Counted(db.CommonEvents.Count, "common event")}, {Words.Counted(db.Chipsets.Count, "tileset")}"));
            _info.Add(("Events", work.Index is { } index ? $"{Words.Counted(index.EventCount, "event")} with {Words.Counted(index.CommandCount, "command")}, {Words.Counted(index.Links.Count, "teleport")}"
                                 : work.IndexBuilding ? "being read..." : "could not be read"));
            for (int who = 0; who < _starts.Length; who++)
            {
                var (map, x, y) = game.Tree.StartOf(who);
                _starts[who] = map > 0 ? $"map {work.MapLabel(map)} at ({x}, {y})" : Words.None;
            }
        }
        if (BeginFacts("##game_facts"))
        {
            foreach (var (name, value) in _info) Fact(name, value);
            for (int who = 0; who < _starts.Length; who++)
            {
                var (map, x, y) = game.Tree.StartOf(who);
                FactName(StartRows[who]);
                ImGui.TextUnformatted(_starts[who]);
                ImGui.PushID(who);
                if (map > 0)
                {
                    ImGui.SameLine();
                    if (ImGui.SmallButton("Show on map"))
                    {
                        work.OpenMap(new MapTarget(map, x, y));
                    }
                }
                ImGui.SameLine();
                if (ImGui.SmallButton("Set...")) _places.Ask((uint)who + 1, StartTitles[who], map, x, y);
                ImGui.PopID();
                if (_places.Took((uint)who + 1, out int toMap, out int toX, out int toY)) work.SetStart(who, toMap, toX, toY);
            }
            ImGui.TableNextRow(ImGuiTableRowFlags.None, ImGui.GetStyle().ItemSpacing.Y);
            _playtest.Rows(work, game, wraps: true);
            EndFacts();
        }
        _places.Draw(game, work);
        _playtest.Dialogs(work, game);
        ImGui.Spacing();
        if (Glyphs.Button("Play", Glyph.Play)) work.Play(null, testMode: false);
        Tip("Starts the game with the options above, using EasyRPG Player if the game folder has it or one is chosen in Settings.");
        ImGui.SameLine();
        if (Glyphs.Button("Play in test mode", Glyph.TestPlay)) work.Play(null, testMode: true);
        Tip("Plays like RPG Maker's test play: F9 shows the switches and variables, and holding Ctrl walks through walls.");
        ImGui.SameLine();
        if (ImGui.Button("BGM test...")) _bgm.Ask();
        ImGui.SameLine();
        if (ImGui.Button("Resource manager...")) _resources.Ask();
        ImGui.SameLine();
        ImGui.BeginDisabled(work.ReadOnly);
        if (ImGui.Button("Player settings...")) _playerSettings.Ask();
        ImGui.EndDisabled();
        Tip("Screen size, engine and patches that EasyRPG Player reads from RPG_RT.ini and EasyRPG.ini in the game folder.", disabled: true);
        _bgm.Draw(game, work);
        _playerSettings.Draw(game, work);
        _resources.Draw(game, work);
        EndCard();
    }

    private const string CloseHelp = "Closes the save, so maps show the game as a new game starts it.";
    private static readonly string[] StartRows = ["New game starts on", "Boat starts on", "Ship starts on", "Airship starts on"];
    private static readonly string[] StartTitles =
        ["Player starting position", "Boat starting position", "Ship starting position", "Airship starting position"];
}
