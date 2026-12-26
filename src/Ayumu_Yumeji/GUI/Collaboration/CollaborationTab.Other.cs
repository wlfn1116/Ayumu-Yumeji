using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CollaborationTab
{
    private Game? _other;
    private string _otherFolder = "", _otherOf = "", _problem = "";
    private readonly Background<Differences> _comparing = new();
    private bool _compareAgain;
    private List<CopyChange> _changes = [];
    private bool _compared;
    private int _import;
    private readonly List<string> _imported = [];
    private MapImport? _plan;
    private bool _openPlan;
    private sealed record Differences(Game Other, List<CopyChange> Changes);
    private const string PlanPopup = "Import maps###import_maps";

    private void DrawOther(Game game, float width)
    {
        BeginCard("##other_copy", width, "Another copy of the game");
        FormLabel("Other copy", LabelColumn);
        ImGui.SetNextItemWidth(-BrowseWidth - ImGui.GetStyle().ItemSpacing.X);
        InputHint("##other", FittingHint("A second full copy of this game, to see what differs, merge its changes or import its maps", "A second full copy of this game"),
                  ref _otherFolder);
        bool entered = EnterPressed();
        ImGui.SameLine();
        entered |= BrowseButton("other", ref _otherFolder, Parent(game));
        if (entered) Pick(game, OnDisk.Typed(_otherFolder, Parent(game)));
        if (_problem.Length > 0) WrappedText(Yellow, _problem);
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
        if (_compareAgain) Compare(game, other);
        if (_comparing.TryTake(out var differences, out var failed))
        {
            _compared = differences != null;
            if (differences != null) (_other, _changes) = (differences.Other, differences.Changes);
            else work.Log.LogError("Could not compare the two copies: " + failed!.Message);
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
        ControlColumn("Differences", Em(14f), stretch: true);
        ControlColumn("##compare", CompareWidth);
        HeadersRow("differences", _changes, false, ChangeOrder);
        int compared = 0;
        foreach (int i in VisibleRows(_changes.Count))
        {
            var change = _changes[i];
            int map = change.Map;
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.PushID(i);
            RowSelectable("##change", framed: true, overlap: true);
            if (map > 0 && (RowDoubleClicked() || EnterOnItem()) && game.MapFiles.ContainsKey(map))
                work.OpenMap(new MapTarget(map, -1, -1));
            ImGui.SameLine(0, 0);
            ImGui.AlignTextToFramePadding();
            TextFitted(map > 0 ? Words.Numbered(map, work.MapName(game.Tree.Name(map) is { Length: > 0 } name ? name : other.Tree.Name(map))) : change.Part);
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            TextFitted(change.What);
            ImGui.TableNextColumn();
            if (change.Inside && CompareButton()) compared = map;
            ImGui.PopID();
        }
        EndGrid();
        if (compared == 0) return;
        var maps = _changes.Where(change => change.Inside).Select(change => change.Map).ToList();
        Open([.. maps.Select(map => new Comparison(work.MapLabel(map), () => LcfIO.Readable(() => MapMerge.Between(game, other, map)), game, other, null) { Counts = "difference" })], maps.IndexOf(compared));
    }

    private static Comparison<CopyChange>? ChangeOrder(string column) => column switch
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
                if (other.Tree.Maps.TryGetValue(id, out var info) && info.IsMap && ComboRow(MapsTab.NodeLabel(work, info), id == _import, id)) _import = id;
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
        if (!BeginDialog(PlanPopup, BodyScrolls)) return;
        if (_plan is not { } plan)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        BeginBody();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + Em(36f));
        if (plan.Blocked is { } blocked) ColoredText(Red, blocked);
        else
        {
            ImGui.TextUnformatted($"Imports {Described(plan.Nodes)}" + (plan.Files.Count > 0 ? $", and copies {Words.Counted(plan.Files.Count, "file")} they need." : "."));
            foreach (string warning in plan.Warnings) ColoredText(Yellow, warning);
        }
        ImGui.PopTextWrapPos();
        EndBody();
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

    private static string Described(IReadOnlyList<MapImport.Node> nodes)
    {
        int maps = nodes.Count(node => !node.IsArea), areas = nodes.Count - maps;
        return Words.Counted(maps, "map") + (areas > 0 ? $" and {Words.Counted(areas, "area")}" : "") + $" as {Words.Listed(nodes.Select(node => node.To.ToString("0000")))}";
    }

    private void Compare(Game game, Game other)
    {
        var (mine, page) = (GameSnapshot.Take(game), work.Settings.CodePage);
        _compareAgain = false;
        _comparing.Start((cancel, _) =>
        {
            var theirs = OpenCopy(other.Folder, mine, page);
            return new Differences(theirs, GameCompare.Changes(Saved(game), theirs, cancel));
        });
    }

    private static Game OpenCopy(string folder, GameSnapshot of, int page)
    {
        DeltaFiles.CheckFolder(folder);
        return Game.OpenCopy(folder, of, page);
    }

    private void Pick(Game game, string folder)
    {
        try { Show(game, folder.Length == 0 ? null : OpenCopy(folder, GameSnapshot.Take(game), work.Settings.CodePage), folder); }
        catch (Exception ex) when (LcfIO.Failed(ex)) { Show(game, null, folder, ex.Message); }
    }

    private void Show(Game game, Game? other, string folder, string problem = "")
    {
        _comparing.Cancel();
        (_other, _otherOf, _otherFolder, _problem, _compareAgain, _compared, _changes, _import) = (other, game.Folder, folder, problem, false, false, [], 0);
        _imported.Clear();
    }

    private void Import(Game game, MapImport plan, bool force = false)
    {
        if (work.ReadOnly || !ReferenceEquals(work.Game, game)) return;
        work.TrySave("import the maps", force, () =>
        {
            var made = plan.Apply(work.Settings.SaveBackups, force);
            _imported.Clear();
            _imported.Add($"Imported {Described(made)}" + (plan.Files.Count > 0 ? $", and copied {Words.Counted(plan.Files.Count, "file")}." : "."));
            _imported.AddRange(plan.Warnings);
            work.GameChanged();
            work.Reindex(made.Where(n => !n.IsArea).Select(n => n.To));
            work.Log.Log(_imported[0]);
            if (_compared && _other is { } other) Compare(game, other);
        }, () => Import(game, plan, force: true));
    }
}
