using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MainWindow
{
    private string _settingsSection = "";

    private static readonly string[] SettingsSections = ["Interface", "Theme", "Game files", "Performance", "Experimental", "Log", "Help", UpdatesSection, "About"];

    internal static readonly (string Key, string Name, string Help)[] Experiments =
    [
        (CollaborationTab.Experiment, "Collaboration tab", "Saves your changes to a folder of their own, merges other people's changes, compares another copy of the game, imports maps from it, and tracks everyone's number ranges."),
        ("problems", "Problems tab", "Checks the game for broken teleports, doors with no way back, missing files, and unused switches and variables."),
        ("effects", "Effects tab", "Shows what each of the game's effects looks like and does, where it's given, and which events react to it. Changes all of that and makes new effects."),
        (Yume2kkiTab.Experiment, "Yume 2kki tab", "Shows an open Yume 2kki save's progress the way the game counts it, what is missing and where, and unlocks it."),
        ("ynfg_template", "YNFG template", "A button on the Game tab that adds the start of a Yume Nikki fangame: a bedroom, a dream room, a nexus, and worlds, with the parts you pick."),
        ("commands_as_text", "Commands as TKcode", "An As TKcode button and Add from TKcode... above every command list, to read, edit and write commands in TkoolBridge's TKcode."),
        ("changed_save", "Load savegame with changes", "A play mode that plays a copy of a save with some switches, variables, and the party's position changed."),
        ("rare_and_chaser", "Rare events, NPCs, and endings", "In the Editor's right-click menu: make an event rare, an NPC, a chaser, or an ending, or make it react to a switch, an item, or an effect."),
    ];

    internal static readonly (int Page, string Name)[] CodePages =
    [
        (0, "Pick from the game's text"), (932, "932 Japanese"), (1252, "1252 Western European"), (949, "949 Korean"),
        (936, "936 Chinese, simplified"), (950, "950 Chinese, traditional"), (1251, "1251 Cyrillic"),
        (1250, "1250 Central European"), (874, "874 Thai"), (1253, "1253 Greek"), (1254, "1254 Turkish"),
        (1255, "1255 Hebrew"), (1256, "1256 Arabic"), (1257, "1257 Baltic"), (65001, "65001 UTF-8"),
    ];

    internal static string CodePageName(int page) => Array.Find(CodePages, known => known.Page == page).Name ?? page.ToString();

    private static readonly string[] GlyphNames = ["Auto", "On", "Glyphs only", "Off"], GlyphKeys = ["auto", "on", "only", "off"];
    private static readonly string[] PaneNames = ["Docked", "Floating"], PaneKeys = ["docked", "floating"];
    private static readonly string[] SideNames = ["Left", "Right"], SideKeys = [SidePane.Left, SidePane.Right];

    private void DrawSettingsTab()
    {
        if (Array.IndexOf(SettingsSections, _settingsSection) < 0) _settingsSection = SettingsSections[0];

        float listWidth = 0f;
        foreach (string name in SettingsSections) listWidth = MathF.Max(listWidth, ImGui.CalcTextSize(name).X);
        listWidth += ImGui.GetStyle().WindowPadding.X * 2f + ImGui.GetStyle().FramePadding.X * 2f;

        ImGui.BeginChild("##settings_sections", new Vector2(listWidth, 0), ImGuiChildFlags.Borders);
        foreach (string name in SettingsSections)
            if (ImGui.Selectable(name, name == _settingsSection))
            {
                _settingsSection = name;
                NoteInput();
            }
        ImGui.EndChild();
        ImGui.SameLine();

        BeginScrolling(Id("##settings_", _settingsSection), LeastSettings(_settingsSection));
        float width = ImGui.GetContentRegionAvail().X;
        switch (_settingsSection)
        {
            case "Interface": DrawInterfaceSettings(width); break;
            case "Theme": DrawThemeSettings(width); break;
            case "Game files": DrawFileSettings(width); break;
            case "Performance": DrawPerformanceSettings(width); break;
            case "Experimental": DrawExperimentalSettings(width); break;
            case "Log": DrawLogSettings(width); break;
            case "Help": DrawHelp(width); break;
            case UpdatesSection: DrawUpdates(width); break;
            default: DrawAbout(width); break;
        }
        ImGui.EndChild();
    }

    private static float LeastSettings(string section) => section switch
    {
        "Performance" => 26.5f,
        "Game files" => 26f,
        "Theme" => 21f,
        UpdatesSection => 22.5f,
        "Help" => 0f,
        _ => 18.4f,
    };

    private void DrawInterfaceSettings(float width)
    {
        BeginCard("##set_interface", width, "Interface");
        var row = new OptionRow();
        row.Checkbox("Help text and popups", ref _settings.HelpPopups, "Shows the (?) markers, the gray help text, and the tooltips that explain controls.");
        row.Checkbox("Rounded corners", ref _settings.RoundedCorners);
        row.Checkbox("Say Patch instead of Delta", ref _settings.SayPatch, "What the Collaboration tab calls the folder with someone's changes to a game.");

        float label = LabelWidth("Button glyphs", "Side panes", "Map Tree", "Properties", "Explorer", "Compared maps"), combo = MathF.Max(ComboWidth(GlyphNames), ComboWidth(PaneNames));
        FormLabel("Button glyphs", label);
        ImGui.BeginDisabled(!Glyphs.Available);
        Pick("##button_glyphs", ref _settings.ButtonGlyphs, GlyphNames, GlyphKeys, combo);
        ImGui.EndDisabled();
        HelpMarker("Auto shows a glyph before each name, and only the glyph on the Editor's toolbar when the names don't fit on one line. " +
                   "With Glyphs only, hover a button or move the keyboard to it to see its name.");

        FormLabel("Side panes", label);
        Pick("##side_panes", ref _settings.SidePanes, PaneNames, PaneKeys, combo);
        HelpMarker("Docked keeps the Editor's Map Tree and Properties, the Explorer's Properties, and the changes of compared maps beside the map. " +
                   "Floating puts them in windows over the map: drag one by its title bar to move it freely at its own size, or to the left or right side to dock it there. " +
                   "Right-click the title bar to do the same, or to reset the position and size. " +
                   "The button on the right of the title bar minimizes it to a tab in the upper corner of the map; click the tab to bring it back.");

        Side("Map Tree", _settings.MapTree);
        Side("Properties", _settings.Inspector);
        Side("Explorer", _settings.ExplorerPane);
        HelpMarker("The side the Explorer's Properties are on.");
        Side("Compared maps", _settings.ComparePane);
        HelpMarker("The side the changes are on when you compare a map in Collaboration.");
        EndCard();

        void Side(string name, SidePane pane)
        {
            FormLabel(name, label);
            if (Pick(Id("##side_", name), ref pane.Side, SideNames, SideKeys, combo)) pane.Dock(pane.OnRight);
        }
    }

    private void DrawFileSettings(float width)
    {
        BeginCard("##set_files", width, "Game files");
        FieldRow("Text encoding", SettingsLabelCol);
        if (FittedCombo("##codepage", CodePageName(_settings.CodePage)))
        {
            foreach (var (page, name) in CodePages)
                if (ComboRow(name, page == _settings.CodePage)) _settings.CodePage = page;
            ImGui.EndCombo();
        }
        HelpMarker("The Windows code page of the game's text. Pick one if the text looks garbled. " +
                   "Takes effect the next time a game is opened.");

        FieldRow("Backups", SettingsLabelCol);
        SliderInt("##backups", ref _settings.SaveBackups, 0, 20);
        _settings.SaveBackups = Math.Clamp(_settings.SaveBackups, 0, 99);
        HelpMarker("How many backups to keep of each save, map, map tree, and database file. A backup is made each time a file is saved over. 0 keeps none.");
        DrawBackupFolder();

        FormLabel("Deleted files", SettingsLabelCol);
        ImGui.Checkbox("Keep in the game folder", ref _settings.KeepDeleted);
        HelpMarker("When on, deleting a map or a resource file keeps the file in the game folder with \".deleted\" added to its name. When off, the file is deleted.");

        FormLabel("Event names", SettingsLabelCol);
        ImGui.Checkbox("Follow the event's number", ref _settings.NamesFollowNumbers);
        HelpMarker("When on, an event that is renumbered or pasted gets its new number in its name too, so EV0001 becomes EV0007 and EV0001 door becomes EV0007 door. " +
                   "Names without the event's own number stay as they are.");

        RtpRow("2000 RTP", ref _settings.RtpFolder2000, is2003: false);
        RtpRow("2003 RTP", ref _settings.RtpFolder2003, is2003: true);

        FormLabel("EasyRPG Player", SettingsLabelCol);
        var style = ImGui.GetStyle();
        ImGui.SetNextItemWidth(-(Glyphs.Width("Browse...", Glyph.Browse) + style.ItemSpacing.X + HelpMarkerWidth));
        InputHint("##easyrpg_player", "Not chosen", ref _settings.EasyRpgPlayer);
        ImGui.SameLine();
        ImGui.PushID("easyrpg_player");
        if (Glyphs.Button("Browse...", Glyph.Browse) && NativeDialogs.PickFile(Path.GetDirectoryName(Lcf.OnDisk.Typed(_settings.EasyRpgPlayer)), "EasyRPG Player", Playtest.PlayerTypes, out string player))
            _settings.EasyRpgPlayer = player;
        ImGui.PopID();
        HelpMarker(Playtest.PlayerHelp);
        WarnOfPath(_playerCheck, Lcf.OnDisk.Typed(_settings.EasyRpgPlayer), Playtest.Problem);
        DrawSoundFont();

        ImGui.Spacing();
        ImGui.BeginDisabled(_work.Game == null);
        if (ImGui.Button("Reopen game") && _work.Game is { } game) _work.Guard(() => _work.OpenGame(game.Folder, game.ReadOnly));
        ImGui.EndDisabled();
        EndCard();
    }

    partial void UseSoundFont();

    partial void DrawSoundFont();

    private void DrawExperimentalSettings(float width)
    {
        BeginCard("##set_experimental", width, "Experimental");
        HelpLine("Features that are still being tried out.");
        foreach (var (key, name, help) in Experiments)
        {
            bool was = _settings.Experiment(key), on = was;
            var row = new OptionRow();
            row.Checkbox(name + "##experiment_" + key, ref on, help);
            if (on != was)
            {
                _settings.SetExperiment(key, on);
                NoteInput();
            }
            if (on && key == Yume2kkiTab.Experiment && _work.IsYume2kki)
                row.Checkbox("Ask about additional unlocks", ref _settings.Yume2kkiAskUnlocks, "When an unlock would also unlock other entries, a window lists them and asks first.");
        }
        EndCard();
    }

    private void DrawBackupFolder()
    {
        FormLabel("Backup folder", SettingsLabelCol);
        bool changed = ImGui.Checkbox("##backups_apart", ref _settings.BackupsApart);
        ImGui.SameLine();
        ImGui.BeginDisabled(!_settings.BackupsApart);
        ImGui.SetNextItemWidth(-(BrowseWidth + ImGui.GetStyle().ItemSpacing.X + HelpMarkerWidth));
        changed |= InputHint("##backup_folder", AppSettings.UsualBackupFolder, ref _settings.BackupFolder);
        ImGui.SameLine();
        string typed = Lcf.OnDisk.Typed(_settings.BackupFolder), picked = Path.IsPathFullyQualified(typed) ? typed : "";
        if (BrowseButton("backups", ref picked, _work.Game?.Folder))
        {
            _settings.BackupFolder = _work.Game is { } game && Lcf.OnDisk.Within(picked, game.Folder) ? Path.GetRelativePath(game.Folder, picked) : picked;
            changed = true;
        }
        ImGui.EndDisabled();
        if (changed) UseBackupFolder();
        HelpMarker("When on, backups go into this folder. It is made in the game's folder, or pick one anywhere else: each game then gets its own folder in it. " +
                   "Backups next to the files move there with the next save. When off, backups are kept next to the files.");
        if (_settings.BackupsApart && _work.Game is { } open)
            WarnOfPath(_backupCheck, Lcf.SafeWrite.BackupsOf(open.Folder), path => Lcf.SafeWrite.CanHoldBackups(path) ? null : "This folder can't be used, so backups stay next to the files.");
    }

    private void UseBackupFolder()
    {
        string folder = Lcf.OnDisk.Typed(_settings.BackupFolder);
        (Lcf.SafeWrite.BackupsApart, Lcf.SafeWrite.BackupFolder) = (_settings.BackupsApart, folder.Length > 0 ? folder : AppSettings.UsualBackupFolder);
    }

    private void RtpRow(string label, ref string folder, bool is2003)
    {
        FormLabel(label, SettingsLabelCol);
        ImGui.SetNextItemWidth(-(BrowseWidth + ImGui.GetStyle().ItemSpacing.X + HelpMarkerWidth));
        ImGui.PushID(label);
        bool changed = InputHint("##rtp_folder", "Found automatically", ref folder);
        ImGui.SameLine();
        changed |= BrowseButton("rtp", ref folder);
        ImGui.PopID();
        if (changed)
        {
            if (is2003) Lcf.Rtp.Override2003 = Lcf.OnDisk.Typed(folder);
            else Lcf.Rtp.Override2000 = Lcf.OnDisk.Typed(folder);
        }
        string engine = is2003 ? "2003" : "2000";
        HelpMarker($"The RPG Maker {engine} Runtime Package folder, where {engine} games find graphics, music, and sounds they don't include. " +
                   $"Leave empty to use the one installed with RPG Maker {engine}. Takes effect right away. Games with FullPackageFlag=1 in RPG_RT.ini don't use it.");
        WarnOfPath(is2003 ? _rtp2003Check : _rtp2000Check, is2003 ? Lcf.Rtp.Override2003 : Lcf.Rtp.Override2000, path => Directory.Exists(path) ? null : "There is no such folder.");
    }

    internal const string NoSuchFile = "There is no such file.";
    private readonly DiskCheck _rtp2000Check = new(), _rtp2003Check = new(), _playerCheck = new(), _backupCheck = new();

    private static void WarnOfPath(DiskCheck check, string path, Func<string, string?> problemOf)
    {
        string problem = check.Problem(path, () => path.Length == 0 ? "" : problemOf(path) ?? "");
        if (problem.Length > 0) ColoredText(Yellow, problem);
    }

    private void DrawLogSettings(float width)
    {
        BeginCard("##set_log", width, "Log");
        FormLabel("Show log", SettingsLabelCol);
        ImGui.Checkbox("##show_log", ref _settings.ShowLog);
        HelpMarker("When off, only the status row shows at the bottom of the window. A new warning or error shows there for a while.");

        Span<float> columns = stackalloc float[Math.Max(LogLevel.All.Length, DebugArea.All.Length)];
        static float Tick(string[] names, int i) => i < names.Length ? OptionRow.ControlWidth(Flag(names[i], ""), null) : 0f;
        for (int i = 0; i < columns.Length; i++) columns[i] = MathF.Max(Tick(LogLevel.All, i), Tick(DebugArea.All, i));
        int levels = FlagRow("Levels", "##level", LogLevel.All, LogLevel.Mask(_settings.LogLevels), LogLevel.Bit, columns);
        if (levels != LogLevel.Mask(_settings.LogLevels))
        {
            _settings.LogLevels = LogLevel.Values(levels);
            _log.Levels = levels;
        }

        int areas = FlagRow("Debug areas", "##area", DebugArea.All, DebugArea.Mask(_settings.DebugAreas), DebugArea.Bit, columns);
        if (areas != DebugArea.Mask(_settings.DebugAreas))
        {
            _settings.DebugAreas = DebugArea.Values(areas);
            _log.DebugAreas = areas;
        }
        HelpLine("Debug messages are logged only when the Debug level is on, and only from the areas ticked here.");
        EndCard();
    }

    private static int FlagRow(string label, string id, string[] names, int mask, Func<string, int> bit, ReadOnlySpan<float> columns)
    {
        FormLabel(label, SettingsLabelCol);
        var row = new OptionRow();
        for (int i = 0; i < names.Length; i++)
        {
            bool on = (mask & bit(names[i])) != 0;
            row.Checkbox(Flag(names[i], id), ref on, width: columns[i]);
            mask = on ? mask | bit(names[i]) : mask & ~bit(names[i]);
        }
        return mask;
    }

    private static string Flag(string name, string id) => Lcf.Words.Capital(name) + id;
}
