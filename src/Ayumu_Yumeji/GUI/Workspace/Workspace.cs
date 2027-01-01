using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal readonly record struct MapTarget(int Map, int X, int Y, int Event = 0, int Page = 0, int Line = -1);

internal sealed partial class Workspace(AppSettings settings, Logger log)
{
    public AppSettings Settings { get; } = settings;
    public Logger Log { get; } = log;

    public Game? Game { get; private set; }
    public CommandText? Text { get; private set; }
    public GameIndex? Index { get; private set; }
    public MapGraph? Graph { get; private set; }
    public GameIndex? GraphIndex { get; private set; }
    public string? GraphProblem { get; private set; }
    public SaveFile? Save { get; private set; }
    public Translation? Translation { get; private set; }
    public int TranslationVersion { get; private set; }

    public Action? AfterUnsaved;
    public string? UnsavedTab;
    private PageOverlay? _pages;
    private int _pagesSave;
    private readonly Dictionary<string, RecordNames> _records = [];
    private (MapTree? Tree, int Edits) _treeWaits;

    public void Mount(Translation? translation)
    {
        Translation = translation;
        Settings.Language = translation?.Code ?? "";
        TranslationVersion++;
        if (Game is { } game) MakeText(game);
    }

    public void TranslationChanged() => TranslationVersion++;

    public string Term(string original, string context = "") => Translation?.Term(original, context) ?? original;

    public string MapName(string original) => Translation?.MapName(original) ?? original;

    public string Translated(string table, string original) =>
        table == "Map" ? MapName(original) : Translation?.Term(original, $"{DbSections.Of(table)?.Key}.name") ?? original;

    public RecordNames Records(DbSection section) => Records(section.Struct);

    public RecordNames Records(string table)
    {
        if (!_records.TryGetValue(table, out var names)) _records[table] = names = new RecordNames(this, table);
        return names.Current();
    }

    public string MapLabel(int id) => Words.Numbered(id, MapName(Game!.Tree.Name(id)));

    public string Label(DbSection section, int id) => Words.Numbered(id, Records(section).Name(id));

    private void MakeText(Game game) => Text = new CommandText(game.Database, game.Tree, game.Encoding, Translation);

    public int GameVersion { get; private set; }
    public int SaveVersion { get; private set; }

    public Asks Asks { get; } = new();

    public void ShowTab(string title) => Asks.Put(new TabAsk(title));

    public void OpenMap(MapTarget target)
    {
        Asks.Put(target);
        if (target.Page > 0) Settings.Inspector.Minimized = false;
        ShowTab("Editor");
    }

    public void OpenRecord(DbSection section, int id)
    {
        Asks.Put(new RecordAsk(section, id));
        ShowTab("Database");
    }

    public void Open(CommandPlace at)
    {
        if (at.InCommonEvent) OpenRecord(DbSections.CommonEvents, at.Event);
        else if (at.InBattle) OpenRecord(DbSections.Troops, at.Event);
        else OpenMap(new MapTarget(at.Map, -1, -1, at.Event, at.Page, at.Line));
    }

    public string Place(CommandPlace at, string? map = null)
    {
        string line = at.Line >= 0 ? $", line {at.Line + 1}" : "";
        return at.InCommonEvent
            ? $"Common event {Label(DbSections.CommonEvents, at.Event)}{line}"
            : at.InBattle ? $"Troop {Label(DbSections.Troops, at.Event)}, page {at.Page}{line}"
            : $"{map ?? Text!.MapName(at.Map)}  EV{at.Event:0000} page {at.Page}{line}";
    }

    public void AskExplorer(int select = 0, int from = 0, bool onlyRoutes = false, bool show = false)
    {
        Asks.Peek(out ExplorerAsk was);
        Asks.Put(new ExplorerAsk(select != 0 ? select : was.Select, from != 0 ? from : was.From, onlyRoutes || was.OnlyRoutes));
        if (show) ShowTab("Explorer");
    }

