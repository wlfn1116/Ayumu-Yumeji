using System.Text;
using Tomlyn;
using Tomlyn.Model;
using static Ayumu_Yumeji.Config.ConfigToml;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.Config;

internal sealed partial class AppSettings
{
    public const string FileName = "settings.toml", UsualBackupFolder = "backup";

    private const int MostRecent = 12;
    private const float Widest = 1_000_000f;

    public string GameFolder = "";
    public List<string> RecentGames = [];
    public string SaveFile = "";
    public int CodePage;
    public string Language = "";
    public string RtpFolder2000 = "";
    public string RtpFolder2003 = "";
    public string EasyRpgPlayer = "";
    public string SoundFont = "";

    public bool HelpPopups = true;
    public bool RoundedCorners;
    public bool SayPatch = true;
    public bool ShowLog;
    public string ButtonGlyphs = "only";
    public string SidePanes = "floating";
    public bool IsMinimized(SidePane pane) => SidePanes == "floating" && pane.Minimized;
    public int SaveBackups = 5;
    public bool BackupsApart = true;
    public string BackupFolder = UsualBackupFolder;
    public bool KeepDeleted;
    public bool NamesFollowNumbers;
    public int Volume = 100;
    public bool LoopMusic = true;
    public bool CheckUpdates = true;
    public string UpdateChannel = "auto";
    public List<string> LogLevels = [.. LogLevel.Default];
    public List<string> DebugAreas = [.. DebugArea.All];

    public float BottomPanelHeight;
    public readonly SidePane MapTree = new(SidePane.Left), Inspector = new(SidePane.Right);
    public string ActiveTab = "";
    public string SettingsSection = "";

    public int MapId;
    public List<int> MapTabs = [];
    public float MapZoom = 2f;
    public bool ShowUpper = true, ShowEvents = true, ShowParallax = true;
    public bool ShowGrid, ShowPassability, ShowEventIds;
    public bool ShowLinks = true, ShowLinkLines = true, ShowOriginPreviews = true, ShowDestinationPreviews = true, ShowLoopCopies = true, ShowMapBorder = true;
    public int LoopCopyRings = 1;
    public float LoopCopyOpacity = 0.55f;
    public bool RandomTiles;
    public bool OneLayer;
    public bool OriginDots, DestinationDots;
    public float OriginDotOpacity = 0.59f, DestinationDotOpacity = 0.59f, LinkLineOpacity = 0.43f;
    public bool AnimateTiles = true, AnimateEvents = true, AnimateParallax = true;
    public readonly SidePane ComparePane = new(SidePane.Right);
    public float CompareSidesHeight;
    public static readonly string[] CompareViews = ["all", "open", "incoming", "own", "left_out", "warnings", "accepted"];
    public string CompareView = CompareViews[0];
    public bool PlayMapMusic;
    public bool Yume2kkiUnlocker, Yume2kkiShowWhere;
    public bool Yume2kkiOnlyMissing = true, Yume2kkiAskUnlocks = true;
    public bool EditorView;
    public bool ShowEventMarks = true;
    public bool PagesFromSave = true;
    public bool ConditionsAll;

    public bool SearchMessages = true, SearchComments = true, SearchNames = true, SearchEvents = true;

    public List<string> ProblemsHidden = [];

    public bool SaveOnlyHeld = true;

    public bool TranslationOnlyUnfinished;
    public string TranslationShow = "all";

    public int ScriptRepeat = 1;
    public string ScriptReplace = "text", ScriptFind = "", ScriptWith = "", ScriptFolder = "";

    public bool PlayFullscreen;
    public bool PlayTitle = true;
    public string PlayMode = "normal";
    public int PlaySave = 1;
    public string PlaySwitchesOn = "", PlaySwitchesOff = "", PlayVariables = "";
    public bool PlayNoMusic, PlayNoSound, PlayNoRtp;
    public bool PlayStart;
    public int PlayStartMap, PlayStartX, PlayStartY;
    public bool PlayParty, PlayNoEncounters;
    public List<int> PlayPartyActors = [], PlayPartyKits = [];

