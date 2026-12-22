using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ItemCompare
{
    private readonly FloatingPane _pane = new("Changes###compare_changes", "##compare_pane", work.Settings.ComparePane);

    private static bool Taken(Row row) => row.Change.Pick switch
    {
        MergePick.Here => row.Here,
        MergePick.Delta => !row.Here,
        MergePick.None => false,
        _ => true,
    };

    private void Tick(Row row, bool on)
    {
        var change = row.Change;
        bool other = change.Conflict && Taken(row with { Here = !row.Here });
        var alone = row.Here ? MergePick.Here : MergePick.Delta;
        Choose(change, on ? other ? BothOf(change) ?? alone : alone : !change.Conflict || other ? row.Here ? MergePick.Delta : MergePick.Here : MergePick.None);
    }

    private static MergePick? BothOf(MergeChange change) => change.Offers(MergePick.Parts) ? MergePick.Parts : change.Offers(MergePick.Both) ? MergePick.Both : null;

    private void DrawMap(Comparison of)
    {
        float room = ImGui.GetContentRegionAvail().Y, sides = _selected == null ? 0f : Below(room, needed: room);
        DrawTop(of, _selected == null ? 0f : MathF.Max(1f, room - sides - SplitHeight));
        if (_selected != null) DrawBelow(of, sides);
    }

    private void DrawTop(Comparison of, float height)
    {
        var style = ImGui.GetStyle();
        var pane = work.Settings.ComparePane;
        bool floating = work.Settings.SidePanes == "floating";
        float avail = ImGui.GetContentRegionAvail().X, least = Em(12f), leastPane = Em(25f);
        if (pane.Width <= 0f) pane.Width = Math.Clamp(avail * 0.35f, Em(27f), Em(34f));
        pane.Width = Math.Clamp(pane.Width, leastPane, MathF.Max(leastPane, avail * 0.6f));
        ImGui.BeginChild("##compare_top", new Vector2(0f, height), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        float wide = floating || !pane.OnRight ? 0f : MathF.Max(least, avail - pane.Width - FloatingPane.SplitterWidth - style.ItemSpacing.X * 2f);
        if (!floating && !pane.OnRight) Column(last: false);
        ImGui.BeginChild("##compare_canvas", new Vector2(wide, 0f), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (floating)
        {
            Vector2 min = ImGui.GetCursorScreenPos();
            _pane.Follow(min, min + ImGui.GetContentRegionAvail(), new Vector2(leastPane, Em(6f)));
            _pane.Place();
        }
        DrawCanvas(floating ? [_pane.Rect] : []);
        ImGui.EndChild();
        if (!floating && pane.OnRight) Column(last: true);
        ImGui.EndChild();
        if (!floating || !_pane.Begin()) return;
        DrawChanges(of);
        _pane.End();

        void Column(bool last)
        {
            _pane.BeginColumn(last);
            DrawChanges(of);
            _pane.EndColumn();
        }
    }

    private float VersionsWidth => Versions.Sum(version => ButtonWidth(NameOf(version))) + Versions.Length - 1;
    private static float LooksWidth => Glyphs.Width("Game", Glyph.GameView) + 1f + Glyphs.Width("Editor", Glyph.EditorView);
    private float MapToolsWidth => VersionsWidth + MapLens.ZoomButtonsWidth + LooksWidth + Glyphs.Width("Grid", Glyph.Grid) + ImGui.GetStyle().ItemSpacing.X * 3f;

    private void DrawMapTools(ref OptionRow row)
    {
        var settings = work.Settings;
        row.Place(VersionsWidth);
        foreach (var version in Versions)
        {
            if (version != Versions[0]) ImGui.SameLine(0, 1f);
            ImGui.BeginDisabled(!Has(version));
            if (_version == version ? Theme.PrimaryButton(NameOf(version)) : ImGui.Button(NameOf(version))) _version = version;
            ImGui.EndDisabled();
            if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(HelpOf(version));
        }

        row.Place(MapLens.ZoomButtonsWidth);
        var (steps, fit) = MapLens.ZoomButtons("compare_zoom", _lens.Zoom, MapsTab.ZoomHelp);
        if (steps != 0) _lens.Step(steps);
        _fit |= fit;

        row.Place(LooksWidth);
        if (Glyphs.Button("Game", Glyph.GameView, filled: !settings.EditorView)) settings.EditorView = false;
        if (HelpHovered()) WrappedTooltip("Shows events the way the game draws them.");
        ImGui.SameLine(0, 1f);
        if (Glyphs.Button("Editor", Glyph.EditorView, filled: settings.EditorView)) settings.EditorView = true;
        if (HelpHovered()) WrappedTooltip("Shows every event as a box with its first page's graphic, like RPG Maker's editor.");

        row.Place(Glyphs.Width("Grid", Glyph.Grid));
        if (Glyphs.Button("Grid", Glyph.Grid, filled: settings.ShowGrid)) settings.ShowGrid = !settings.ShowGrid;
    }

    private void DrawChanges(Comparison of)
    {
        var style = ImGui.GetStyle();
        float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.AlignTextToFramePadding();
        TextFitted(Counted, ArrowsWidth + style.ItemSpacing.X);
        ImGui.SameLine(right - ArrowsWidth);
        DrawArrows();
        if (of.Chooses) DrawWhole();
        DrawNotes();
        float problems = ProblemsHeight(ImGui.GetContentRegionAvail());
        _listUsed = _rows.Count > 0 && DrawTable(new Vector2(0f, MathF.Max(Em(5f), ImGui.GetContentRegionAvail().Y - (problems > 0f ? problems + style.ItemSpacing.Y : 0f))));
        if (problems > 0f) DrawProblems(0f);
    }

    private void DrawWhole()
    {
        if (_merge!.Whole is { } whole)
        {
            Note(Yellow, whole);
            if (ImGui.RadioButton("This game's map", _merge.Pick == MergePick.Here)) ChooseWhole(MergePick.Here);
            ImGui.SameLine(0, OptionGap);
            if (ImGui.RadioButton($"{Theirs} map", _merge.Pick == MergePick.Delta)) ChooseWhole(MergePick.Delta);
            return;
        }
        DrawFilter(Fill);
        float room = ImGui.GetContentRegionAvail().X, half = MathF.Floor((room - ImGui.GetStyle().ItemSpacing.X) * 0.5f);
        bool beside = half >= BulkWidth;
        DrawBulk(accept: true, beside ? half : Fill);
        if (beside) ImGui.SameLine();
        DrawBulk(accept: false, Fill);
    }

    private bool DrawTable(Vector2 size)
    {
        bool ticks = Chooses;
        if (_scrollTo is { } to) ImGui.SetNextWindowScroll(new Vector2(-1f, to));
        _scrollTo = null;
        if (!ImGui.BeginTable(Id("##map_changes", By(false)), ticks ? 5 : 3, Grid | ImGuiTableFlags.ScrollY, size)) return false;
        ImGui.TableSetupScrollFreeze(0, 1);
        string side = (FileLimits.MapSide - 1).ToString();
        float at = TextWidth(Id(side, ", ", side)), by = MathF.Max(TextWidth(By(true)), TextWidth(By(false)));
        if (ticks) ControlColumn("##ticks", ImGui.GetFrameHeight());
        ControlColumn("Name", Em(7f), stretch: true);
        TextColumn("Change", TextWidth("Moved and changed") * (ticks && ImGui.GetContentRegionAvail().X < Em(30f) ? 0.7f : 1f), least: HeaderWidth("Change"));
        TextColumn("At", at, least: at);
        if (ticks) TextColumn("By", by, least: by);
        HeadersRow(SortedAs, _rows, _rowsStale, RowOrder);
        _rowsStale = false;
        Row? ticked = null;
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(_rows.Count);
        if (_reveal && _rows.FindIndex(row => row.Change == _selected) is >= 0 and int shown) clipper.IncludeItemByIndex(shown);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var row = _rows[i];
                ImGui.PushID(_shown[row.Change] * 2 + (row.Here ? 1 : 0));
                ImGui.TableNextRow();
                bool on = Taken(row);
                if (ticks)
                {
                    ImGui.TableNextColumn();
                    if (ImGui.Checkbox("##take", ref on)) ticked = row;
                    if (HelpHovered()) WrappedTooltip(TickHelp(row));
                }
                ImGui.TableNextColumn();
                if (SelectableRow(row, framed: ticks)) ticked = row;
                Swatch(ImGui.GetColorU32(ColorOf(row.Change)), framed: ticks);
                Text(row, NameOf(row));
                ImGui.TableNextColumn();
                Text(row, WhatOf(row));
                ImGui.TableNextColumn();
                Text(row, PlaceOf(row));
                if (ticks)
                {
                    ImGui.TableNextColumn();
                    Text(row, By(row.Here));
                }
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        bool used = ListUsed();
        EndGrid();
        if (ticked is { } change) Tick(change, !Taken(change));
        return used;

        void Text(Row row, string text)
        {
            if (ticks) ImGui.AlignTextToFramePadding();
            if (ticks && !Taken(row) && !row.Change.Open) TextFitted(Gray, text);
            else TextFitted(text);
        }
    }

    private string TickHelp(Row row)
    {
        var change = row.Change;
        bool taken = Taken(row);
        if (!change.Conflict)
            return row.Here ? "This game's change. " + (taken ? "Untick it to go back to how it was." : "Tick it to keep it.")
                : $"{Theirs} change. " + (change.LeftBefore ? "You left it out when you merged before. " : "") + (taken ? "Untick it to leave it out." : "Tick it to take it.");
        string both = BothOf(change) is { } pick ? $" Tick both to {Outcome(change, pick)}" + (pick == MergePick.Parts ? ": they touch different parts of the event." : ".") : "";
        return change.Why + (change.Why.Length > 0 ? " " : "") + $"Tick this to {Outcome(change, row.Here ? MergePick.Here : MergePick.Delta)}." + both;
    }

    private static Vector4 ColorOf(MergeChange change) =>
        change.Conflict && change.Side != MergeSide.Unknown ? Theme.Conflict : change is MapEventChange ev ? ColorOf(ev.Deed) : Theme.Changed;

    private static Vector4 ColorOf(EventDeed deed) => deed switch
    {
        EventDeed.Added => Theme.Added,
        EventDeed.Removed => Theme.Removed,
        EventDeed.Moved or EventDeed.MovedAndChanged => Theme.Moved,
        _ => Theme.Changed,
    };

    private static string WhatOf(Row row)
    {
        var change = row.Change;
        if (change.Side == MergeSide.Here && !row.Here || change.Side == MergeSide.Delta && row.Here) return "Unchanged";
        bool unsure = change.Side == MergeSide.Unknown;
        if (change is not MapEventChange ev) return unsure && row.Here ? "As it is here" : "Changed";
        if (unsure && row.Here) return ev.Here == null ? "Not here" : "As it is here";
        return Words.Capital(MapEventChange.Did((row.Here ? ev.ByHere : ev.ByDelta) ?? EventDeed.Changed));
    }

    private static string PlaceOf(Row row)
    {
        var at = row.Change is MapEventChange ev && (row.Here ? ev.Here ?? ev.There : ev.There ?? ev.Here) is { } found ? (found.X, found.Y) : row.Change.Square;
        return at is (int x, int y) ? $"{x}, {y}" : "";
    }
}
