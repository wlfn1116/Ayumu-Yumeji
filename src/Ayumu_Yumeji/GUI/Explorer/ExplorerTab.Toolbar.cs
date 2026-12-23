using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private static readonly string[] Arrangements = ["Links", "Levels", "Distance from the Start/Center", "Branches from the Start/Center", "Map tree", "Folders"],
                                     ArrangementKeys = ["links", "levels", "distance", "branches", "tree", "folders"];
    private static readonly string[] Colours = ["None", "Distance from the Start/Center", "Folder"], ColourKeys = ["none", "distance", "folder"];
    private static readonly string[] LinkKinds = ["All", "Two-way", "One-way"], LinkKeys = ["all", "two-way", "one-way"];
    private static readonly string[] Unreached = ["Show", "Dim", "Hide"], UnreachedKeys = ["show", "dim", "hide"];

    private void DrawToolbar(MapGraph graph)
    {
        var row = new OptionRow(ImGui.GetStyle().ItemSpacing.X);
        DrawStepButtons(ref row, graph);
        DrawArrangement(ref row, graph);
        DrawZoomButtons(ref row, graph);
        row.Place(Glyphs.Width("Show...", Glyph.Show));
        if (Glyphs.Button("Show...", Glyph.Show)) ImGui.OpenPopup("##explorer_show");
        DrawShowPopup();
        DrawExportButtons(ref row, graph);
        DrawOnlyButtons(ref row);
    }

    private void DrawStepButtons(ref OptionRow row, MapGraph graph)
    {
        float inner = InnerGap, square = ImGui.GetFrameHeight();
        row.Place(square * 2f + inner);
        ImGui.BeginDisabled(!CanStep(-1));
        if (Glyphs.Square("<##explorer_back", Glyph.Back, "Back  Alt+Left", square)) Step(graph, -1);
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(!CanStep(1));
        if (Glyphs.Square(">##explorer_forward", Glyph.Forward, "Forward  Alt+Right", square)) Step(graph, 1);
        ImGui.EndDisabled();
    }

    private void DrawArrangement(ref OptionRow row, MapGraph graph)
    {
        var settings = work.Settings;
        float inner = InnerGap, arrangement = ComboWidth(Arrangements);
        row.Place(TextWidth("Arrangement") + inner + arrangement);
        InlineLabel("Arrangement", inner);
        if (Pick("##arrangement", ref settings.ExplorerArrangement, Arrangements, ArrangementKeys, arrangement) && _placed)
        {
            _glide = ((float[])_x.Clone(), (float[])_y.Clone(), ImGui.GetTime());
            _fit = true;
        }

        row.Place(Glyphs.Width("Arrange again", Glyph.Refresh));
        ImGui.BeginDisabled(settings.ExplorerArrangement != "links" || _progress >= 0f || graph.Count == 0);
        if (Glyphs.Button("Arrange again", Glyph.Refresh)) Arrange(graph);
        ImGui.EndDisabled();
        Tip("Lays out all the maps again.", disabled: true);
    }

    private void DrawZoomButtons(ref OptionRow row, MapGraph graph)
    {
        float inner = InnerGap, square = ImGui.GetFrameHeight();
        row.Place(square * 2f + inner * 3f + Glyphs.Width("Fit", Glyph.Fit) + Glyphs.Width("Go to Start/Center", Glyph.Home));
        if (Glyphs.Square("-##explorer_out", Glyph.ZoomOut, "Zoom out", square)) ZoomBy(1f / 1.5f, null);
        ImGui.SameLine(0, inner);
        if (Glyphs.Square("+##explorer_in", Glyph.ZoomIn, "Zoom in", square)) ZoomBy(1.5f, null);
        ImGui.SameLine(0, inner);
        if (Glyphs.Button("Fit", Glyph.Fit)) (_fit, _fitGlides) = (true, true);
        Tip("Fits every shown map in the view. F");
        ImGui.SameLine(0, inner);
        if (Glyphs.Button("Go to Start/Center", Glyph.Home)) Reveal(graph.Center, always: true);
        Tip("Moves the view to the Start/Center map. Home");
    }

    private void DrawShowPopup()
    {
        if (!ImGui.BeginPopup("##explorer_show")) return;
        var settings = work.Settings;
        float label = LabelWidth("Not reached from the Start/Center", "Thumbnails");
        float combo = MathF.Max(ComboWidth(Colours), ComboWidth(ThumbnailKinds));
        ImGui.Checkbox("Names", ref settings.ExplorerNames);
        FormLabel("Thumbnails", label);
        ImGui.BeginDisabled(!settings.ExplorerThumbnails);
        int kind = settings.ExplorerWholeMaps ? 1 : 0;
        ImGui.SetNextItemWidth(combo);
        if (Dropdown("##thumbnail_kind", ref kind, ThumbnailKinds)) settings.ExplorerWholeMaps = kind == 1;
        ImGui.EndDisabled();
        FormLabel("Colour", label);
        Pick("##colour", ref settings.ExplorerColour, Colours, ColourKeys, combo);
        FormLabel("Links", label);
        Pick("##links", ref settings.ExplorerLinks, LinkKinds, LinkKeys, combo);
        FormLabel("Not reached from the Start/Center", label);
        Pick("##unreached", ref settings.ExplorerUnreached, Unreached, UnreachedKeys, combo);
        Tip("Maps no link reaches from the Start/Center. Teleports whose map comes from variables may still reach them.");
        ImGui.Checkbox("Maps with no links", ref settings.ExplorerUnlinked);
        ImGui.Checkbox("Bookmarks and notes", ref settings.ExplorerShowMarks);
        Tip("Marks the bookmarked maps on the graph, and shows a map's note where the mouse rests on it.");
        ImGui.Checkbox("Hide spoilers", ref settings.ExplorerHideSpoilers);
        Tip("Maps not reached yet show no name, picture, note, or route. With a save open that is every map it has no way to; without one, the maps not reached from the Start/Center or farther from it than Only maps up to.");
        ImGui.BeginDisabled(_compared == null);
        ImGui.Checkbox("Highlight changes", ref settings.ExplorerChanges);
        ImGui.EndDisabled();
        Tip("Draws the links added, removed, and changed since the other version in their own colours.", disabled: true);
        DrawDepthLimit();
        ImGui.SeparatorText("Colours");
        DrawGradient(label);
        FormLabel("No way found", label);
        string unreached = settings.ExplorerUnreachedColour;
        if (ColourSquare("##unreached_colour", ref unreached)) settings.ExplorerUnreachedColour = unreached;
        if (ImGui.Button("Reset colours"))
            (settings.ExplorerGradient, settings.ExplorerUnreachedColour) = ([.. Config.AppSettings.DefaultGradient], Config.AppSettings.DefaultUnreached);
        ImGui.EndPopup();
    }

    private void DrawDepthLimit()
    {
        var settings = work.Settings;
        float inner = InnerGap;
        bool limited = settings.ExplorerDepthLimit;
        int depth = settings.ExplorerDepth;
        ImGui.Checkbox("Only maps up to", ref settings.ExplorerDepthLimit);
        ImGui.SameLine(0, inner);
        ImGui.SetNextItemWidth(NumberWidth);
        if (ImGui.InputInt("##depth", ref depth, 0, 0)) settings.ExplorerDepth = Math.Clamp(depth, 0, Config.AppSettings.MostDepth);
        ImGui.SameLine(0, inner);
        ImGui.TextUnformatted("teleports from the Start/Center");
        if (limited != settings.ExplorerDepthLimit || (limited && depth != settings.ExplorerDepth)) (_fit, _fitGlides) = (true, true);
    }

    private void DrawExportButtons(ref OptionRow row, MapGraph graph)
    {
        row.Place(Glyphs.Width("Export...", Glyph.Export));
        ImGui.BeginDisabled(!CanExport(graph));
        if (Glyphs.Button("Export...", Glyph.Export)) Export(graph);
        ImGui.EndDisabled();

        row.Place(Glyphs.Width("Version compare...", Glyph.Compare));
        ImGui.BeginDisabled(_comparing.Running);
        if (Glyphs.Button("Version compare...", Glyph.Compare)) Compare(graph);
        ImGui.EndDisabled();
        Tip("Picks another folder of this game and lists the links that differ from this version's.", disabled: true);
        row.Place(Glyphs.Width("Thumbnails", Glyph.Picture));
        if (Glyphs.Button("Thumbnails", Glyph.Picture, filled: work.Settings.ExplorerThumbnails)) work.Settings.ExplorerThumbnails = !work.Settings.ExplorerThumbnails;
    }

    private void DrawOnlyButtons(ref OptionRow row)
    {
        float routes = Glyphs.Width("Routes only", Glyph.Directions), connections = Glyphs.Width("Connections only", Glyph.Link);
        float outward = Glyphs.Width("Out", Glyph.Upload), inward = Glyphs.Width("In", Glyph.Download);
        row.Right(routes + connections + outward + inward + ImGui.GetStyle().ItemSpacing.X * 3f);
        row.Place(routes);
        ImGui.BeginDisabled(_shownRoutes.Count == 0 && !_onlyRoutes);
        if (Glyphs.Button("Routes only", Glyph.Directions, filled: _onlyRoutes)) (_onlyRoutes, _onlyConnections) = (!_onlyRoutes, false);
        ImGui.EndDisabled();
        Tip("Shows only the maps on ticked routes, laid out from start to end. R", disabled: true);

        row.Place(connections);
        ImGui.BeginDisabled(_selected == 0 && !_onlyConnections);
        if (Glyphs.Button("Connections only", Glyph.Link, filled: _onlyConnections)) (_onlyConnections, _onlyRoutes) = (!_onlyConnections, false);
        ImGui.EndDisabled();
        Tip("Shows only the selected map and the maps it leads to or that lead to it. White arrows go both ways with no conditions. Click another map to see its connections. C", disabled: true);
        ImGui.BeginDisabled(!_onlyConnections);
        row.Place(outward);
        if (DirectionButton("Out", Glyph.Upload, _connectionsOut, OutRoute) && (_connectionsIn || !_connectionsOut)) _connectionsOut = !_connectionsOut;
        Tip("Yellow arrows to the maps it leads to. Ctrl+C", disabled: true);
        row.Place(inward);
        if (DirectionButton("In", Glyph.Download, _connectionsIn, InRoute) && (_connectionsOut || !_connectionsIn)) _connectionsIn = !_connectionsIn;
        Tip("Cyan arrows from the maps that lead to it. Alt+C", disabled: true);
        ImGui.EndDisabled();
    }

    private bool DirectionButton(string label, Glyph glyph, bool on, int route)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, on ? RouteColour(route) : ImGui.GetColorU32(ImGuiCol.TextDisabled));
        bool pressed = Glyphs.Button(label, glyph);
        ImGui.PopStyleColor();
        return pressed;
    }

    private static readonly string[] ThumbnailKinds = ["Arrival screen", "Whole map"];

    private void DrawGradient(float label)
    {
        var stops = work.Settings.ExplorerGradient;
        var style = ImGui.GetStyle();
        float square = ImGui.GetFrameHeight(), inner = style.ItemInnerSpacing.X;
        FormLabel("Distance", label);
        float wide = MathF.Max(Em(10f), stops.Count * (square + inner) - inner);
        Vector2 at = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton("##gradient", new Vector2(wide, square)) && ImGui.IsMouseReleased(ImGuiMouseButton.Left))
        {
            float along = Math.Clamp((ImGui.GetIO().MousePos.X - at.X) / wide, 0f, 1f);
            uint colour = Shade(along);
            stops.Insert(Math.Min((int)(along * (stops.Count - 1)) + 1, stops.Count - 1), $"#{colour & 0xFF:X2}{colour >> 8 & 0xFF:X2}{colour >> 16 & 0xFF:X2}");
        }
        var dl = ImGui.GetWindowDrawList();
        for (int step = 0; step < (int)wide; step += 2)
            dl.AddRectFilled(new Vector2(at.X + step, at.Y + 3f), new Vector2(at.X + MathF.Min(step + 2, wide), at.Y + square - 3f), Shade(step / wide));
        HelpMarker("Click the bar to add a colour. Click a colour to change it; right-click it or press Delete to remove it.");
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + label);
        int gone = -1;
        for (int i = 0; i < stops.Count; i++)
        {
            if (i > 0) ImGui.SameLine(0, inner);
            string colour = stops[i];
            if (ColourSquare(Id("##stop", i.ToString()), ref colour)) stops[i] = colour;
            if ((ImGui.IsItemClicked(ImGuiMouseButton.Right) || DeleteOnItem()) && stops.Count > 2) gone = i;
        }
        if (gone >= 0) stops.RemoveAt(gone);
    }

    private static bool ColourSquare(string id, ref string colour)
    {
        int rgb = Convert.ToInt32(colour[1..], 16);
        var picked = new Vector3((rgb >> 16 & 0xFF) / 255f, (rgb >> 8 & 0xFF) / 255f, (rgb & 0xFF) / 255f);
        if (!ImGui.ColorEdit3(id, ref picked, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoLabel | ImGuiColorEditFlags.NoOptions)) return false;
        colour = $"#{(int)MathF.Round(picked.X * 255f):X2}{(int)MathF.Round(picked.Y * 255f):X2}{(int)MathF.Round(picked.Z * 255f):X2}";
        return true;
    }
}
