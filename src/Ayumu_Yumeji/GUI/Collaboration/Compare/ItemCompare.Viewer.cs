using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ItemCompare
{
    private readonly PictureWindow _pictures = new("compare_pictures");
    private readonly MapLens _pictureLens = MapLens.ForPictures();
    private bool _twice, _whole;
    private Vector2 _pictureExtent;

    private sealed record Pair(Cell Here, Cell There, MergePart? Part = null)
    {
        public Cell[] Cells { get; } = [Here, There];
    }

    private const float Apart = 8f;

    private Pair? Pictured(MergeChange change)
    {
        Pair? pair = change switch
        {
            RecordChange when _cells.TryGetValue(change, out var cells) => new(cells.Here, cells.There),
            MapSettingChange { Field: var field } => new(SettingCell(field, here: true), SettingCell(field, here: false)),
            MapEventChange when change == _listed => _facts.Select(fact => new Pair(fact.Here, fact.There, fact.Part)).FirstOrDefault(Shows),
            _ => null,
        };
        return pair != null && Shows(pair) ? pair : null;

        static bool Shows(Pair pair) => pair.Here.Sights.Count + pair.There.Sights.Count > 0;
    }

    private readonly record struct PictureLayout(Vector2 Pane, Vector2 Each, int Count, int Across)
    {
        public static PictureLayout Of(Cell[] cells, Vector2 pane)
        {
            Vector2 each = cells.SelectMany(cell => cell.Sights).Aggregate(Vector2.Zero, (most, sight) => Vector2.Max(most, sight.Pixels() ?? Vector2.Zero));
            var layout = new PictureLayout(pane, each, cells.Max(cell => cell.Sights.Count), 1);
            return layout with { Across = Enumerable.Range(1, layout.Count).MaxBy(columns => PixelFit(pane, layout.With(columns), float.MaxValue)) };
        }

        public Vector2 Extent => With(Across);

        private Vector2 With(int columns)
        {
            Vector2 cells = new(columns, (Count + columns - 1) / columns);
            return Each * cells + (cells - Vector2.One) * Apart;
        }

        public Vector2 Place(int i, Vector2 pixels) => new Vector2(i % Across, i / Across) * (Each + new Vector2(Apart)) + (Each - pixels) * 0.5f;
    }

    private void DrawPictures()
    {
        if (!_twice && !_pictures.IsOpen) return;
        var pair = _selected == null ? null : Pictured(_selected);
        if (_twice && pair != null)
        {
            _pictures.Open();
            _whole = true;
        }
        _twice = false;
        if (!_pictures.IsOpen) return;
        var style = ImGui.GetStyle();
        float gap = style.ItemSpacing.X, line = ImGui.GetFrameHeight() + style.ItemSpacing.Y;
        Vector2 around = DialogAround(new Vector2(gap, line * 2f)), first = Snap(ImGui.GetMainViewport().WorkSize * 0.9f);
        if (!_pictures.Begin(_selected == null ? "" : NameOf(_selected), pair != null, first, around + new Vector2(Em(28f), Em(10f)), work)) return;

        var change = _selected!;
        var cells = pair!.Cells;
        Vector2 start = ImGui.GetCursorScreenPos(), room = ImGui.GetContentRegionAvail(), pane = new(MathF.Floor((room.X - gap) * 0.5f), room.Y - line * 2f);
        var layout = PictureLayout.Of(cells, pane);
        if (layout.Extent != _pictureExtent) (_pictureExtent, _whole) = (layout.Extent, true);
        var lens = _pictureLens;
        if (_whole) lens.Fit(pane, layout.Extent);
        var was = (lens.Zoom, lens.Center);
        bool fit = false;
        if (UndoPressed() is not 0 and var way) TakeBack(again: way > 0);
        else if (ImGui.GetIO().KeyCtrl) LensKeys(lens, pane, ref fit);

        for (int side = 0; side < 2; side++)
        {
            ImGui.SetCursorScreenPos(start + new Vector2((pane.X + gap) * side, 0f));
            DrawSide(change, pair, here: side == 0, pane.X);
        }
        Vector2 Corner(int side) => start + new Vector2((pane.X + gap) * side, line);
        for (int side = 0; side < 2; side++)
        {
            if (cells[side].Sights.Count == 0) continue;
            ImGui.SetCursorScreenPos(Corner(side));
            Canvas(side == 0 ? "##here" : "##there", pane, keys: false);
            bool active = ImGui.IsItemActive();
            lens.Move(Corner(side), pane, MouseOver(), active);
            if (active && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f)) lens.Center -= ImGui.GetIO().MouseDelta / lens.Zoom;
        }
        for (int side = 0; side < 2; side++)
        {
            if (cells[side].Sights.Count == 0) continue;
            ImGui.PushID(side);
            DrawPane(cells[side], Corner(side), layout, cells[0].Sights.Count + cells[1].Sights.Count == 1);
            ImGui.PopID();
        }

        ImGui.SetCursorScreenPos(start + new Vector2(0f, line + pane.Y + style.ItemSpacing.Y));
        float left = ImGui.GetCursorPosX();
        var (zoomed, fitted) = MapLens.ZoomButtons("picture_zoom", lens.Zoom,
            "Fit the pictures to the view. Ctrl+0. Scroll, or press Ctrl+Plus and Ctrl+Minus, to zoom; drag, or press Ctrl+arrow keys, to move.");
        if (zoomed != 0) lens.Step(zoomed);
        _whole = fit || fitted || _whole && was == (lens.Zoom, lens.Center);
        StepPictures(change, left, room.X);
        ImGui.EndPopup();
    }

    private void StepPictures(MergeChange change, float left, float wide)
    {
        var all = change is MapEventChange ? [] : _rows.Select(row => row.Change).Distinct().Where(other => other == change || other is not MapEventChange && Pictured(other) != null).ToList();
        if (all.Count < 2) return;
        ImGui.SameLine();
        ImGui.SetCursorPosX(left + MathF.Floor((wide - PictureWindow.StepsWidth) * 0.5f));
        int place = all.IndexOf(change), step = PictureWindow.Steps(place > 0, place < all.Count - 1);
        if (step != 0) Select(all[place + step]);
    }

    private void DrawPane(Cell cell, Vector2 at, PictureLayout layout, bool alone)
    {
        var (lens, pane) = (_pictureLens, layout.Pane);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(at, at + pane, GameArt.Back);
        dl.AddOutline(at, at + pane, GameArt.Edge);
        dl.PushClipRect(at + Vector2.One, at + pane - Vector2.One, true);
        Vector2 topLeft = lens.View(at, pane, layout.Extent).TopLeft;
        foreach (var (i, sight) in cell.Sights.Index())
        {
            if (sight.Pixels() is not { } pixels) continue;
            Vector2 size = Snap(pixels * lens.Zoom) + new Vector2(2f), corner = Snap(topLeft + layout.Place(i, pixels) * lens.Zoom) - Vector2.One;
            dl.AddOutline(corner, corner + size, GameArt.Edge);
            sight.Show(dl, corner, size, lens.Zoom);
            Vector2 min = Vector2.Max(corner, at), max = Vector2.Min(corner + size, at + pane);
            if (min.X < max.X && min.Y < max.Y)
                PictureWindow.Picture(Id("##picture", i.ToString()), min, max, pixels, list => sight.Draw(list, Vector2.Zero, 1f), alone, work.Log);
        }
        dl.PopClipRect();
    }

    private static void LensKeys(MapLens lens, Vector2 pane, ref bool fit)
    {
        uint keys = ImGui.GetID("##lens_keys");
        foreach (var key in (ReadOnlySpan<ImGuiKey>)[ImGuiKey.LeftArrow, ImGuiKey.RightArrow, ImGuiKey.UpArrow, ImGuiKey.DownArrow]) ImGuiP.SetKeyOwner(key, keys);
        var (x, y) = GridCursor.Arrows();
        lens.Center += new Vector2(x, y) * pane / (8f * lens.Zoom);
        ZoomKeys(lens, ref fit);
    }

    private void DrawSide(MergeChange change, Pair pair, bool here, float wide)
    {
        var (cell, pick, picked) = (here ? pair.Here : pair.There, here ? MergePick.Here : MergePick.Delta, pair.Part?.Pick ?? change.Pick);
        float right = ImGui.GetCursorPosX() + wide;
        InlineLabel(here ? Ours : Theirs);
        float room = right - ImGui.GetCursorPosX();
        if (!Chooses || change is MapEventChange && (pair.Part == null || !change.ByPart)) ColoredText(Gray, Fit(cell.Text, room));
        else
        {
            ImGui.PushID(here ? "##here" : "##there");
            bool other = picked == (here ? MergePick.Delta : MergePick.Here);
            if (Take(cell.Text, picked == pick, other, room - ImGui.GetFrameHeight() - InnerGap, ""))
            {
                if (pair.Part is { } part) Choose(change, [part], pick, "graphic");
                else Choose(change, pick);
            }
            ImGui.PopID();
        }
    }
}
