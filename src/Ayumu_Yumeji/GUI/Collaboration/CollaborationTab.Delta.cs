using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CollaborationTab
{
    private string _modeText = "", _modeProblem = "";
    private readonly Background<DeltaMetadata> _describing = new();
    private DeltaMetadata? _described, _ownFor;
    private (DeltaMetadata? Of, string? Text) _outside;
    private (DeltaMetadata? Of, float Widest) _ownNames;
    private readonly List<int> _own = [];
    private Game? _describedFor;
    private int? _stamp;
    private long _polled;

    private CollaborationMode Mode => work.Data.Mode ?? new(false, "");

    private bool Keep(CollaborationMode next)
    {
        try { work.Data.SetMode(next); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not save the collaboration mode: {ex.Message}");
            return false;
        }
        return true;
    }

    private void Switch(Game game, CollaborationMode next)
    {
        _modeProblem = next.Delta.Length == 0 ? ""
            : DeltaFolder.Overlaps(next.Delta, game.Folder) ? $"The {Words.Delta} folder has to be outside the game folder."
            : !Directory.Exists(next.Delta) ? ""
            : !DeltaFolder.Fits(next.Delta) ? $"That folder has other files in it. Pick an empty folder or a {Words.Delta} folder."
            : DeltaFiles.OtherKind(game, next.Delta) ?? "";
        if (_modeProblem.Length > 0 && (next.On || game.Delta == null)) return;
        if (_modeProblem.Length > 0) next = Mode with { On = false };
        if (next.On && !Directory.Exists(next.Delta))
            try { Directory.CreateDirectory(next.Delta); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                _modeProblem = $"Could not make the folder: {ex.Message}";
                return;
            }
        string? delta = next.On ? next.Delta : null;
        if (delta == null ? game.Delta == null : game.Delta != null && DeltaFolder.SameFolder(delta, game.Delta))
        {
            Keep(next);
            return;
        }
        work.Guard(() =>
        {
            if (Keep(next)) work.OpenGame(game.Folder, work.ReadOnly);
        });
    }

    private void DrawMode(Game game, float width)
    {
        BeginCard("##collaboration_mode", width, "Collaboration mode");
        var style = ImGui.GetStyle();
        FormLabel(FolderLabel, LabelColumn);
        ImGui.SetNextItemWidth(-(BrowseWidth + OptionRow.ControlWidth("On", null) + style.ItemSpacing.X * 2f));
        InputHint("##delta", "Folder for your changes", ref _modeText);
        bool entered = EnterPressed();
        ImGui.SameLine();
        entered |= BrowseButton("delta", ref _modeText, Parent(game));
        string folder = OnDisk.Typed(_modeText, Parent(game));
        if (entered && folder.Length > 0) Switch(game, Mode with { Delta = _modeText = folder });
        ImGui.SameLine();
        bool on = game.Delta != null;
        ImGui.BeginDisabled(folder.Length == 0 && !on);
        if (ImGui.Checkbox("On", ref on)) Switch(game, new CollaborationMode(on, _modeText = folder));
        ImGui.EndDisabled();
        if (HelpHovered(disabled: true)) WrappedTooltip($"Saves your changes to the {Words.Delta} folder and leaves the game folder as it is.");
        if (_modeProblem.Length > 0) ColoredText(Yellow, _modeProblem);
        if (game.Delta != null) DrawOwn(game);
        EndCard();
    }

    private void DrawOwn(Game game)
    {
        if (!ReferenceEquals(_describedFor, game) || _described is not { Changes.Count: > 0 } meta) return;
        ImGui.Spacing();
        if (!ReferenceEquals(_outside.Of, meta)) _outside = (meta, work.Data.OwnRange()?.Outside(meta.Changes));
        if (_outside.Text is { } outside)
        {
            WrappedText(Yellow, $"You write outside your range: {outside}.");
        }
        if (!ReferenceEquals(_ownNames.Of, meta)) _ownNames = (meta, WidestName(meta.Changes));
        bool framed = meta.Changes.Any(change => change.Compares);
        if (!ImGui.BeginTable(Id("##own ", _ownNames.Widest.ToString("0")), 4, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, Rows(meta.Changes.Count, framed ? ImGui.GetFrameHeight() : ImGui.GetTextLineHeight())))) return;
        bool fresh = !ReferenceEquals(_ownFor, meta);
        if (fresh)
        {
            _ownFor = meta;
            _own.Clear();
            for (int i = 0; i < meta.Changes.Count; i++) _own.Add(i);
        }
        ImGui.TableSetupScrollFreeze(0, 1);
        ChangeColumns(_ownNames.Widest);
        ControlColumn("Change", Em(10f), stretch: true);
        ControlColumn("##compare", CompareWidth);
        HeadersRow("delta_changes", _own, fresh, column => DeltaOrder(column, meta.Changes.Count, i => meta.Changes[i], i => Described(meta.Changes[i])));
        DeltaChange? compared = null;
        foreach (int row in VisibleRows(_own.Count))
        {
            var change = meta.Changes[_own[row]];
            ImGui.PushID(_own[row]);
            ImGui.TableNextRow();
            Texts(framed, change.Type, Shown(change), Described(change));
            ImGui.TableNextColumn();
            if (change.Compares && CompareButton()) compared = change;
            ImGui.PopID();
        }
        EndGrid();
        if (compared != null) CompareOwn(game, meta, compared);
    }

    private static void Texts(bool framed, params ReadOnlySpan<string> texts)
    {
        foreach (string text in texts)
        {
            ImGui.TableNextColumn();
            if (framed) ImGui.AlignTextToFramePadding();
            TextFitted(text);
        }
    }

    private void CompareOwn(Game game, DeltaMetadata meta, DeltaChange? picked)
    {
        Game under, over;
        try { (under, over) = Halves(game.Folder, game.CodePage, game.Delta!); }
        catch (Exception ex) when (LcfIO.Failed(ex))
        {
            work.Log.LogError($"Could not read the {Words.Delta} to compare it: {ex.Message}");
            _compare.Close();
            return;
        }
        var changes = (picked == null ? meta.Changes : _own.Select(i => meta.Changes[i])).Where(change => change.Compares).ToList();
        List<Comparison> all = [.. changes.Select(change => new Comparison(Titled(change), () => LcfIO.Readable(() => DeltaFolder.Between(under, over, change)), under, over, null) { Key = $"{change.Part} {change.Id}" })];
        if (picked == null) _compare.Renew(all);
        else Open(all, changes.IndexOf(picked));
        _comparedOwn = meta;
    }

    private static (Game Under, Game Over) Halves(string folder, int page, string delta) => (Game.Open(folder, page, readOnly: true), Game.Open(folder, page, readOnly: true, [delta]));

    private string Titled(DeltaChange change) => $"{change.Type} {Shown(change)}".TrimEnd();

    private float WidestName(IEnumerable<DeltaChange> changes) => changes.Select(change => ImGui.CalcTextSize(Shown(change)).X).DefaultIfEmpty().Max();

    private static void ChangeColumns(float name)
    {
        TextColumn("Type", TextWidth("Battler Animation"), least: Em(4f));
        TextColumn("Name", MathF.Min(name, Em(18f)), least: Em(9f));
    }

    private string Shown(DeltaChange change) =>
        change.Part is DeltaChange.MapPart or DeltaChange.TreePart && change.Name.Length > 0 ? (change with { Name = work.MapName(change.Name) }).Label : change.Label;

    private Comparison<int>? DeltaOrder(string column, int count, Func<int, DeltaChange> change, Func<int, string> described) => column switch
    {
        "Type" => ByText(count, i => change(i).Type),
        "Name" => ByText(count, i => Shown(change(i))),
        "Change" => ByText(count, described),
        _ => null,
    };

    private static string Described(DeltaItem item) =>
        item.LeftOut > 0 ? $"{Words.Counted(item.LeftOut, "change")} left out before" : Described(item.Change with { Detail = item.Detail });

    private static string Described(DeltaChange change) => change switch
    {
        { Detail: DeltaFolder.UsedWithoutName } => "Used without a name",
        { Detail: DeltaFolder.Named } => "Named",
        { Kind: DeltaKind.Added } => "Added",
        { Kind: DeltaKind.Removed } => "Removed",
        { Part: DeltaChange.MapPart, Detail.Length: > 0 } => Words.Capital(change.Detail),
        _ => change.Detail.Length > 0 ? "Changed: " + change.Detail : "Changed",
    };

    public void Frame()
    {
        TakeMerged();
        if (_describedFor != null && work.Game?.Delta == null)
        {
            _describedFor = null;
            DeltaFolder.Forget();
        }
        if (_merging.Running || work.Game is not { Delta: { } delta } game) return;
        if (_describing.TryTake(out var described, out var failed))
        {
            if (failed != null) work.Log.LogError($"Could not read the {Words.Delta} folder: " + failed.Message);
            else if (described != null && ReferenceEquals(_describedFor, game))
            {
                _described = described;
                if (!game.ReadOnly)
                    try { DeltaFolder.Write(delta, described); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { work.Log.LogWarning($"Could not save the list of your changes: {ex.Message}"); }
            }
        }
        long now = Environment.TickCount64;
        if (now - _polled < 2000) return;
        _polled = now;
        int stamp;
        try
        {
            var files = new HashCode();
            foreach (string file in DeltaFolder.Files(delta)) files.Add((file, FileStamp.Of(OnDisk.Place(delta, file))));
            stamp = files.ToHashCode();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        bool fresh = !ReferenceEquals(_describedFor, game);
        if (stamp == _stamp && !fresh) return;
        (_stamp, _describedFor) = (stamp, game);
        if (fresh) _described = null;
        (string folder, int page) = (game.Folder, game.CodePage);
        string? collaborator = work.Data.Collaborator is { Length: > 0 } name ? name : null;
        _describing.Start((cancel, _) =>
        {
            var (under, over) = Halves(folder, page, delta);
            return DeltaFolder.Describe(under, over, collaborator, cancel);
        });
    }
}