    public Previews Previews { get; } = new();

    public SoundPlayer Sounds { get; } = new();

    public SoundPlayer Effects { get; } = new();

    public SoundPlayer Player(string folder) => folder == "Sound" ? Effects : Sounds;

    public bool AnySoundPlaying => Sounds.Playing || Effects.Playing;

    public void StopSounds()
    {
        Sounds.Stop();
        Effects.Stop();
    }

    public void PlaySound(string folder, Sound sound, Game? from = null)
    {
        var player = Player(folder);
        player.Stop();
        if ((from ?? Game) is not { } game || !sound.Plays) return;
        if (game.FilePath(folder, sound.Name) is { } path) player.Play(path, sound, Loops(folder));
        else if (!ResourceUses.SilentWithoutFile(folder, sound.Name)) Log.LogError($"{folder}\\{sound.Name} is not in the game folder.");
    }

    public bool Loops(string folder) => folder == "Music" && Settings.LoopMusic;

    public bool IsPlaying(string folder, string name, Game? from = null) =>
        Player(folder) is { Playing: true } player && (from ?? Game)?.FilePath(folder, name) is { } path && string.Equals(path, player.Path, OnDisk.PathCase);

    public bool IsPlaying(string folder, Sound sound, Game? from = null) => IsPlaying(folder, sound.Name, from) && Player(folder).Playback == sound;

    public GameProfile Profile { get; private set; } = GameProfile.Unknown;

    public bool IsYume2kki => ReferenceEquals(Profile, Yume2kki.Yume2kkiGame.Profile);

    private DatabaseEdits? _edits;

    public DatabaseEdits Edits => _edits ??= new DatabaseEdits(this);

    private TranslationEdits? _translationEdits;

    public TranslationEdits TranslationEdits => _translationEdits ??= new TranslationEdits(this);

    private EffectSystem? _effectSystem;
    private (int Version, GameIndex? Index) _effectsOf;

    public bool EffectsOn => Settings.Experiment("effects");

    public EffectSystem EffectSystem
    {
        get
        {
            var db = Game!.Database;
            if (_effectSystem?.Database != db || _effectsOf != (db.Version, Index)) (_effectSystem, _effectsOf) = (new EffectSystem(db, Index), (db.Version, Index));
            return _effectSystem;
        }
    }

    public NewRecords NewRecords(GameIndex index) => new(Game!.Database, index, ChangedMaps(), Data.OwnRange(), OtherMaps(), NumberRange.Others(Data.Ranges, Data.Collaborator));

    public void WarnOutside(bool outside, string what)
    {
        if (outside) Log.LogWarning($"Numbers outside your number range were used for {what}.");
    }

    public GameData Data { get; private set; } = new(DataFolder.Path, "none");

    public Func<int> UnsavedMaps = static () => 0;
    public Func<string, int> UnsavedIn = static _ => 0;
    public Func<IReadOnlyCollection<Map>> ChangedMaps = static () => [];
    public Func<Func<int, Map?>> OtherMaps = static () => static _ => null;
    public Action<string, List<EventChange>> RecordOnMaps = static (_, _) => { };
    public Action<string> Solved = static _ => { };
    public Action StopThumbnails = static () => { };

    public bool ReadOnly => Game?.ReadOnly == true;

    public void Guard(Action action, string? tab = null)
    {
        if (Game is { } open) WriteTree(open);
        if ((tab == null ? UnsavedMaps() : UnsavedIn(tab)) == 0) action();
        else (AfterUnsaved, UnsavedTab) = (action, tab);
    }

    public void SaveChanged() => SaveVersion++;

    public PageOverlay Pages
    {
        get
        {
            IPageState under = Settings.PagesFromSave && Save is { } save ? save : Game!.Database.NewGame;
            if (_pages == null || !ReferenceEquals(_pages.Under, under) || _pagesSave != SaveVersion)
                (_pages, _pagesSave) = (_pages?.On(under) ?? new PageOverlay(under), SaveVersion);
            return _pages;
        }
        set
        {
            _pages = value;
            Data.KeepConditions(value.Facts);
        }
    }