    public bool StartedOver, Locked;
    private TomlTable _file = new();
    public List<string> ExperimentsOff = [];
    public Dictionary<string, (float W, float H)> DialogSizes = [];
    public Dictionary<string, (string Column, bool Down)> TableSorts = [];

    public static AppSettings Load(string dir)
    {
        var s = new AppSettings();
        var t = ParseToml(Path.Combine(dir, FileName), out s.StartedOver, out s.Locked);
        if (t == null) return s;

        s._file = t;
        foreach (var (name, keys) in Sections)
            if (t.TryGetValue(name, out var held) && held is TomlTable table)
                foreach (var key in keys) key.Read(s, table);
        if (t.TryGetValue("performance", out var perf) && perf is TomlTable performance) s.LoadPerformance(performance);
        s.KeepPerformance();
        if (t.TryGetValue("experimental", out var x) && x is TomlTable experimental) s.ExperimentsOff = StrList(experimental, "off");
        if (t.TryGetValue("dialogs", out var d) && d is TomlTable dialogs)
            foreach (var (name, value) in dialogs)
                if (value is TomlArray { Count: 2 } size && AsDouble(size[0]) is > 0 and <= Widest and double wide && AsDouble(size[1]) is > 0 and <= Widest and double tall)
                    s.DialogSizes[name] = ((float)wide, (float)tall);
        if (t.TryGetValue("sorted", out var o) && o is TomlTable sorted)
            foreach (var (name, value) in sorted)
                if (value is TomlArray { Count: 2 } pair && pair[0] is string column && pair[1] is "ascending" or "descending")
                    s.TableSorts[name] = (column, pair[1] is "descending");
        if (t.TryGetValue("themes", out var m) && m is TomlTable themes) s.LoadThemes(themes);
        s.Theme = s.ThemeNames.FirstOrDefault(name => name.Equals(s.Theme, StringComparison.OrdinalIgnoreCase), ReadyThemes[0].Name);
        return s;
    }

    public bool Experiment(string key) => !ExperimentsOff.Contains(key);

    public void SetExperiment(string key, bool on)
    {
        ExperimentsOff.Remove(key);
        if (!on) ExperimentsOff.Add(key);
    }

    private static TomlTable Table<T>(IEnumerable<KeyValuePair<string, T>> held, Func<T, TomlArray> row)
    {
        var table = new TomlTable();
        foreach (var (name, value) in held.OrderBy(pair => pair.Key, StringComparer.Ordinal)) table[name] = row(value);
        return table;
    }

    public string ToToml()
    {
        foreach (var (name, keys) in Sections)
        {
            var table = Section(_file, name);
            foreach (var key in keys) table[key.Name] = key.Write(this);
        }
        StorePerformance(Section(_file, "performance"));
        _file["dialogs"] = Table(DialogSizes, size => [(double)MathF.Round(size.W), (double)MathF.Round(size.H)]);
        _file["sorted"] = Table(TableSorts, sort => [sort.Column, sort.Down ? "descending" : "ascending"]);
        _file["themes"] = Table(OwnThemes, colors => [colors.Background, colors.Text, colors.Accent]);
        Section(_file, "experimental")["off"] = StringArray(ExperimentsOff);
        return Toml.FromModel(_file);
    }

    private delegate ref T Field<T>(AppSettings s);

    private sealed record Key(string Name, Action<AppSettings, TomlTable> Read, Func<AppSettings, object> Write);

    private static Key Flag(string name, Field<bool> field, string? before = null) =>
        new(name, (s, t) => field(s) = Bool(t, name) ?? Bool(t, before ?? name) ?? field(s), s => field(s));

    private static Key Whole(string name, Field<int> field, int min = int.MinValue, int max = int.MaxValue) =>
        new(name, (s, t) => field(s) = Math.Clamp(Int(t, name) ?? field(s), min, max), s => (long)field(s));

