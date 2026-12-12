using System.Text;
using Tomlyn;
using Tomlyn.Model;
using Ayumu_Yumeji.Core;
using static Ayumu_Yumeji.Config.ConfigToml;

namespace Ayumu_Yumeji.Config;

internal sealed partial class AppSettings
{
    public const string FileName = "settings.toml";

    private const int MostRecent = 12;

    public string GameFolder = "";
    public List<string> RecentGames = [];
    public string SaveFile = "";
    public int CodePage;
    public string Language = "";
    public string RtpFolder2000 = "";
    public string RtpFolder2003 = "";
    public string EasyRpgPlayer = "";

    public bool HelpPopups = true;
    public bool RoundedCorners;
    public bool ShowLog;
    public string ButtonGlyphs = "only";
    public int SaveBackups = 5;
    public int Volume = 100;
    public List<string> LogLevels = [.. LogLevel.Default];
    public List<string> DebugAreas = [.. DebugArea.All];

    public float BottomPanelHeight;
    public float MapTreeWidth;
    public float InspectorWidth;
    public string ActiveTab = "";
    public string SettingsSection = "";

    public int MapId;
    public float MapZoom = 2f;
    public bool ShowUpper = true, ShowEvents = true, ShowParallax = true;
    public bool ShowGrid, ShowPassability, ShowEventIds;
    public bool ShowLinks = true, ShowLinkLines = true, ShowLinkPreviews = true, ShowLoopCopies = true;
    public int LoopCopyRings = 1;
    public float LoopCopyOpacity = 0.55f;
    public bool RandomTiles;
    public bool LinkDots;
    public bool AnimateTiles = true, AnimateEvents = true, AnimateParallax = true;
    public bool PlayMapMusic;
    public bool Yume2kkiUnlocker, Yume2kkiShowWhere;
    public bool Yume2kkiOnlyMissing = true;
    public bool EditorView;
    public bool ShowEventMarks = true;
    public bool PagesFromSave = true;

    public bool PlayFullscreen;
    public bool PlayTitle = true;
    public string PlayMode = "normal";
    public int PlaySave = 1;
    public string PlaySwitchesOn = "", PlaySwitchesOff = "", PlayVariables = "";
    public bool PlayNoMusic, PlayNoSound, PlayNoRtp;
    public bool PlayStart;
    public int PlayStartMap, PlayStartX, PlayStartY;
    public bool PlayParty;
    public List<int> PlayPartyActors = [];

    public bool StartedOver;

    public static AppSettings Load(string dir)
    {
        var s = new AppSettings();
        var t = ParseToml(Path.Combine(dir, FileName), recover: true, out s.StartedOver);
        if (t == null) return s;

        foreach (var (name, keys) in Sections)
            if (t.TryGetValue(name, out var held) && held is TomlTable table)
                foreach (var key in keys) key.Read(s, table);
        if (t.TryGetValue("performance", out var perf) && perf is TomlTable performance) s.LoadPerformance(performance);
        s.KeepPerformance();
        if (t.TryGetValue("experimental", out var x) && x is TomlTable experimental)
            (s.ExperimentsOn, s.ExperimentsOff) = (StrList(experimental, "on"), StrList(experimental, "off"));
        if (t.TryGetValue("dialogs", out var d) && d is TomlTable dialogs)
            foreach (var (name, value) in dialogs)
                if (value is TomlArray { Count: 2 } size && AsDouble(size[0]) is > 0 and double wide && AsDouble(size[1]) is > 0 and double tall)
                    s.DialogSizes[name] = ((float)wide, (float)tall);
        return s;
    }

    public List<string> ExperimentsOn = [], ExperimentsOff = [];
    private static readonly string[] OffAtFirst = ["problems", "effects", "contributions"];
    public bool Experiment(string key) => ExperimentsOn.Contains(key) || (!ExperimentsOff.Contains(key) && !OffAtFirst.Contains(key));

    public void SetExperiment(string key, bool on)
    {
        ExperimentsOn.Remove(key);
        ExperimentsOff.Remove(key);
        (on ? ExperimentsOn : ExperimentsOff).Add(key);
    }

    public Dictionary<string, (float W, float H)> DialogSizes = [];

    private TomlTable DialogsTable()
    {
        var table = new TomlTable();
        foreach (var (name, (w, h)) in DialogSizes.OrderBy(d => d.Key, StringComparer.Ordinal))
            table[name] = new TomlArray { (double)MathF.Round(w), (double)MathF.Round(h) };
        return table;
    }

    public string ToToml()
    {
        var doc = new TomlTable();
        foreach (var (name, keys) in Sections)
        {
            var table = new TomlTable();
            foreach (var key in keys) table[key.Name] = key.Write(this);
            doc[name] = table;
        }
        doc["performance"] = PerformanceTable();
        doc["dialogs"] = DialogsTable();
        doc["experimental"] = new TomlTable { ["on"] = StringArray(ExperimentsOn), ["off"] = StringArray(ExperimentsOff) };
        return Toml.FromModel(doc);
    }

    private delegate ref T Field<T>(AppSettings s);

    private sealed record Key(string Name, Action<AppSettings, TomlTable> Read, Func<AppSettings, object> Write);