    public bool OpenGame(string folder, bool readOnly = false)
    {
        folder = OnDisk.Typed(folder, Environment.CurrentDirectory);
        if (folder.Length == 0) return false;
        try
        {
            var game = Lcf.Game.Open(folder, Settings.CodePage, readOnly);
            var data = new GameData(DataFolder.Path, KeyOf(game));
            Data.Finish();
            data.Read();
            if (Settings.Experiment(CollaborationTab.Experiment))
            {
                if (data.Mode is not { } mode)
                    throw new InvalidDataException($"{data.ModeFile} is damaged, so it isn't known where your changes belong. Delete it to open the game without collaboration mode.");
                if (mode is { On: true, Delta: { Length: > 0 } delta })
                {
                    if (!Directory.Exists(delta)) Log.LogWarning($"The {Words.Delta} folder {delta} is missing, so the game opened without collaboration mode.");
                    else if (DeltaFiles.OtherKind(game, delta) is { } other) Log.LogWarning($"The game opened without collaboration mode because of the {Words.Delta} folder {delta}. {other}");
                    else
                        try { game = Lcf.Game.Open(folder, Settings.CodePage, readOnly, [delta]); }
                        catch (Exception ex) when (LcfIO.Failed(ex)) { Log.LogWarning($"The game opened without collaboration mode because the {Words.Delta} folder {delta} can't be read: {ex.Message}"); }
                }
            }
            data.Use(game);
            game.Players = data.RunsOn;
            var snapshot = GameSnapshot.Take(game);
            var pages = PageOverlay.From(game.Database.NewGame, data.Conditions);
            var profile = GameProfiles.Of(game);
            var translation = StartTranslation(game);
            var text = new CommandText(game.Database, game.Tree, game.Encoding, translation);

            CloseGame();
            (Game, Data, _pages, Profile, Translation, Text) = (game, data, pages, profile, translation, text);
            TranslationVersion++;
            if (game.Delta != null)
                try { PlayFolder.Seed(game, data.Play(game.Folder)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.LogWarning($"Could not copy the saves to play with: {ex.Message}"); }
            if (!string.Equals(OnDisk.Typed(Settings.GameFolder, Environment.CurrentDirectory), game.Folder, OnDisk.PathCase))
            {
                Playtest.Forget(Settings);
                MapsTab.Forget(Settings);
            }
            Settings.GameFolder = game.Folder;
            Settings.Remember(game.Folder);
            GameChanged();
            Log.Log($"Opened {LogColor.White(game.Title)}: {Words.Counted(snapshot.MapFiles.Count, "map")}, {Words.Counted(game.Database.SwitchCount, "switch")}, " +
                    $"{Words.Counted(game.Database.VariableCount, "variable")}, {Words.Counted(game.Database.CommonEvents.Count, "common event")}, " +
                    $"code page {game.Encoding.CodePage}, RPG Maker {(game.Database.Is2003 ? "2003" : "2000")}" +
                    (readOnly ? ", read-only" : "") + (game.Delta is not { } layer ? "." : readOnly ? $", with the {Words.Delta} folder {layer} on top." : $", saving changes to the {Words.Delta} folder {layer}."));
            BuildIndex(snapshot);
            return true;
        }
        catch (Exception ex) when (LcfIO.Failed(ex) || ex is NotSupportedException)
        {
            Log.LogError($"Could not open {folder}: {ex.Message}");
            return false;
        }
    }

    private string KeyOf(Game game) =>
        GameIdentity.KeyOf(game, DataFolder.Path, Game is { } open && string.Equals(open.Folder, game.Folder, OnDisk.PathCase) ? Data.Key : null);

    private Translation? StartTranslation(Game game)
    {
        if (Settings.Language.Length == 0) return null;
        try { return Lcf.Translation.Folders(game).Find(folder => Path.GetFileName(folder) == Settings.Language) is { } folder ? Lcf.Translation.Of(game, folder) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.LogWarning($"Could not read the translation {Settings.Language}: {ex.Message}");
            return null;
        }
    }

    public void CloseGame()
    {
        if (Game is { } left) WriteTree(left);
        Data.Finish();
        _indexer.Cancel();
        _grapher.Cancel();
        EndProgress(_indexer);
        (Graph, GraphIndex, _graphFor, GraphProblem) = (null, null, null, null);
        Game = null;
        _readAll = true;
        _changedMaps.Clear();
        _told.Clear();
        _unstorable.Clear();
        _unread.Clear();
        Asks.Clear();
        Text = null;
        Index = null;
        Save = null;
        _pages = null;
        _records.Clear();
        (_edits, _effectSystem, _effectsOf) = (null, null, default);
        _treeWaits = default;
        Solved("");
        Translation = null;
        Profile = GameProfile.Unknown;
        Previews.Clear();
        StopSounds();
        GameChanged();
        SaveVersion++;
    }

    public void ReloadDatabase()
    {
        if (Game is { } game && TryRead($"{game.Database.File.Name} again", () => ReadAgain(game, game.ReloadDatabase)) != null) Log.Log("Reverted the database to its saved file.");
    }

    public bool ReloadTree()
    {
        if (Game is not { } game || TryRead($"{game.Tree.File.Name} again", () => ReadAgain(game, game.ReloadTree)) == null) return false;
        Log.Log("Reverted the map tree to its saved file.");
        return true;
    }

    public void GameChanged() => (GameVersion, _databaseVersion) = (GameVersion + 1, Game?.Database.Version ?? 0);

    public void SetStart(int who, int map, int x, int y)
    {
        if (ReadOnly || Game is not { } game || game.Tree.StartOf(who) == (map, x, y)) return;
        game.Tree.SetStartOf(who, map, x, y);
        Log.Log(who == 0 ? $"New games now start on map {map:0000} at ({x}, {y})."
                         : $"The {MapTree.VehicleNames[who - 1].ToLowerInvariant()} now starts on map {map:0000} at ({x}, {y}).");
        WriteTree(game);
    }

    public bool TreeUnsaved => Game is { Tree: { Dirty: true } tree } && _treeWaits == (tree, tree.Edits);

    public void WriteTree(Game game, bool force = false, bool again = false)
    {
        var state = (game.Tree, game.Tree.Edits);
        if (!game.Tree.Dirty || !force && !again && _treeWaits == state) return;
        bool saved = TrySave("save the map tree", force, () => LogSaved(game.Tree.File.Path, game.Tree.Save(Settings.SaveBackups, force)), () =>
        {
            if (ReferenceEquals(Game, game)) WriteTree(game, force: true);
        });
        _treeWaits = saved ? default : state;
        if (saved && game.Delta == null) KeyOf(game);
        GameChanged();
    }

    public void TreeMoved(Game game)
    {
        _treeWaits = (game.Tree, game.Tree.Edits);
        GameChanged();
    }

    public string SaveFolder(Game game) => game.Delta == null ? game.Folder : Data.Play(game.Folder);

    public List<(int Slot, string Path)> Saves(Game game, out string? problem)
    {
        problem = null;
        try { return [.. Game.SaveFiles(SaveFolder(game))]; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problem = $"Could not read the saves: {ex.Message}";
            return [];
        }
    }

    private string? Root(Game game)
    {
        if (game.Delta == null) return game.Folder;
        string folder = Data.Play(game.Folder);
        try
        {
            PlayFolder.Sync(game, folder);
            return folder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.LogError(PlayProblem = $"Could not put the game and its {Words.Delta} folder together to play: {ex.Message}");
            return null;
        }
    }
}
