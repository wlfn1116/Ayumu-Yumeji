using System.Numerics;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MainWindow
{
    private readonly Logger _log;
    private readonly AppSettings _settings;
    private readonly string _settingsFile;
    private readonly Workspace _work;
    private Lcf.Game? _shownGame;
    private readonly JumpTo _jumpTo = new();
    private readonly ITab[] _tabs;

    private int _activeTab;
    private readonly MapsTab _maps;
    private readonly MapMusic _mapMusic = new();

    private bool OnMaps => !_settingsOpen && !_explorerOpen && ReferenceEquals(_tabs[_activeTab], _maps);

    private bool OnYume2kki => !_settingsOpen && !_explorerOpen && _tabs[_activeTab] is Yume2kkiTab;
    private string _restoreTab = "";
    private bool _settingsOpen;
    private const string SettingsTab = "Settings";
    private readonly ExplorerTab _explorer;
    private bool _explorerOpen;
    private float _settingsTabWidth;
    private float _bottomPanelHeight;
    private readonly bool _keepState;

    internal bool Loading => _work.IndexBuilding;

    internal bool RoundedCorners => _settings.RoundedCorners;
    internal ThemeColors Colors => _settings.Colors;

    private bool _refocused;
    private long _lookedAt;
    private int _unsavedShown;
    private string _unsavedText = "";
    private (string Path, string Name) _musicShown = ("", ""), _effectShown = ("", "");
    private readonly WriteQueue _settingsWrites;
    private string _savedText;
    private long _inputAt;

    private const int LastGameMs = 2000;
    private readonly DiskCheck _lastCheck = new(), _disksCheck = new();
    private (string Folder, bool ReadOnly)? _last;
    private StartOptions? _asked;

    public MainWindow(Logger log, AppSettings settings, string configDir, bool keepState = true, bool readOnly = false)
    {
        (_log, _settings, _settingsFile, _keepState) = (log, settings, Path.Combine(configDir, AppSettings.FileName), keepState && !settings.Locked);
        UI.DialogSizes = settings.DialogSizes;
        UI.Sorts = settings.TableSorts;
        _work = new Workspace(settings, log);
        _updater = new Updater(settings, log);
        if (_keepState) _updater.Start();
        Lcf.Rtp.Override2000 = Lcf.OnDisk.Typed(settings.RtpFolder2000);
        Lcf.Rtp.Override2003 = Lcf.OnDisk.Typed(settings.RtpFolder2003);
        UseBackupFolder();
        ApplyPerformance();
        UseSoundFont();
        _tabs =
        [
            new GameTab(_work),
            _maps = new MapsTab(_work),
            new SearchTab(_work),
            new DatabaseTab(_work),
            new CollaborationTab(_work),
            new ProblemsTab(_work),
            new EffectsTab(_work),
            new SaveTab(_work),
            new TranslationTab(_work),
            new Yume2kkiTab(_work),
            _explorer = new ExplorerTab(_work),
        ];
        _work.UnsavedMaps = () =>
        {
            int unsaved = 0;
            foreach (var tab in _tabs) unsaved += tab.Unsaved;
            return unsaved;
        };
        _work.UnsavedIn = title => Array.Find(_tabs, tab => tab.Title == title)?.Unsaved ?? 0;
        _work.ChangedMaps = () => [.. _maps.ChangedMaps()];
        _work.OtherMaps = _maps.OtherMaps;
        _work.StopThumbnails = _explorer.StopThumbnails;
        _work.RecordOnMaps = (name, changes) => _maps.Record(name, changes);
        _work.Solved = ForgetNotices;

        _bottomPanelHeight = settings.BottomPanelHeight;
        int saved = Array.FindIndex(_tabs, tab => tab.Title == settings.ActiveTab);
        if (saved >= 0) _activeTab = saved;
        if (saved >= 0 || settings.ActiveTab == SettingsTab) _restoreTab = settings.ActiveTab;
        _settingsSection = settings.SettingsSection;
        _savedText = settings.ToToml();
        _settingsWrites = new WriteQueue(new SettingsFile(_settingsFile, _savedText).Write);
        if (settings.StartedOver) _savedText = "";

        log.Levels = LogLevel.Mask(settings.LogLevels);
        log.DebugAreas = DebugArea.Mask(settings.DebugAreas);
        log.LineLogged += OnLineLogged;
        Lcf.Game.CouldNotRead = (what, why) => log.LogError($"Could not read {what}: {why}");
        log.Log(LogColor.Color(AppInfo.NameAndVersion, 0x00C3FF));
        foreach (string note in ConfigToml.TakeNotes()) OnLineLogged(LogLevel.PrefixWarning, note);

        _last = (settings.GameFolder, readOnly);
        OpenLastGame(keepState ? LastGameMs : Timeout.Infinite);
        if (_last != null) log.LogWarning($"{settings.GameFolder} can't be reached right now. The game opens as soon as it can.");
    }

    private void OpenLastGame(int patience = 0)
    {
        if (_last is not var (folder, readOnly)) return;
        string pick = _lastCheck.Problem(folder, () => folder.Length > 0 && Lcf.Game.LooksLikeGame(folder) ? ""
            : "Open the " + LogColor.White("Game") + " tab and pick an RPG Maker 2000 or 2003 game folder.", patience);
        if (_work.Game == null && !_lastCheck.Answered) return;
        _last = null;
        if (_work.Game != null) return;
        if (pick.Length > 0)
        {
            _log.Log(pick);
            return;
        }
        if (_work.OpenGame(folder, readOnly) && File.Exists(_settings.SaveFile) && Path.GetDirectoryName(_settings.SaveFile) is { } saves &&
            (Lcf.DeltaFolder.SameFolder(saves, _settings.GameFolder) || Lcf.DeltaFolder.SameFolder(saves, _work.SaveFolder(_work.Game!))))
            _work.OpenSave(_settings.SaveFile);
        if (_asked is { } options) Ask(options);
    }

    internal void Ask(StartOptions options)
    {
        if (_last != null)
        {
            _asked = options;
            return;
        }
        var asks = _work.Asks;
        if (options.Event > 0 && _settings.MapId > 0) asks.Put(new MapTarget(_settings.MapId, -1, -1, options.Event));
        if (options.Scan) asks.Put(new ScanAsk());
        if (options.Zoom > 0f) asks.Put(new ZoomAsk(Math.Clamp(options.Zoom, 0.125f, 8f)));
        if (options.Pane != null) asks.Put(new PaneAsk(options.Pane));
        if (options.Section != null) asks.Put(new SectionAsk(options.Section));
        if (options.Command <= 0) return;
        asks.Put(new CommandAsk(options.Command - 1));
        _settings.Inspector.Minimized = false;
    }

    public void OnShutdown()
    {
        try
        {
            SaveSettings();
            _settingsWrites.Finish();
        }
        catch (Exception ex) { _log.LogWarning("Could not save window state: " + ex.Message); }
        _updater.Stop();
        _work.CloseGame();
        _mapMusic.Stop();
        foreach (var tab in _tabs)
        {
            try { tab.Dispose(); }
            catch (Exception ex) { _log.LogWarning($"Could not close the {tab.Title} tab: {ex.Message}"); }
        }
        _work.FinishSaving();
        _log.LineLogged -= OnLineLogged;
    }

    private void Advance(SoundPlayer player)
    {
        string heard = player.Path;
        if (player.Update() is { } why) _log.LogError($"Could not play {Path.GetFileName(heard)}: {why}");
    }

    internal void AdvanceSounds()
    {
        SoundPlayer.Master = _settings.Volume;
        Advance(_work.Sounds);
        Advance(_work.Effects);
        _mapMusic.Advance(_work);
    }

    internal void Refocused() => _refocused = true;

    private bool LooksOutside()
    {
        long now = Environment.TickCount64;
        if (ImGui.IsAnyItemActive() || UI.AnyPopup ||
            !(_refocused || (now - _lookedAt >= LookEveryMs && !ImGui.IsAnyMouseDown())) || !DisksAnswer()) return false;
        if (_refocused) _work.Game?.RefreshFiles();
        (_refocused, _lookedAt) = (false, now);
        return true;
    }

    private bool DisksAnswer()
    {
        if (_work.Game is not { } game) return true;
        string?[] used = [game.Folder, game.WriteFolder, _work.Save?.File.Path];
        return _disksCheck.Answers(string.Join('|', used), () => used.Count(Path.Exists) == used.Count(path => path != null));
    }

    private const long LookEveryMs = 1000;

    public void Draw()
    {
        bool framed = ImGui.GetCurrentContext().NavCursorVisible;
        UI.FollowKeyboard();
        UI.TakeTyped(all: false);
        OpenLastGame();
        _work.Frame(LooksOutside());
        foreach (var tab in _tabs) tab.Frame();
        if (!ReferenceEquals(_shownGame, _work.Game))
        {
            _shownGame = _work.Game;
            UI.ForgetRows();
            _jumpTo.Forget();
            foreach (var tab in _tabs) tab.ForgetGame();
        }
        _updater.Frame();
        DrainLog();
        Texture.Collect();
        AdvanceSounds();
        _mapMusic.Update(_work, OnMaps ? _maps.OpenMap : null, _settings.PlayMapMusic);
        UI.ShowHelp = _settings.HelpPopups;
        Lcf.Words.SaysPatch = _settings.SayPatch;
        Glyphs.Use(_settings.ButtonGlyphs);

        if (_work.Asks.Take(out TabAsk asked))
        {
            string wanted = asked.Title;
            int index = Array.FindIndex(_tabs, tab => tab.Title == wanted);
            if (index >= 0)
            {
                _restoreTab = wanted;
                if (_tabs[index] != _explorer) _activeTab = index;
                (_settingsOpen, _explorerOpen) = (false, false);
            }
        }
        if (!UI.AnyPopup)
        {
            if (ImGuiP.IsKeyChordPressed((int)(ImGuiKey.ModCtrl | ImGuiKey.PageDown), ImGuiInputFlags.Repeat)) StepTab(1);
            else if (ImGuiP.IsKeyChordPressed((int)(ImGuiKey.ModCtrl | ImGuiKey.PageUp), ImGuiInputFlags.Repeat)) StepTab(-1);
        }

        var vp = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(vp.WorkPos);
        ImGui.SetNextWindowSize(vp.WorkSize);
        ImGui.Begin("##main",
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoSavedSettings);

        var avail = ImGui.GetContentRegionAvail();

        const float minTop = 160f;
        if (_bottomPanelHeight <= 0f)
            _bottomPanelHeight = MathF.Max(120f, vp.WorkSize.Y * 0.18f);
        bool showLog = _settings.ShowLog;
        var progress = _work.Progress;
        var style = ImGui.GetStyle();
        float row = ImGui.GetFrameHeight() + style.ItemSpacing.Y, status = row * (progress != null ? 2 : 1);
        float oneLine = ImGui.GetTextLineHeight() + style.WindowPadding.Y * 2f;
        var log = PaneSize.Of(_bottomPanelHeight, BottomSplitter + style.ItemSpacing.Y * 2f + status + row + oneLine, avail.Y - minTop);
        float bottom = showLog ? log.Shown : status;

        ImGui.BeginChild("##tabs_container", new Vector2(0, avail.Y - bottom), ImGuiChildFlags.None,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        DrawTabRow();
        DrawOpenTab();
        ImGui.EndChild();

        if (showLog) DrawBottomSplitter(log);
        DrawBottomPanel(showLog, progress);
        DrawUnsavedMaps();
        if (!ImGui.IsPopupOpen(UnsavedPopup)) DrawChanged();
        Playtest.DrawProblem(_work);
        _jumpTo.Draw(_work);
        ImGui.End();
        if (!framed) HideFrameOnTextBox();
        DrawFocusFrame();
        DrawSwitcher();
        SaveStateWhenChanged();
    }

    private const long SaveDelayMs = 1500;

    internal void NoteInput()
    {
        _inputAt = Environment.TickCount64;
        if (_notices.Count > 0) ForgetReadNotices();
    }

    private void CaptureState()
    {
        _settings.BottomPanelHeight = _bottomPanelHeight;
        _settings.ActiveTab = _restoreTab.Length > 0 ? _restoreTab : ShownTitle;
        _settings.SettingsSection = _settingsSection;
    }

    private void SaveStateWhenChanged()
    {
        if (_inputAt == 0 || Environment.TickCount64 - _inputAt < SaveDelayMs) return;
        _inputAt = 0;
        SaveSettings();
    }

    private void SaveSettings()
    {
        CaptureState();
        string text = _settings.ToToml();
        if (!_keepState || text == _savedText) return;
        _savedText = text;
        _settingsWrites.Put(_settingsFile, text);
    }
}