    private static Key Flag(string name, Field<bool> field) => new(name, (s, t) => field(s) = Bool(t, name) ?? field(s), s => field(s));

    private static Key Whole(string name, Field<int> field, int min = int.MinValue, int max = int.MaxValue) =>
        new(name, (s, t) => field(s) = Math.Clamp(Int(t, name) ?? field(s), min, max), s => (long)field(s));

    private static Key Real(string name, Field<float> field, float min = float.NegativeInfinity, float max = float.PositiveInfinity) =>
        new(name, (s, t) => field(s) = Math.Clamp((float)(Dbl(t, name) ?? field(s)), min, max), s => (double)field(s));

    private static Key Text(string name, Field<string> field) => new(name, (s, t) => field(s) = Str(t, name) ?? field(s), s => field(s));

    private static Key Choice(string name, Field<string> field, params string[] choices) =>
        new(name, (s, t) =>
        {
            if (Str(t, name) is { } picked && choices.Contains(picked)) field(s) = picked;
        }, s => field(s));

    private static Key Texts(string name, Field<List<string>> field) => new(name, (s, t) => field(s) = StrList(t, name), s => StringArray(field(s)));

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
        ]),
        ("options",
        [
            Flag("help_popups", s => ref s.HelpPopups),
            Flag("rounded_corners", s => ref s.RoundedCorners),
            Flag("show_log", s => ref s.ShowLog),
            Choice("button_glyphs", s => ref s.ButtonGlyphs, "auto", "on", "only", "off"),
            Whole("save_backups", s => ref s.SaveBackups, 0, 99),
            Whole("volume", s => ref s.Volume, 0, 100),
            new("log_levels", (s, t) =>
            {
                if (t.ContainsKey("log_levels")) s.LogLevels = StrList(t, "log_levels");
            }, s => StringArray(s.LogLevels)),
            new("debug_areas", (s, t) =>
            {
                if (t.ContainsKey("debug_areas") && StrList(t, "debug_areas") is var areas && (areas.Count == 0 || DebugArea.Mask(areas) != 0)) s.DebugAreas = areas;
            }, s => StringArray(s.DebugAreas)),
        ]),
        ("window",
        [
            Real("bottom_panel_height", s => ref s.BottomPanelHeight),
            Real("map_tree_width", s => ref s.MapTreeWidth),
            Real("inspector_width", s => ref s.InspectorWidth),
            Text("active_tab", s => ref s.ActiveTab),
            Text("settings_section", s => ref s.SettingsSection),
        ]),
        ("map",
        [
            Whole("id", s => ref s.MapId),
            Real("zoom", s => ref s.MapZoom, 0.125f, 8f),
            Flag("upper", s => ref s.ShowUpper),
            Flag("events", s => ref s.ShowEvents),
            Flag("parallax", s => ref s.ShowParallax),
            Flag("grid", s => ref s.ShowGrid),
            Flag("passability", s => ref s.ShowPassability),
            Flag("event_ids", s => ref s.ShowEventIds),
            Flag("links", s => ref s.ShowLinks),
            Flag("link_lines", s => ref s.ShowLinkLines),
            Flag("link_previews", s => ref s.ShowLinkPreviews),
            Flag("loop_copies", s => ref s.ShowLoopCopies),
            Whole("loop_copy_rings", s => ref s.LoopCopyRings, 1, 99),
            Real("loop_copy_opacity", s => ref s.LoopCopyOpacity, 0.1f, 1f),
            Flag("random_tiles", s => ref s.RandomTiles),
            Flag("link_dots", s => ref s.LinkDots),
            Flag("animate", s => ref s.AnimateTiles),
            Flag("animate_events", s => ref s.AnimateEvents),
            Flag("animate_parallax", s => ref s.AnimateParallax),
            Flag("music", s => ref s.PlayMapMusic),
            Flag("editor_view", s => ref s.EditorView),
            Flag("event_marks", s => ref s.ShowEventMarks),
            Flag("pages_from_save", s => ref s.PagesFromSave),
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
            new("party_actors", (s, t) =>
            {
                if (t.TryGetValue("party_actors", out var held) && held is TomlArray actors)
                    s.PlayPartyActors = [.. actors.Select(AsDouble).Where(id => id is >= 1 and <= 9999).Select(id => (int)id!.Value).Take(4)];
            }, s => Numbers(s.PlayPartyActors)),
        ]),
        ("yume2kki",
        [
            Flag("unlocker", s => ref s.Yume2kkiUnlocker),
            Flag("only_missing", s => ref s.Yume2kkiOnlyMissing),
            Flag("show_where", s => ref s.Yume2kkiShowWhere),
        ]),
        ("explorer", ExplorerKeys()),
    ];

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static void Write(string dir, string text) => Lcf.SafeWrite.Replace(Path.Combine(dir, FileName), Utf8NoBom.GetBytes(text));

    private static TomlArray Numbers(IEnumerable<int> values)
    {
        var array = new TomlArray();
        foreach (int value in values) array.Add((long)value);
        return array;
    }

    public void Remember(string folder)
    {
        RecentGames.RemoveAll(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase));
        RecentGames.Insert(0, folder);
        if (RecentGames.Count > MostRecent) RecentGames.RemoveRange(MostRecent, RecentGames.Count - MostRecent);
    }
}
