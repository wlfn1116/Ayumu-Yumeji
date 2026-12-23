using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CollaborationTab
{
    private Game? _other;
    private string _otherFolder = "", _otherOf = "", _problem = "";
    private readonly Background<List<(int Map, string What)>> _comparing = new();
    private Game? _comparingFor;
    private List<(int Map, string What)> _changes = [];
    private bool _compared;
    private int _import;
    private readonly List<string> _imported = [];
    private MapImport? _plan;
    private bool _openPlan;
    private const string PlanPopup = "Import maps###import_maps";

    private void DrawOther(Game game, float width)
    {
        if (_otherOf != game.Folder) Show(game, null, _otherFolder);
        BeginCard("##other_copy", width, "Another copy of the game");
        FormLabel("Other copy", LabelColumn);
        ImGui.SetNextItemWidth(-BrowseWidth - ImGui.GetStyle().ItemSpacing.X);
        InputHint("##other", FittingHint("A second full copy of this game, to see what differs, merge its changes or import its maps", "A second full copy of this game"),
                  ref _otherFolder);
        bool entered = EnterPressed();
        ImGui.SameLine();
        entered |= BrowseButton("other", ref _otherFolder, Parent(game));
        if (entered && OnDisk.Typed(_otherFolder, Parent(game)) is { Length: > 0 } folder) Pick(game, folder);
        if (_problem.Length > 0) ColoredText(Yellow, _problem);
        if (_other is { } other)
        {
            ImGui.Spacing();
            DrawCompare(game, other);
            ImGui.Spacing();
            DrawImport(game, other);
        }
        EndCard();
    }

    private void DrawCompare(Game game, Game other)
    {
        if (!ReferenceEquals(_comparingFor, game)) _comparing.Cancel();
        if (_comparing.TryTake(out var changes, out var failed))
        {
            if (failed != null) work.Log.LogError("Could not compare the two copies: " + failed.Message);
            (_changes, _compared) = (changes ?? [], true);
        }
        ImGui.BeginDisabled(_comparing.Running);
        if (ImGui.Button(_compared ? "Compare again" : "Compare")) Compare(game, other);
        ImGui.EndDisabled();
        Tip("Compares the saved files of both copies, map by map.", disabled: true);
        ImGui.SameLine();
        if (ImGui.Button("Merge..."))
        {
            (_incoming, _showMerge) = (other.Folder, true);
            Plan(game);
        }
        Tip("Lists the other copy's changes under Merge, where you choose which ones to take.");
        if (_comparing.Running || _compared)
        {
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, _comparing.Running ? "Comparing..." : Words.Counted(_changes.Count, "difference"));
        }
        if (!_compared || _changes.Count == 0 || !ImGui.BeginTable("##changes", 3, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, Rows(_changes.Count, ImGui.GetFrameHeight()))))
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        TextColumn("Map", Em(22f), least: Em(9f));
        ImGui.TableSetupColumn("Differences", ImGuiTableColumnFlags.WidthStretch);
        ControlColumn("##compare", CompareWidth);
        HeadersRow("differences", _changes, false, ChangeOrder);
        int compared = 0;
        foreach (int i in VisibleRows(_changes.Count))
        {
            var (map, what) = _changes[i];
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.PushID(i);
            RowSelectable("##change", framed: true, overlap: true);
            if (map > 0 && (RowDoubleClicked() || EnterOnItem()) && game.MapFiles.ContainsKey(map))
                work.OpenMap(new MapTarget(map, -1, -1));
            ImGui.SameLine(0, 0);
            ImGui.AlignTextToFramePadding();
            TextFitted(map > 0 ? Words.Numbered(map, work.MapName(game.Tree.Name(map) is { Length: > 0 } name ? name : other.Tree.Name(map))) : "Database");
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            TextFitted(what);
            ImGui.TableNextColumn();
            if (InBoth(map) && CompareButton()) compared = map;
            ImGui.PopID();
        }
        EndGrid();
        if (compared == 0) return;
        var maps = _changes.Select(change => change.Map).Where(InBoth).ToList();
        Open(game, [.. maps.Select(map => new Comparison(work.MapLabel(map), () => LcfIO.Readable(() => MapMerge.Between(game, other, map)), game, other, null) { Counts = "difference" })], maps.IndexOf(compared));

        bool InBoth(int map) => map > 0 && game.MapFiles.ContainsKey(map) && other.MapFiles.ContainsKey(map);
    }

    private static Comparison<(int Map, string What)>? ChangeOrder(string column) => column switch
    {
        "Map" => (a, b) => a.Map.CompareTo(b.Map),
        "Differences" => (a, b) => Natural.Compare(a.What, b.What),
        _ => null,
    };

    private void DrawImport(Game game, Game other)
    {
        FormLabel("Map", LabelColumn);
        float import = ButtonWidth("Import...");
        ImGui.SetNextItemWidth(MathF.Min(Em(28f), ImGui.GetContentRegionAvail().X - import - ImGui.GetStyle().ItemSpacing.X));
        string picked = other.Tree.Maps.TryGetValue(_import, out var shown) && shown.IsMap ? MapsTab.NodeLabel(work, shown) : "";
        if (FittedCombo("##import", picked))
        {
            foreach (int id in other.Tree.Order)
                if (other.Tree.Maps.TryGetValue(id, out var info) && info.IsMap && ComboRow(MapsTab.NodeLabel(work, info) + "##" + id, id == _import)) _import = id;
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        ImGui.BeginDisabled(!other.MapFiles.ContainsKey(_import) || work.ReadOnly);
        if (ImGui.Button("Import...")) (_plan, _openPlan) = (MapImport.Plan(game, other, _import), true);
        ImGui.EndDisabled();
        Tip("Copies the map and the maps under it into this game under new map numbers, with the files they need. " +
            "Switches, variables and common events keep their numbers.", disabled: true);
        foreach (string line in _imported) TextFitted(line);
    }

    private void DrawPlan(Game game)
    {
        OpenAsked(PlanPopup, ref _openPlan);
        if (!BeginDialog(PlanPopup)) return;
        if (_plan is not { } plan)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + Em(36f));
        if (plan.Blocked is { } blocked) ColoredText(Red, blocked);
        else
        {
            int maps = plan.Nodes.Count(n => !n.IsArea), areas = plan.Nodes.Count - maps;
            ImGui.TextUnformatted($"Imports {Words.Counted(maps, "map")}" + (areas > 0 ? $" and {Words.Counted(areas, "area")}" : "") +
                                  $" as {string.Join(", ", plan.Nodes.Select(n => n.To.ToString("0000")))}" +
                                  (plan.Files.Count > 0 ? $", and copies {Words.Counted(plan.Files.Count, "file")} they need." : "."));
            foreach (string warning in plan.Warnings) ColoredText(Yellow, warning);
        }
        ImGui.PopTextWrapPos();
        ImGui.Spacing();
        bool go = false;
        if (plan.Blocked == null && Theme.PrimaryButton("Import", DialogButton)) go = true;
        if (plan.Blocked == null) ImGui.SameLine();
        if (CancelButton()) _plan = null;
        ImGui.EndPopup();
        if (!go) return;
        _plan = null;
        work.Guard(() => Import(game, plan));
    }

    private void Compare(Game game, Game other)
    {
        var (mine, theirs) = (GameSnapshot.Take(game), GameSnapshot.Take(other));
        _comparingFor = game;
        _comparing.Start((cancel, _) => GameCompare.Changes(mine, theirs, cancel));
    }

    private void Pick(Game game, string folder)
    {
        try { Show(game, Game.OpenCopy(folder, GameSnapshot.Take(game), work.Settings.CodePage), folder); }
        catch (Exception ex) when (LcfIO.Failed(ex)) { Show(game, null, folder, "Not a game folder: " + ex.Message); }
    }

    private void Show(Game game, Game? other, string folder, string problem = "")
    {
        _comparing.Cancel();
        (_other, _otherOf, _otherFolder, _problem, _compared, _changes, _import) = (other, game.Folder, folder, problem, false, [], 0);
        _imported.Clear();
    }

    private void Import(Game game, MapImport plan, bool force = false)
    {
        if (work.ReadOnly || !ReferenceEquals(work.Game, game)) return;
        work.TrySave("import the maps", force, () =>
        {
            var made = plan.Apply(work.Settings.SaveBackups, force);
            _imported.Clear();
            _imported.Add($"Imported {Words.Counted(made.Count(n => !n.IsArea), "map")} as {string.Join(", ", made.Select(n => n.To.ToString("0000")))}" +
                          (plan.Files.Count > 0 ? $", and copied {Words.Counted(plan.Files.Count, "file")}." : "."));
            _imported.AddRange(plan.Warnings);
            work.GameChanged();
            work.Reindex(made.Where(n => !n.IsArea).Select(n => n.To));
            work.Log.Log(_imported[0]);
            if (_compared && _other is { } other) Compare(game, other);
        }, () => Import(game, plan, force: true));
    }
}