    private static Key Real(string name, Field<float> field, float min = -Widest, float max = Widest, string? before = null) =>
        new(name, (s, t) => field(s) = Math.Clamp((float)(Dbl(t, name) ?? Dbl(t, before ?? name) ?? field(s)), min, max), s => (double)field(s));

    private static Key Text(string name, Field<string> field) => new(name, (s, t) => field(s) = Str(t, name) ?? field(s), s => field(s));

    private static Key Choice(string name, Field<string> field, params string[] choices) =>
        new(name, (s, t) =>
        {
            if (Str(t, name) is { } picked && choices.Contains(picked)) field(s) = picked;
        }, s => field(s));

    private static Key Texts(string name, Field<List<string>> field) => new(name, (s, t) => field(s) = StrList(t, name), s => StringArray(field(s)));

    private static Key Wholes(string name, Field<List<int>> field, int min, int max, int most = int.MaxValue) =>
        new(name, (s, t) =>
        {
            if (t.TryGetValue(name, out var held) && held is TomlArray values)
                field(s) = [.. values.Select(AsDouble).Where(value => value >= min && value <= max).Select(value => (int)value!.Value).Take(most)];
        }, s => Numbers(field(s)));

    private static Key Place(string name, Field<PanePlace> field) =>
        new(name, (s, t) =>
        {
            if (t.TryGetValue(name, out var held) && held is TomlArray { Count: 4 } numbers &&
                numbers.Select(AsDouble).ToArray() is [double across, double down, double width, double height] &&
                double.IsFinite(across + down + width + height))
                field(s) = new PanePlace((float)Math.Clamp(across, 0, 1), (float)Math.Clamp(down, 0, 1), (float)Math.Clamp(width, 0, Widest), (float)Math.Clamp(height, 0, Widest));
        }, s => Numbers(field(s)));

    private const string None = "none";

    private static TomlArray Ticked(List<string> names) => StringArray(names.Count > 0 ? names : [None]);

