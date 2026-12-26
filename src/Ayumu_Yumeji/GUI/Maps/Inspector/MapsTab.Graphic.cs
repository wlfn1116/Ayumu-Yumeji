using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly GridCursor _graphicCursor = new();
    private bool _focusGraphic, _openGraphic;

    private void DrawGraphicDialog(MapScene scene, Map map, MapEvent ev, EventPage page)
    {
        OpenAsked("Graphic", ref _openGraphic);
        if (!BeginDialog("Graphic")) return;
        DrawGraphicPicker(scene, map, ev, page, ImGui.GetMainViewport().WorkSize - new Vector2(Em(3f), Em(8f)));
        ImGui.Spacing();
        if (ImGui.Button("Close", DialogButton) || EscapePressed()) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private void FocusGraphic()
    {
        if (!_focusGraphic) return;
        _focusGraphic = false;
        ImGui.SetKeyboardFocusHere();
    }

    internal static readonly Vector2 GraphicEms = new Vector2(60f, 68f) / 17f;

    private bool GraphicPreview(EventPage page)
    {
        Vector2 box = Snap(GraphicEms * ImGui.GetFontSize()), at = ImGui.GetCursorScreenPos();
        bool clicked = ImGui.InvisibleButton("##graphic_preview", box);
        MapCanvas.Graphic(ImGui.GetWindowDrawList(), _scene, page, at, box, work.Settings.AnimateEvents ? (long)(ImGui.GetTime() * 60.0) : 0);
        return clicked;
    }

    private void DrawGraphicPicker(MapScene scene, Map map, MapEvent ev, EventPage page, Vector2 room)
    {
        if (page.UsesTile)
        {
            if (scene.Palette(upper: true) is { } palette) DrawTileGraphic(palette, map, ev, page, room);
            else ColoredText(Gray, scene.Problem ?? "The map's tileset has no picture.");
            return;
        }
        DrawFrameChoice(map, ev, page);
        if (scene.CharSet(page.CharSet) is { } sheet) DrawSheetGraphic(sheet.Texture, sheet.Key, map, ev, page, room);
        else if (!scene.ReadsCharSet(page.CharSet)) ColoredText(Gray, $"CharSet\\{page.CharSet} is missing or can't be read.");
    }

    private void DrawTileGraphic(Texture palette, Map map, MapEvent ev, EventPage page, Vector2 room)
    {
        const int columns = TileSet.PaletteColumns, rows = TileId.UpperCount / columns;
        var dl = ImGui.GetWindowDrawList();
        var mouse = ImGui.GetIO().MousePos;
        int scale = Math.Clamp((int)MathF.Min(room.X / palette.Width, room.Y / palette.Height), 1, (int)PixelZoom(2f));
        float cell = TileSet.Size * scale;
        Vector2 origin = ImGui.GetCursorScreenPos(), size = new Vector2(palette.Width, palette.Height) * scale;
        FocusGraphic();
        ImGui.InvisibleButton("##tile_graphic", size, ImGuiButtonFlags.EnableNav);
        var tiles = _graphicCursor;
        bool keys = tiles.Update(columns, rows);
        DrawPalette(dl, palette, origin, size);
        int n = Math.Clamp(page.CharIndex, 0, TileId.UpperCount - 1);
        Vector2 at = origin + new Vector2(n % columns, n / columns) * cell;
        dl.AddPicked(at, at + new Vector2(cell));
        if (keys) tiles.Mark(dl, origin, new Vector2(cell));
        else tiles.Place(n % columns, n / columns);
        int picked;
        if (MouseActivated())
            picked = Math.Clamp((int)((mouse.X - origin.X) / cell), 0, columns - 1) + Math.Clamp((int)((mouse.Y - origin.Y) / cell), 0, rows - 1) * columns;
        else if (tiles.Space || tiles.Enter) picked = tiles.X + tiles.Y * columns;
        else return;
        if (Locked || picked == page.CharIndex) return;
        var before = ev.Clone();
        page.CharIndex = picked;
        Commit(map, ev, before, merge: false);
    }

    private void DrawSheetGraphic(Texture sheet, uint back, Map map, MapEvent ev, EventPage page, Vector2 room)
    {
        var dl = ImGui.GetWindowDrawList();
        var grid = CharSetGrid.Of(page.CharSet, sheet.Width, sheet.Height);
        var whole = GameArt.Frame(sheet, GraphicKind.Whole);
        float scale = PixelFit(room, whole.Size, PixelZoom(2f));
        Vector2 origin = ImGui.GetCursorScreenPos(), size = whole.Size * scale;
        FocusGraphic();
        ImGui.InvisibleButton("##sheet_graphic", size, ImGuiButtonFlags.EnableNav);
        var frames = _graphicCursor;
        bool keys = frames.Update(CharSetGrid.Columns, CharSetGrid.Rows);
        dl.AddRectFilled(origin, origin + size, back != 0 ? back : GameArt.Back);
        GameArt.Draw(dl, whole, origin, scale);
        var marked = CharSetGrid.OfCell(frames.X, frames.Y);
        int index = Math.Clamp(page.CharIndex, 0, 7), step = Math.Clamp(page.Pattern, 0, 2), direction = Math.Clamp(page.Direction, 0, 3);
        Vector2 frame = new Vector2(grid.Width, grid.Height) * scale, at = At(index, step, direction);
        dl.AddPicked(at, at + frame);
        if (keys)
        {
            Vector2 min = At(marked.Index, marked.Step, marked.Direction);
            frames.MarkAt(dl, min, min + frame);
        }
        else
        {
            var (column, row) = CharSetGrid.CellOf(index, step, direction);
            frames.Place(column, row);
        }
        (int Index, int Step, int Direction) to;
        if (MouseActivated())
        {
            Vector2 clicked = (ImGui.GetIO().MousePos - origin) / scale;
            to = grid.At((int)clicked.X, (int)clicked.Y);
        }
        else if (frames.Space || frames.Enter) to = marked;
        else return;
        if (Locked || to == (page.CharIndex, page.Pattern, page.Direction)) return;
        var before = ev.Clone();
        (page.CharIndex, page.Pattern, page.Direction) = to;
        Commit(map, ev, before, merge: false);

        Vector2 At(int index, int step, int direction)
        {
            var (x, y) = grid.Frame(index, step, direction);
            return origin + new Vector2(x, y) * scale;
        }
    }

    private void DrawFrameChoice(Map map, MapEvent ev, EventPage page)
    {
        int direction = Math.Clamp(page.Direction, 0, 3), step = Math.Clamp(page.Pattern, 0, 2);
        ImGui.BeginDisabled(Locked);
        if (BeginFacts("##frame_form", PageLabel))
        {
            FactName("Direction", framed: true);
            ImGui.SetNextItemWidth(Fill);
            bool turned = Dropdown("##direction", ref direction, EventPage.DirectionNames);
            FactName("Pattern", framed: true);
            ImGui.SetNextItemWidth(Fill);
            turned |= Dropdown("##pattern", ref step, EventPage.PatternNames);
            EndFacts();
            if (turned && !Locked)
            {
                var before = ev.Clone();
                (page.Direction, page.Pattern) = (direction, step);
                Commit(map, ev, before, merge: false);
            }
        }
        ImGui.EndDisabled();
    }

    private static readonly string[] PageLabels = ["Movement type", "Frequency", "Trigger", "Priority", "Animation type", "Movement speed", "Direction", "Pattern"];

    private static float PageLabel => PageLabels.Max(TextWidth);
}
