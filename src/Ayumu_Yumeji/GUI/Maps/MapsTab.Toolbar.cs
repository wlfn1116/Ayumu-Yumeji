using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    internal static readonly float[] ZoomSteps = [0.125f, 0.25f, 0.5f, 1f, 1.5f, 2f, 3f, 4f, 6f, 8f];

    private readonly Playtest _playtest = new();
    private float _playtestEms;

    private string _title = "", _facts = "";

    public (string Title, string Facts)? Status => Map == null ? null : (_title, _facts);

    internal const string ZoomHelp = "Fit the map to the view. Ctrl+0. Scroll, or press Ctrl+Plus and Ctrl+Minus, to zoom; " +
                                     "drag with the right or middle button, or press Ctrl+arrow keys, to move.";

    private void DrawToolbar(Game game)
    {
        var settings = work.Settings;
        var map = Map;
        float gap = ImGui.GetStyle().ItemSpacing.X, left = ImGui.GetCursorPosX(), room = ImGui.GetContentRegionAvail().X;
        Span<float> widths = stackalloc float[12];
        var (fewerView, fewerEdit) = FitToolbar(widths, map != null, gap, room);
        bool nameViews = fewerView < 3, nameLayer = fewerEdit < 1, nameClip = fewerEdit < 2, nameTools = fewerEdit < 3, nameRest = fewerEdit < 4;
        bool oneLine = map != null && OneLine(widths, gap, room);

        var row = new OptionRow(gap, lines: true);
        row.Place(widths[0]);
        DrawStepButtons(game, name: fewerView < 1);
        row.Place(widths[1]);
        var (zoomed, fitted) = MapLens.ZoomButtons("zoom", settings.MapZoom, ZoomHelp);
        if (zoomed != 0) Zoom(zoomed, null);
        _fitOnDraw |= fitted;
        row.Place(widths[2]);
        ViewButton("Game", Glyph.GameView, nameViews, editor: false, "Shows events the way the game draws them.");
        ImGui.SameLine(0, 1f);
        ViewButton("Editor", Glyph.EditorView, nameViews, editor: true, "Shows every event as a box with its first page's graphic, like RPG Maker's editor.");
        row.Place(widths[3]);
        if (Glyphs.Button("Show...", Glyph.Show, name: nameViews)) ImGui.OpenPopup("##map_show");
        DrawShowPopup();
        row.Place(widths[4]);
        if (Glyphs.Button("Grid", Glyph.Grid, filled: settings.ShowGrid, name: nameViews)) settings.ShowGrid = !settings.ShowGrid;
        if (map == null) return;

        if (oneLine)
        {
            ImGui.SameLine(0, 0);
            ImGui.SetCursorPosX(left + room - EditWidth(widths, gap));
        }
        var edit = new OptionRow(gap, wraps: !oneLine, lines: true);
        edit.Place(widths[5]);
        DrawLayerButtons(nameRest);
        edit.Place(widths[6]);
        edit.Continue(DrawToolButtons(nameTools));
        edit.Place(widths[7]);
        DrawToolSwitches(nameLayer, nameTools);
        edit.Place(widths[8]);
        DrawClipButtons(map, nameClip);
        edit.Place(widths[9]);
        UndoOrRedo(Glyphs.UndoButtons(!Locked && (_doc is { Undo.Count: > 0 } || _moves.Next(again: false) != null || _selection != null || _bending != null),
                                      !Locked && (_doc is { Redo.Count: > 0 } || _moves.Next(again: true) != null), nameClip));
        edit.Place(widths[10]);
        DrawFileButtons(game, map, nameRest);
        edit.Place(widths[11]);
        DrawPlayButton(game, nameRest);
        DrawRevertDialog(game, map);
    }

    private static (int View, int Edit) FitToolbar(Span<float> widths, bool edits, float gap, float room)
    {
        int fewerView = 0, fewerEdit = 0;
        MeasureToolbar(widths, fewerView, fewerEdit);
        if (Glyphs.DropsNames)
        {
            Span<float> names = stackalloc float[12];
            MeasureToolbar(names, -1, -1);
            if (edits && OneLine(names, gap, room))
                while (fewerEdit < 4 && !OneLine(widths, gap, room)) MeasureToolbar(widths, fewerView = fewerEdit, ++fewerEdit);
            else
            {
                int lines = OptionRow.Lines(names[..5], gap);
                while (fewerView < 3 && !Fits(widths[..5], gap, room, lines)) MeasureToolbar(widths, ++fewerView, fewerEdit);
                lines = OptionRow.Lines(names[5..], gap);
                while (edits && fewerEdit < 4 && !Fits(widths[5..], gap, room, lines)) MeasureToolbar(widths, fewerView, ++fewerEdit);
            }
        }
        return (fewerView, fewerEdit);
    }

    private void DrawStepButtons(Game game, bool name)
    {
        ImGui.BeginDisabled(PlaceBeside(game, _place, -1) < 0);
        if (Glyphs.Button("Back", Glyph.Back, name: name)) Step(game, -1);
        ImGui.EndDisabled();
        Tip("Go back to the previous map and view. Alt+Left or the mouse's back button.", disabled: true);
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(PlaceBeside(game, _place, 1) < 0);
        if (Glyphs.Button("Forward", Glyph.Forward, name: name)) Step(game, 1);
        ImGui.EndDisabled();
        Tip("Go forward again. Alt+Right or the mouse's forward button.", disabled: true);
    }

    private void DrawShowPopup()
    {
        if (!BeginOptions("##map_show")) return;
        var settings = work.Settings;
        float under = ImGui.GetFrameHeight() + InnerGap;
        float fields = MathF.Max(OptionRow.ControlWidth("Destination dots", null) + OptionGap, under + LabelWidth("Copies each way"));
        ImGui.Checkbox("Events", ref settings.ShowEvents);
        ImGui.Checkbox("Event numbers", ref settings.ShowEventIds);
        ImGui.Checkbox("Teleport marks", ref settings.ShowLinks);
        DrawLinkOption("Origin dots", ref settings.OriginDots, "##origin_dot_opacity", ref settings.OriginDotOpacity, fields, !settings.ShowLinks,
            "Shows where teleports start as a filled circle in the middle of the square instead of a corner.");
        DrawLinkOption("Destination dots", ref settings.DestinationDots, "##destination_dot_opacity", ref settings.DestinationDotOpacity, fields, !settings.ShowLinks,
            "Shows a ring where teleports arrive. Double-click it to go to where they come from.");
        DrawLinkOption("Teleport links", ref settings.ShowLinkLines, "##link_line_opacity", ref settings.LinkLineOpacity, fields);
        var previews = new OptionRow(OptionGap, wraps: false);
        previews.Checkbox("Origin preview", ref settings.ShowOriginPreviews, width: fields - OptionGap);
        Tip("Hovering a square where teleports arrive shows a preview of where they come from.");
        previews.Checkbox("Destination preview", ref settings.ShowDestinationPreviews);
        Tip("Hovering a teleport event shows a preview of where it leads.");
        ImGui.Checkbox("Parallax background", ref settings.ShowParallax);
        if (ImGui.Checkbox("Copies around looping maps", ref settings.ShowLoopCopies) && Map is { ScrollType: > 0 }) Deselect();
        Tip("Shows dimmed copies around a looping map, so you can see where its edges meet. You can edit on the copies and across the edges, as if the map went on.");
        ImGui.SameLine(0, OptionGap);
        ImGui.BeginDisabled(!settings.ShowLoopCopies);
        ImGui.Checkbox("Map border", ref settings.ShowMapBorder);
        Tip("Draws a thin line around a looping map's edges, so you can see where the map ends among its copies.", disabled: true);
        ImGui.Indent(under);
        FormLabel("Copies each way", fields - under);
        ImGui.SetNextItemWidth(Em(9f));
        WholeNumber("##loop_copy_rings", ref settings.LoopCopyRings, 1, 99);
        FormLabel("Opacity", fields - under);
        DrawOpacity("##loop_copy_opacity", ref settings.LoopCopyOpacity);
        ImGui.Unindent(under);
        ImGui.EndDisabled();
        ImGui.Checkbox("Blocked collision tiles", ref settings.ShowPassability);
        ImGui.Separator();
        ColoredText(Gray, "Game view");
        ImGui.BeginDisabled(settings.EditorView);
        ImGui.Checkbox("Animated water and tiles", ref settings.AnimateTiles);
        ImGui.Checkbox("Animated events", ref settings.AnimateEvents);
        Tip("Plays the events' stepping and spinning. Events don't move from their squares.", disabled: true);
        ImGui.Checkbox("Scrolling parallax background", ref settings.AnimateParallax);
        Tip("Scrolls the parallax background at the map's speed.", disabled: true);
        ImGui.Checkbox("Boxes on events that draw nothing", ref settings.ShowEventMarks);
        ImGui.Checkbox("Event pages as the open save picks them", ref settings.PagesFromSave);
        Tip("When off, each event shows the page it would in a new game. The changes on the Conditions tab count either way.", disabled: true);
        ImGui.EndDisabled();
        ImGui.EndPopup();
    }

    private static void DrawLinkOption(string label, ref bool shown, string id, ref float opacity, float fields, bool disabled = false, string? tip = null)
    {
        var row = new OptionRow(OptionGap, wraps: false);
        row.Checkbox(label, ref shown, disabled: disabled, width: fields - OptionGap);
        if (tip != null) Tip(tip, disabled: true);
        row.Place(0f);
        DrawOpacity(id, ref opacity, disabled || !shown);
        Tip("Opacity", disabled: true);
    }

    private static void DrawOpacity(string id, ref float opacity, bool disabled = false)
    {
        int percent = (int)MathF.Round(opacity * 100f);
        ImGui.BeginDisabled(disabled);
        ImGui.SetNextItemWidth(Em(9f));
        if (SliderInt(id, ref percent, 10, 100, "%d%%")) opacity = Math.Clamp(percent, 10, 100) / 100f;
        ImGui.EndDisabled();
    }

    private void DrawLayerButtons(bool name)
    {
        LayerButton("Lower", Glyph.Lower, name, EditLayer.Lower, "Draw tiles on the lower layer. F5");
        ImGui.SameLine(0, 1f);
        LayerButton("Upper", Glyph.Upper, name, EditLayer.Upper, "Draw tiles on the upper layer. F6");
        ImGui.SameLine(0, 1f);
        LayerButton("Events", Glyph.Events, name, EditLayer.Events,
            "Edit events: click to select, Ctrl+click to add or drop one, drag to move, double-click an empty square to add one, " +
            "right-click for more. Turn on Select to select several with a box. " +
            "Del, Ctrl+X, Ctrl+C, and Ctrl+V work on the selected events; Ctrl+A selects every event. F7\n" +
            "On the map, the arrow keys move a cursor: Space selects, Enter works like a double-click, " +
            "Shift+arrow keys move the selected events, and Shift+F10 opens the menu.");
    }

    private OptionRow DrawToolButtons(bool name)
    {
        var row = new OptionRow(1f);
        bool onTiles = _layer != EditLayer.Events;
        ToolButton(ref row, "Select", Glyph.Select, name, Tool.Select, onTiles
            ? "Select an area to cut, copy, clear, or move, on both layers or only the one you're on. " +
              "Squares it leaves get the selected lower tile.\n" +
              "With the keyboard, hold Shift and press the arrow keys to select."
            : "When this is on, dragging draws a box that selects the events in it, and Ctrl+drag adds to the selection. " +
              "Dragging selected events still moves them.");
        ImGui.BeginDisabled(!onTiles);
        ToolButton(ref row, "Pencil", Glyph.Pencil, name, Tool.Pencil,
            "Draws the selected tiles. Water and terrain blend with what's around them; hold Shift to place a tile as it is. " +
            "Right-click the map, or press I, to pick up a tile; hold Shift and drag with the right button to pick up several.\n" +
            "With the keyboard, the arrow keys move a cursor on the map and Space draws there.");
        ToolButton(ref row, "Line", Glyph.Line, name, Tool.Line,
            "Drag to draw a line with the selected tiles.\nWith the keyboard, hold Shift and press the arrow keys to go to its end, then press Space.");
        ToolButton(ref row, "Curve", Glyph.Curve, name, Tool.Curve,
            "Drag a line, then move the mouse to bend it and click to draw it with the selected tiles. Right-click or press Esc to drop it.\n" +
            "With the keyboard, hold Shift and press the arrow keys to go to the line's end, press Space, bend it with the arrow keys, then press Space again.");
        ToolButton(ref row, "Rectangle", Glyph.Rectangle, name, Tool.Rectangle,
            "Drag to fill a rectangle with the selected tiles.\nWith the keyboard, hold Shift and press the arrow keys to size it, then press Space.");
        ToolButton(ref row, "Oval", Glyph.Oval, name, Tool.Oval,
            "Drag to fill an oval with the selected tiles.\nWith the keyboard, hold Shift and press the arrow keys to size it, then press Space.");
        ToolButton(ref row, "Fill", Glyph.Fill, name, Tool.Fill,
            "Fills the connected area of the clicked tile.\nWith the keyboard, the arrow keys move a cursor on the map and Space fills from there.");
        ImGui.EndDisabled();
        return row;
    }

    private void DrawToolSwitches(bool nameLayer, bool nameRandom)
    {
        var settings = work.Settings;
        ImGui.BeginDisabled(_layer == EditLayer.Events);
        if (Glyphs.Button("One layer", Glyph.Layer, filled: settings.OneLayer, name: nameLayer))
        {
            settings.OneLayer = !settings.OneLayer;
            Reselect();
        }
        ImGui.EndDisabled();
        Tip("Select, move, copy, paste, and clear tiles only on the layer you're on. The other layer stays as it is.", disabled: true);
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(Locked || _layer == EditLayer.Events);
        if (Glyphs.Button("Random", Glyph.Shuffle, filled: settings.RandomTiles, name: nameRandom)) settings.RandomTiles = !settings.RandomTiles;
        ImGui.EndDisabled();
        Tip("Each square gets a random tile from the selected ones instead of the whole block. Ctrl+click tiles in the palette to pick them one by one.", disabled: true);
    }

    private void DrawClipButtons(Map map, bool name)
    {
        float inner = InnerGap;
        bool onTiles = _layer != EditLayer.Events;
        bool selected = onTiles ? _selection != null : _chosen.Count > 0;
        if (ClipButton("Cut", Glyph.Cut, name, selected && !Locked, Helped("Ctrl+X")))
        {
            if (onTiles) CutTiles(map);
            else CutEvents(map);
        }
        ImGui.SameLine(0, inner);
        if (ClipButton("Copy", Glyph.Copy, name, selected, "Ctrl+C"))
        {
            if (onTiles) CopyTiles();
            else CopyEvents(map);
        }
        ImGui.SameLine(0, inner);
        if (ClipButton("Paste", Glyph.Paste, name, (onTiles ? CopiedTiles != null : CopiedEvents != null) && !Locked,
                Helped(onTiles ? "Pastes the cut or copied tiles in the middle of the view, ready to drag into place. Ctrl+V"
                    : "Pastes the cut or copied events in the middle of the view. Ctrl+V")))
        {
            if (onTiles) PasteTiles(map);
            else PasteEvents(map, null);
        }
        ImGui.SameLine(0, inner);
        if (ClipButton("Clear", Glyph.Clear, name, selected && !Locked, Helped(onTiles ? "Del" : "Deletes the selected events. Del")))
        {
            if (onTiles) ClearTiles(map);
            else DeleteEvents(map, Chosen(map));
        }
    }

    private void DrawFileButtons(Game game, Map map, bool name)
    {
        bool unsaved = map.Dirty || work.TreeUnsaved;
        ImGui.BeginDisabled(!unsaved || work.ReadOnly);
        if (Glyphs.Button("Save map", Glyph.Save, filled: unsaved, name: name)) SaveShown(game);
        string tree = work.TreeUnsaved ? " and the Map Tree" : "";
        Tip(work.ReadOnly ? "The game is open read-only." : $"Saves the map{tree}{(work.KeepsBackups(map.File.Path) ? " and keeps a backup of the old file" : "")}. Ctrl+S. Ctrl+Shift+S saves every changed map{tree}.", disabled: true);
        ImGui.EndDisabled();
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(!map.Dirty || work.ReadOnly);
        if (Glyphs.Button("Revert", Glyph.Revert, name: name)) ImGui.OpenPopup("Revert map");
        Tip("Discards every change since the map was last saved.", disabled: true);
        ImGui.EndDisabled();
    }

    private void DrawPlayButton(Game game, bool name)
    {
        var style = ImGui.GetStyle();
        if (Glyphs.Button("Play", Glyph.Play, name: name)) work.Play(null, testMode: true);
        Tip("Starts a test play with the playtest options. To start on a square, right-click it on the Events layer, " +
            "or move the keyboard cursor to it and press Shift+F10.");
        float playLeft = ImGui.GetItemRectMin().X;
        ImGui.SameLine(0, 1f);
        if (ImGui.ArrowButton("##playtest_options", ImGuiDir.Down)) ImGui.OpenPopup("##playtest");
        Tip("Playtest options");
        var window = ImGui.GetMainViewport();
        Vector2 edge = window.WorkPos + style.DisplaySafeAreaPadding, room = PopupRoom;
        float width = MathF.Round(Em(_playtestEms)), top = ImGui.GetItemRectMax().Y + style.ItemSpacing.Y;
        float furthest = window.WorkPos.X + window.WorkSize.X - width - style.WindowPadding.X;
        bool wraps = width > room.X;
        ImGui.SetNextWindowPos(new Vector2(MathF.Max(edge.X, MathF.Min(playLeft, furthest)), top));
        ImGui.SetNextWindowSizeConstraints(Vector2.Zero, edge + room - new Vector2(edge.X, top));
        if (wraps) ImGui.SetNextWindowSize(new Vector2(room.X, 0f));
        if (ImGui.BeginPopup("##playtest"))
        {
            float wanted = MathF.Max(ImGui.GetWindowSize().X, ImGuiP.GetCurrentWindow().ContentSizeIdeal.X + style.WindowPadding.X * 2f);
            if (!wraps) Remember(ref _playtestEms, wanted / ImGui.GetFontSize());
            if (wraps ? BeginFacts("##playtest_rows") : ImGui.BeginTable("##playtest_rows", 2, ImGuiTableFlags.SizingFixedFit))
            {
                _playtest.Rows(work, game, wraps);
                ImGui.EndTable();
            }
            _playtest.Dialogs(work, game);
            ImGui.EndPopup();
        }
    }

    private void DrawRevertDialog(Game game, Map map)
    {
        if (!BeginDialog("Revert map")) return;
        ImGui.TextUnformatted($"Drop every change to map {map.Id:0000} since it was last saved?");
        if (DangerButtons("Revert")) Revert(game);
        ImGui.EndPopup();
    }

    private static void MeasureToolbar(Span<float> widths, int view, int edit)
    {
        static float Width(string label, Glyph glyph, int dropped, int set) =>
            dropped < 0 ? ButtonWidth(label) : Glyphs.Width(label, glyph, dropped < set);
        float inner = InnerGap;
        widths[0] = Width("Back", Glyph.Back, view, 1) + inner + Width("Forward", Glyph.Forward, view, 1);
        widths[1] = MapLens.ZoomButtonsWidth;
        widths[2] = Width("Game", Glyph.GameView, view, 3) + 1f + Width("Editor", Glyph.EditorView, view, 3);
        widths[3] = Width("Show...", Glyph.Show, view, 3);
        widths[4] = Width("Grid", Glyph.Grid, view, 3);
        widths[5] = Width("Lower", Glyph.Lower, edit, 4) + Width("Upper", Glyph.Upper, edit, 4) + Width("Events", Glyph.Events, edit, 4) + 2f;
        widths[6] = Width("Select", Glyph.Select, edit, 3) + Width("Pencil", Glyph.Pencil, edit, 3) + Width("Line", Glyph.Line, edit, 3) +
                    Width("Curve", Glyph.Curve, edit, 3) + Width("Rectangle", Glyph.Rectangle, edit, 3) + Width("Oval", Glyph.Oval, edit, 3) +
                    Width("Fill", Glyph.Fill, edit, 3) + 6f;
        widths[7] = (edit < 0 ? 0f : Glyphs.Width("One layer", Glyph.Layer, edit == 0) + inner) + Width("Random", Glyph.Shuffle, edit, 3);
        widths[8] = Width("Cut", Glyph.Cut, edit, 2) + Width("Copy", Glyph.Copy, edit, 2) + Width("Paste", Glyph.Paste, edit, 2) +
                    Width("Clear", Glyph.Clear, edit, 2) + inner * 3f;
        widths[9] = Width("Undo", Glyph.Undo, edit, 2) + inner + Width("Redo", Glyph.Redo, edit, 2);
        widths[10] = Width("Save map", Glyph.Save, edit, 4) + inner + Width("Revert", Glyph.Revert, edit, 4);
        widths[11] = Width("Play", Glyph.Play, edit, 4) + (edit < 0 ? 0f : 1f + ImGui.GetFrameHeight());
    }

    private static float EditWidth(ReadOnlySpan<float> widths, float gap) =>
        widths[5] + widths[6] + widths[7] + widths[8] + widths[9] + widths[10] + widths[11] + gap * 6f;

    private static bool OneLine(ReadOnlySpan<float> widths, float gap, float room) =>
        widths[0] + widths[1] + widths[2] + widths[3] + widths[4] + gap * 4f + gap * 3f + EditWidth(widths, gap) <= room;

    private static bool Fits(ReadOnlySpan<float> widths, float gap, float room, int lines)
    {
        foreach (float width in widths)
            if (width > room) return false;
        return OptionRow.Lines(widths, gap) <= lines;
    }

    private void LayerButton(string label, Glyph glyph, bool name, EditLayer layer, string help)
    {
        if (Glyphs.Button(label, glyph, filled: _layer == layer, name: name)) SetLayer(layer);
        Tip(help);
    }

    private void ToolButton(ref OptionRow row, string label, Glyph glyph, bool name, Tool tool, string help)
    {
        bool off = Locked && tool != Tool.Select, onTiles = _layer != EditLayer.Events;
        row.Place(Glyphs.Width(label, glyph, name));
        ImGui.BeginDisabled(off);
        if (Glyphs.Button(label, glyph, filled: onTiles ? _tool == tool : _selectsEvents && tool == Tool.Select, name: name))
        {
            if (onTiles) SetTool(tool);
            else _selectsEvents = !_selectsEvents;
        }
        ImGui.EndDisabled();
        Tip(off ? ReadOnlyHelp : help, disabled: true);
    }

    private const string ReadOnlyHelp = "The game is open read-only.";

    private string Helped(string help) => Locked ? ReadOnlyHelp : help;

    private static bool ClipButton(string label, Glyph glyph, bool name, bool enabled, string help)
    {
        ImGui.BeginDisabled(!enabled);
        bool pressed = Glyphs.Button(label, glyph, name: name);
        ImGui.EndDisabled();
        Tip(help, disabled: true);
        return pressed;
    }

    private void ViewButton(string label, Glyph glyph, bool name, bool editor, string help)
    {
        var settings = work.Settings;
        if (Glyphs.Button(label, glyph, filled: settings.EditorView == editor, name: name)) settings.EditorView = editor;
        Tip(help);
    }
}
