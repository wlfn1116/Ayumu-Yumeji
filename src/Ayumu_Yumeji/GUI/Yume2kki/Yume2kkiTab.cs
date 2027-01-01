using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;
using Ayumu_Yumeji.Yume2kki;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Yume2kkiTab(Workspace work) : ITab
{
    public const string Experiment = "yume2kki";

    public string Title => "Yume 2kki";
    public bool Available => work.IsYume2kki && work.Settings.Experiment(Experiment);

    private const double Settle = 0.4;
    private const string AlsoPopup = "###y2_also";
    private readonly PictureWindow _picture = new("y2_picture");
    private static readonly string[] Units = ["h", "m", "s"];
    private static readonly ThemeColor SameFile = ThemeColor.Surface(18, 46, 72);

    private readonly Background<Completion> _building = new();
    private readonly Background<Tally> _counting = new();
    private readonly Background<Changes> _changing = new();
    private readonly SceneLoader _spot = new();
    private Game? _game;
    private Completion? _completion;
    private int _builtFor = -1, _buildingFor;
    private bool _refresh;
    private (int Version, double Since) _gameSeen = (-1, 0);
    private (SaveFile? Save, int Version, double Since) _saveSeen;
    private Tally? _tally;
    private (Completion? Completion, SaveFile? Save, int Version) _tallyFor, _countFor;
    private (Completion? Completion, SaveFile? Save, int Version, bool Lock) _changeFor;
    private Question? _pending;
    private bool _ask;
    private string? _viewing;
    private readonly List<Line> _lines = [];
    private readonly List<Row> _rows = [];
    private readonly Dictionary<string, int> _rowAt = [];
    private readonly List<int> _shown = [];
    private (Tally? Tally, int Translation) _rowsFor;
    private Completion? _rowsFrom;
    private int _rowsVersion;
    private (int Rows, string Filter, (GroupKind, string)? Group, bool OnlyMissing) _shownFor = (-1, "", null, false);
    private (string, (GroupKind, string)?, bool) _listed;
    private string _percent = "";
    private bool _unlockAll, _canAll;
    private string _filter = "";
    private (GroupKind Kind, string Where)? _group;
    private float _wider, _quick;
    private int _nights, _nightsSave = -1;

    private sealed record Line(Group Group, string Name, string Count, string Percent, HashSet<string> Missing, HashSet<string> Earned, bool Open);

    private sealed class Row(Entry entry, Group group, string kind, string number, string name)
    {
        public Entry Entry = entry;
        public Group Group = group;
        public readonly string Kind = kind, Number = number, Name = name;
        public string? Needs, Where;
    }

    private sealed class Question(Changes changes, string[] names)
    {
        public readonly Changes Changes = changes;
        public readonly string[] Names = names;
        public float Font, Widest;
    }

    private bool Busy => _building.Running || _counting.Running || _changing.Running;

    private bool Current => _tally != null && _completion != null && _tallyFor == (_completion, work.Save, work.SaveVersion) && _builtFor == work.GameVersion;

    private bool Viewing => work.Save == null;

    private bool Unlocking => work.Settings.Yume2kkiUnlocker && work.Save != null;

    private bool Changeable => !work.ReadOnly && !Busy && !work.IndexBuilding && Current;

    public void Draw()
    {
        if (work.Game is not { } game) return;
        if (work.Asks.Take(out ScanAsk _)) _refresh = true;
        if (SavePressed() && work.Save is { Dirty: true } && !work.ReadOnly) work.WriteSave();
        Watch(game);
        if (_tally is { } tally && _completion is { } completion && ReferenceEquals(_tallyFor.Completion, completion)) Refresh(game, completion, tally);
        BeginScrolling("##y2_scroll", 26.6f);
        if (Viewing) HelpLine("Open a save on the Game tab to see its progress and unlock what's missing.");
        else DrawTop();
        bool beside = Unlocking && _tally != null && QuickWidth <= MostGroups(ImGui.GetWindowWidth() - ImGui.GetStyle().ScrollbarSize);
        if (Unlocking && !beside && work.Save is { } save) DrawQuick(game, save, ImGui.GetContentRegionAvail().X);
        if (_tally != null)
        {
            DrawFilter();
            DrawPanes(game, beside);
        }
        DrawAlso();
        DrawPicture(game);
        ImGui.EndChild();
    }

    private void Watch(Game game)
    {
        double now = ImGui.GetTime();
        if (_gameSeen.Version != work.GameVersion) _gameSeen = (work.GameVersion, now);
        bool stale = _builtFor != work.GameVersion;
        if (!_building.Running && !_changing.Running && !work.IndexBuilding &&
            (_refresh || (stale && (_builtFor < 0 || now - _gameSeen.Since >= Settle))))
            Build(game);
        if (_completion is not { } completion || _building.Running || _changing.Running) return;
        var save = work.Save;
        if (!ReferenceEquals(_saveSeen.Save, save) || _saveSeen.Version != work.SaveVersion) _saveSeen = (save, work.SaveVersion, now);
        if (_countFor == (completion, save, work.SaveVersion) || (save != null && ReferenceEquals(_tallyFor.Save, save) && now - _saveSeen.Since < Settle)) return;
        _countFor = (completion, save, work.SaveVersion);
        var copy = save != null ? completion.Copy(save) : null;
        _counting.Start((cancel, _) => completion.Count(copy ?? completion.NewGame(), cancel));
    }

    private void Build(Game game)
    {
        _refresh = false;
        _buildingFor = work.GameVersion;
        var snapshot = GameSnapshot.Take(game);
        _building.Start((cancel, progress) => Completion.Build(snapshot, progress, cancel));
    }

    private void Change(IReadOnlySet<string>? keys, bool locking)
    {
        if (_completion is not { } completion || work.Save is not { } save || work.Game is not { } game) return;
        IReadOnlyDictionary<int, int>? prefer = keys == null && Named(game, 3936, "きずつけた") ? new Dictionary<int, int> { [3936] = 263 } : null;
        var copy = completion.Copy(save);
        _changeFor = (completion, save, work.SaveVersion, locking);
        _changing.Start((cancel, _) => locking ? completion.Lock(copy, keys, cancel) : completion.Unlock(copy, keys, prefer, cancel));
    }

    private void Changed(Changes? changes, Exception? failed)
    {
        bool locking = _changeFor.Lock;
        if (changes == null)
        {
            work.Log.LogError((locking ? "Could not lock: " : "Could not unlock: ") + failed?.Message);
            return;
        }
        if (Stale() is { } why)
        {
            work.Log.LogWarning(why);
            return;
        }
        bool asks = locking || work.Settings.Yume2kkiAskUnlocks;
        if (asks && changes.Any && changes.Also.Count > 0) (_pending, _ask) = (new Question(changes, [.. changes.Also.Select(RowText)]), true);
        else Apply(changes, locking);
    }

    private string? Stale()
    {
        bool locking = _changeFor.Lock;
        if (!ReferenceEquals(_completion, _changeFor.Completion) || _builtFor != work.GameVersion)
            return locking ? "Nothing was locked: the game changed in the meantime." : "Nothing was unlocked: the game changed in the meantime.";
        if (!ReferenceEquals(work.Save, _changeFor.Save) || work.SaveVersion != _changeFor.Version)
            return locking ? "Nothing was locked: the save changed in the meantime." : "Nothing was unlocked: the save changed in the meantime.";
        return null;
    }

    private void Apply(Changes changes, bool locking)
    {
        if (work.Save is not { } save) return;
        if (changes.Any)
        {
            changes.Apply(save, name => work.Translation?.Message(0, name) ?? name, name => work.Term(name, "actors.name"));
            work.SaveChanged();
            work.Log.Log($"{(locking ? "Locked" : "Unlocked")} {Entries(changes.Entries + changes.Also.Count)}.");
        }
        if (changes.Missed > 0) work.Log.LogWarning(locking ? $"{Entries(changes.Missed)} could not be locked." : $"{Entries(changes.Missed)} could not be unlocked.");
    }

    private static string Entries(int count) => count == 1 ? "1 entry" : $"{count} entries";

    private void Forget()
    {
        (_tally, _tallyFor, _rowsFor, _rowsFrom, _pending) = (null, default, default, null, null);
        _lines.Clear();
        _rows.Clear();
        _rowAt.Clear();
        _shown.Clear();
        _rowsVersion++;
    }

    private void Reset(Game? game)
    {
        _building.Cancel();
        _counting.Cancel();
        _changing.Cancel();
        work.EndProgress(_building);
        _spot.Dispose();
        Forget();
        (_game, _completion, _builtFor, _refresh, _group, _saveSeen, _countFor, _changeFor) = (game, null, -1, false, null, default, default, default);
    }

    public void Dispose() => Reset(null);
}