    private static readonly (string Name, Key[] Keys)[] Sections =
    [
        ("game",
        [
            Text("folder", s => ref s.GameFolder),
            Texts("recent", s => ref s.RecentGames),
            Text("save_file", s => ref s.SaveFile),
            Whole("code_page", s => ref s.CodePage),
            Text("language", s => ref s.Language),
            Text("rtp_2000_folder", s => ref s.RtpFolder2000),
            Text("rtp_2003_folder", s => ref s.RtpFolder2003),
            Text("easyrpg_player", s => ref s.EasyRpgPlayer),
            Text("sound_font", s => ref s.SoundFont),
        ]),
        ("options",
        [
            Text("theme", s => ref s.Theme),
            Flag("help_popups", s => ref s.HelpPopups),
            Flag("rounded_corners", s => ref s.RoundedCorners),
            Flag("say_patch", s => ref s.SayPatch),
            Flag("show_log", s => ref s.ShowLog),
            Choice("button_glyphs", s => ref s.ButtonGlyphs, "auto", "on", "only", "off"),
            Choice("side_panes", s => ref s.SidePanes, "docked", "floating"),
            Whole("save_backups", s => ref s.SaveBackups, 0, 99),
            Flag("backups_apart", s => ref s.BackupsApart),
            Text("backup_folder", s => ref s.BackupFolder),
            Flag("keep_deleted", s => ref s.KeepDeleted),
            Flag("names_follow_numbers", s => ref s.NamesFollowNumbers),
            Whole("volume", s => ref s.Volume, 0, 100),
            Flag("loop_music", s => ref s.LoopMusic),
            new("log_levels", (s, t) =>
            {
                if (t.ContainsKey("log_levels")) s.LogLevels = StrList(t, "log_levels");
            }, s => Ticked(s.LogLevels)),
            new("debug_areas", (s, t) =>
            {
                if (t.ContainsKey("debug_areas") && StrList(t, "debug_areas") is var areas && (areas is [] or [None] || DebugArea.Mask(areas) != 0)) s.DebugAreas = areas;
            }, s => Ticked(s.DebugAreas)),
        ]),
        ("search",
        [
            Flag("messages", s => ref s.SearchMessages),
            Flag("comments", s => ref s.SearchComments),
            Flag("names", s => ref s.SearchNames),
            Flag("event_names", s => ref s.SearchEvents),
        ]),
        ("problems",
        [
            Texts("hidden", s => ref s.ProblemsHidden),
        ]),
        ("save",
        [
            Flag("only_held", s => ref s.SaveOnlyHeld),
        ]),
        ("window",
        [
            Real("bottom_panel_height", s => ref s.BottomPanelHeight),
            Real("map_tree_width", s => ref s.MapTree.Width),
            Real("inspector_width", s => ref s.Inspector.Width),
            Place("map_tree_free", s => ref s.MapTree.Float),
            Place("inspector_free", s => ref s.Inspector.Float),
            Flag("map_tree_stuck", s => ref s.MapTree.Stuck),
            Flag("inspector_stuck", s => ref s.Inspector.Stuck),
            Flag("map_tree_minimized", s => ref s.MapTree.Minimized),
            Flag("inspector_minimized", s => ref s.Inspector.Minimized),
            Choice("map_tree_side", s => ref s.MapTree.Side, SidePane.Left, SidePane.Right),
            Choice("inspector_side", s => ref s.Inspector.Side, SidePane.Left, SidePane.Right),
            Text("active_tab", s => ref s.ActiveTab),
            Text("settings_section", s => ref s.SettingsSection),
        ]),
        ("map",
        [
            Whole("id", s => ref s.MapId),
            Wholes("tabs", s => ref s.MapTabs, 1, int.MaxValue),
            Real("zoom", s => ref s.MapZoom, 0.125f, 8f),
            Flag("upper", s => ref s.ShowUpper),
            Flag("events", s => ref s.ShowEvents),
            Flag("parallax", s => ref s.ShowParallax),
            Flag("grid", s => ref s.ShowGrid),
            Flag("passability", s => ref s.ShowPassability),
            Flag("event_ids", s => ref s.ShowEventIds),
            Flag("links", s => ref s.ShowLinks),
            Flag("link_lines", s => ref s.ShowLinkLines),
            Flag("link_previews", s => ref s.ShowDestinationPreviews),
            new("origin_previews", (s, t) => s.ShowOriginPreviews = Bool(t, "origin_previews") ?? s.ShowLinks && s.ShowDestinationPreviews, s => s.ShowOriginPreviews),
            Flag("loop_copies", s => ref s.ShowLoopCopies),
            Whole("loop_copy_rings", s => ref s.LoopCopyRings, 1, 99),
            Real("loop_copy_opacity", s => ref s.LoopCopyOpacity, 0.1f, 1f),
            Flag("map_border", s => ref s.ShowMapBorder),
            Flag("random_tiles", s => ref s.RandomTiles),
            Flag("one_layer", s => ref s.OneLayer),
            Flag("origin_dots", s => ref s.OriginDots, "link_dots"),
            Flag("destination_dots", s => ref s.DestinationDots, "link_dots"),
            Real("origin_dot_opacity", s => ref s.OriginDotOpacity, 0.1f, 1f, "link_dot_opacity"),
            Real("destination_dot_opacity", s => ref s.DestinationDotOpacity, 0.1f, 1f, "link_dot_opacity"),
            Real("link_line_opacity", s => ref s.LinkLineOpacity, 0.1f, 1f),
            Flag("animate", s => ref s.AnimateTiles),
            Flag("animate_events", s => ref s.AnimateEvents),
            Flag("animate_parallax", s => ref s.AnimateParallax),
            Flag("music", s => ref s.PlayMapMusic),
            Flag("editor_view", s => ref s.EditorView),
            Flag("event_marks", s => ref s.ShowEventMarks),
            Flag("pages_from_save", s => ref s.PagesFromSave),
            Flag("conditions_all", s => ref s.ConditionsAll),
        ]),
        ("compare",
        [
            Real("pane_width", s => ref s.ComparePane.Width),
            Place("pane_free", s => ref s.ComparePane.Float),
            Flag("pane_stuck", s => ref s.ComparePane.Stuck),
            Flag("pane_minimized", s => ref s.ComparePane.Minimized),
            Choice("pane_side", s => ref s.ComparePane.Side, SidePane.Left, SidePane.Right),
            Real("sides_height", s => ref s.CompareSidesHeight),
            Choice("show", s => ref s.CompareView, CompareViews),
        ]),
        ("play",
        [
            Flag("fullscreen", s => ref s.PlayFullscreen),
            Flag("title", s => ref s.PlayTitle),
            Choice("mode", s => ref s.PlayMode, "normal", "new", "load", "changed"),
            Whole("save", s => ref s.PlaySave, 1, 99),
            Text("switches_on", s => ref s.PlaySwitchesOn),
            Text("switches_off", s => ref s.PlaySwitchesOff),
            Text("variables", s => ref s.PlayVariables),
            Flag("no_music", s => ref s.PlayNoMusic),
            Flag("no_sound", s => ref s.PlayNoSound),
            Flag("no_rtp", s => ref s.PlayNoRtp),
            Flag("start", s => ref s.PlayStart),
            Whole("start_map", s => ref s.PlayStartMap, 0),
            Whole("start_x", s => ref s.PlayStartX, 0),
            Whole("start_y", s => ref s.PlayStartY, 0),
            Flag("party", s => ref s.PlayParty),
            Flag("no_encounters", s => ref s.PlayNoEncounters),
            Wholes("party_actors", s => ref s.PlayPartyActors, 1, int.MaxValue, 4),
            Wholes("party_kits", s => ref s.PlayPartyKits, 0, int.MaxValue, 28),
        ]),
        ("updates",
        [
            Flag("at_start", s => ref s.CheckUpdates),
            Choice("channel", s => ref s.UpdateChannel, "auto", "stable", "latest"),
        ]),
        ("yume2kki",
        [
            Flag("unlocker", s => ref s.Yume2kkiUnlocker),
            Flag("only_missing", s => ref s.Yume2kkiOnlyMissing),
            Flag("show_where", s => ref s.Yume2kkiShowWhere),
            Flag("ask_unlocks", s => ref s.Yume2kkiAskUnlocks),
        ]),
        ("tkcode",
        [
            Whole("repeat", s => ref s.ScriptRepeat, 1, 999),
            Choice("replace", s => ref s.ScriptReplace, "text", "switches", "variables", "pictures", "labels", "actors", "events"),
            Text("find", s => ref s.ScriptFind),
            Text("with", s => ref s.ScriptWith),
            Text("folder", s => ref s.ScriptFolder),
        ]),
        ("translation",
        [
            Flag("only_unfinished", s => ref s.TranslationOnlyUnfinished),
            Choice("show", s => ref s.TranslationShow, "all", "todo", "untranslated", "changed"),
        ]),
        ("explorer", ExplorerKeys()),
    ];

    public static void Write(string path, string text) => Lcf.SafeWrite.Replace(path, Encoding.UTF8.GetBytes(text));

    private static TomlArray Numbers(IEnumerable<int> values)
    {
        var array = new TomlArray();
        foreach (int value in values) array.Add((long)value);
        return array;
    }

    private static TomlArray Numbers(PanePlace place) => new() { (double)place.Across, (double)place.Down, (double)place.Width, (double)place.Height };

    public void Remember(string folder)
    {
        RecentGames.RemoveAll(f => string.Equals(f, folder, Lcf.OnDisk.PathCase));
        RecentGames.Insert(0, folder);
        if (RecentGames.Count > MostRecent) RecentGames.RemoveRange(MostRecent, RecentGames.Count - MostRecent);
    }
}
