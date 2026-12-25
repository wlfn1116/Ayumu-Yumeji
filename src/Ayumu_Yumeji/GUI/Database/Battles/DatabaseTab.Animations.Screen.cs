using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private void StopAnimation()
    {
        if (_animationPlayFrom >= 0.0 && _animationSound.Length > 0 && work.IsPlaying("Sound", _animationSound)) work.Effects.Stop();
        (_animationPlayFrom, _animationSound) = (-1.0, "");
    }

    // The game runs at 60 ticks a second, 2 per animation frame. A flash is strongest as its frame starts, loses a sixth
    // of its strength each frame, and is gone after 11 ticks. The numbers come from EasyRPG Player's measurements.
    private uint AnimationFlash(SortedDictionary<int, ChunkList> timings, int key, double since)
    {
        if (!timings.TryGetValue(key, out var timing)) return 0;
        int ticks = (int)(since * 60.0) - (_form.Int(AnimationTimingDef, timing, "frame") - 1) * 2;
        if (ticks < 0 || ticks > 10) return 0;
        int strength = Math.Min((7 - (ticks + 1) / 2) * _form.Int(AnimationTimingDef, timing, "flash_power") / 6, 31);
        if (strength <= 0) return 0;
        uint Part(string part) => (uint)Math.Clamp(_form.Int(AnimationTimingDef, timing, part) * 8, 0, 255);
        return Part("flash_red") | Part("flash_green") << 8 | Part("flash_blue") << 16 | (uint)(strength * 8) << 24;
    }

    private Texture? AnimationTargetShape(Game game, Database db) =>
        _animationTargetShape.Get(game, db.Table(DbSections.Enemies).TryGetValue(_animationTarget, out var enemy)
            ? game.Asset("Monster", _form.Str(LcfSchema.Struct("Enemy"), enemy, "battler_name")) : null, keyed: true, Tone.White);

    private (int Cell, FrameGrip Grip) AnimationCellAt(SortedDictionary<int, ChunkList> cells, Vector2 place, in AnimationStage stage)
    {
        if (cells.TryGetValue(_animationCell, out var picked) && GameArt.InUse(picked) && stage.Grip(picked, place) is { Holds: true } held) return (_animationCell, held);
        foreach (var (key, cell) in cells.Reverse())
        {
            if (!GameArt.InUse(cell)) continue;
            var (min, max) = stage.Box(cell);
            var grip = stage.Grip(cell, place);
            if (grip.Holds || Inside(place, min, max)) return (key, grip);
        }
        return default;
    }

    private static int CellInUse(SortedDictionary<int, ChunkList> cells, int nth)
    {
        foreach (var (key, cell) in cells)
            if (GameArt.InUse(cell) && nth-- == 0) return key;
        return 0;
    }

    private readonly record struct AnimationStage(Vector2 Middle, float Scale, float Side)
    {
        public Vector2 Half => GameArt.Screen * 0.5f * Scale;

        public (Vector2 Min, Vector2 Max) Box(ChunkList cell)
        {
            Vector2 center = Middle + new Vector2(cell.Int(3), cell.Int(4)) * Scale, half = new(Side * cell.Int(5, 100) / 100f * Scale * 0.5f);
            return (center - half, center + half);
        }

        public FrameGrip Grip(ChunkList cell, Vector2 at)
        {
            var (min, max) = Box(cell);
            return FrameGrip.Under(at, min, max, FrameGrip.Center);
        }
    }

    private readonly record struct AnimationMoment(int Frame, SortedDictionary<int, ChunkList>? Timings = null, double Since = 0.0);

    private bool AnimationPlays => _animationPlayFrom >= 0.0;

    private SortedDictionary<int, ChunkList> CellsOf(ChunkList frame) => _form.Records(AnimationFrameDef, frame, "cells");

    private SortedDictionary<int, ChunkList> CellsShown(ChunkList frame)
    {
        var cells = CellsOf(frame);
        if (_animationDrag.Frame != _animationFrame) StopCellDrag();
        return _animationDragged is { } dragged && cells.ContainsKey(_animationDrag.Cell) ? new(cells) { [_animationDrag.Cell] = dragged } : cells;
    }

    private void StopCellDrag() => (_animationDrag, _animationDragged) = (default, null);

    private void DrawAnimationScreen(Game game, Database db, Bound animation, SortedDictionary<int, ChunkList> frames)
    {
        var style = ImGui.GetStyle();
        bool large = animation.Int("large") != 0;
        float side = large ? 128f : 96f, strip = side + style.ScrollbarSize + 2f;
        var sheet = work.Previews.Get(game, large ? "Battle2" : "Battle", animation.Str("animation_name"), keyed: true);
        frames.TryGetValue(_animationFrame, out var frame);
        DrawAnimationTools(animation, frames, frame);
        var moment = PlayAnimation(db, animation);
        var cells = frame != null ? CellsShown(frame) : null;
        var shownCells = moment.Frame == _animationFrame ? cells : frames.TryGetValue(moment.Frame, out var other) ? CellsOf(other) : null;

        Vector2 size = new(Inner, MathF.Max(Em(6f), ImGui.GetContentRegionAvail().Y - strip - style.ItemSpacing.Y));
        Vector2 at = GameArt.Box("##screen", size, keys: true);
        bool keys = _cellCursor.Update(Math.Max(1, _cellsShown), 1), menu = false;
        if (keys && _cellCursor.Step.X == 0 && _cellCursor.Step.Y != 0 && ImGui.GetIO() is { KeyCtrl: false, KeyAlt: false }) _cellCursor.MoveBy(_cellCursor.Step.Y, 0);
        var stage = new AnimationStage(at + new Vector2(MathF.Floor(size.X * 0.5f), MathF.Floor(size.Y * 0.5f)),
                                       MathF.Max(1f, MathF.Floor(MathF.Min((size.X - 2f) / GameArt.Screen.X, (size.Y - 2f) / GameArt.Screen.Y))), side);
        var dl = ImGui.GetWindowDrawList();
        GameArt.ClipInside(dl, at, size);
        DrawAnimationStage(dl, game, db, animation, stage, moment);
        if (sheet != null && shownCells != null) GameArt.AnimationFrame(dl, sheet, shownCells, large, stage.Middle, stage.Scale);
        Sampling.Smooth(dl);
        if (moment.Timings != null && AnimationFlash(moment.Timings, _animationScreenFlash, moment.Since) is var tint and not 0)
            dl.AddRectFilled(stage.Middle - stage.Half, stage.Middle + stage.Half, tint);
        if (!AnimationPlays && cells != null && frame != null)
        {
            menu = UseAnimationCells(animation, frames, frame, cells, stage);
            cells = CellsShown(frame);
            DrawCellFrames(dl, cells, stage, keys);
        }
        else StopCellDrag();
        dl.PopClipRect();

        DrawCellMenu(animation, frames, frame, cells, menu);
        DrawPatterns(animation, frames, sheet, side, strip);
    }

    private AnimationMoment PlayAnimation(Database db, Bound animation)
    {
        if (!AnimationPlays) return new(_animationFrame);
        double since = ImGui.GetTime() - _animationPlayFrom;
        int passed = (int)(since * 30.0);
        if (passed >= _animationLast)
        {
            (_animationPlayFrom, _animationSound) = (-1.0, "");
            return new(_animationFrame);
        }
        int shown = passed + 1;
        var timings = animation.Records("timings");
        for (int reached = _animationPlayed + 1; reached <= shown; reached++) StartAnimationTimings(db, timings, reached);
        _animationPlayed = shown;
        return new(shown, timings, since);
    }

    private void DrawAnimationStage(ImDrawListPtr dl, Game game, Database db, Bound animation, in AnimationStage stage, AnimationMoment moment)
    {
        var (middle, half, scale) = (stage.Middle, stage.Half, stage.Scale);
        GameArt.EmptyScreen(dl, middle - half, middle + half);
        Sampling.Pixel(dl);
        if (TroopPicture(game, db, _animationTarget) is not { } target) return;
        int tall = target.Height / 2;
        int top = animation.Int("scope") != 0 ? -tall : animation.Int("position") switch { 0 => 0, 2 => -tall * 2, _ => -tall };
        Vector2 min = middle + new Vector2(-(target.Width / 2), top) * scale, max = min + new Vector2(target.Width, target.Height) * scale;
        dl.AddImage(target.Ref, min, max, Vector2.Zero, Vector2.One, moment.Timings != null ? 0xFFFFFFFF : 0x80FFFFFF);
        if (moment.Timings != null && AnimationFlash(moment.Timings, _animationTargetFlash, moment.Since) is var flash and not 0 && AnimationTargetShape(game, db) is { } shape)
            dl.AddImage(shape.Ref, min, max, Vector2.Zero, Vector2.One, flash);
    }

    private bool UseAnimationCells(Bound animation, SortedDictionary<int, ChunkList> frames, ChunkList frame, SortedDictionary<int, ChunkList> cells, in AnimationStage stage)
    {
        var io = ImGui.GetIO();
        var picker = _cellCursor;
        bool menu = false;
        Vector2 mouse = io.MousePos;
        var (under, grip) = AnimationCellAt(cells, mouse, stage);
        if (MouseActivated())
        {
            _animationCell = under;
            if (under > 0 && !work.ReadOnly) (_animationDrag, _animationDragged) = ((_animationFrame, under, mouse, grip, cells[under]), null);
        }
        if (MouseOver() && ImGui.IsMouseReleased(ImGuiMouseButton.Right) && under > 0) (_animationCell, menu, _cellMenuAt) = (under, true, null);
        if (_animationDrag.Was != null || MouseOver() && under > 0 && !work.ReadOnly) (_animationDrag.Was != null ? _animationDrag.Grip : grip).Point();
        if ((picker.Space || picker.Enter || picker.Menu) && CellInUse(cells, picker.X) is var keyed and > 0)
        {
            _animationCell = keyed;
            if (picker.Menu)
            {
                var (min, max) = stage.Box(cells[keyed]);
                (menu, _cellMenuAt) = (true, GridCursor.Beside(min, max));
            }
        }
        DragAnimationCell(animation, frames, frame, cells, stage);
        if ((ImGui.IsItemHovered() || picker.Keyboard) && !io.WantTextInput && !work.ReadOnly && ImGui.IsKeyPressed(ImGuiKey.Delete, false) &&
            cells.TryGetValue(_animationCell, out var gone) && GameArt.InUse(gone))
        {
            gone.SetInt(1, 0);
            StoreAnimationCells(animation, frames, frame, cells);
        }
        return menu;
    }

    private void DragAnimationCell(Bound animation, SortedDictionary<int, ChunkList> frames, ChunkList frame, SortedDictionary<int, ChunkList> cells, in AnimationStage stage)
    {
        if (_animationDrag.Was is not { } was || !cells.TryGetValue(_animationDrag.Cell, out var shown)) return;
        if (!MouseActive())
        {
            if (_animationDragged != null && ImGui.IsMouseReleased(ImGuiMouseButton.Left)) StoreAnimationCells(animation, frames, frame, cells);
            StopCellDrag();
            return;
        }
        Vector2 way = (ImGui.GetIO().MousePos - _animationDrag.From) / stage.Scale;
        var dragged = new ChunkList(shown);
        if (_animationDrag.Grip.Holds)
        {
            Vector2 growth = _animationDrag.Grip.Growth(way, new Vector2(stage.Side), FrameGrip.Center);
            dragged.SetInt(5, Math.Max(1, was.Int(5, 100) + (int)MathF.Round(MathF.Max(growth.X, growth.Y) * 100f)));
        }
        else
        {
            dragged.SetInt(3, was.Int(3) + (int)MathF.Round(way.X));
            dragged.SetInt(4, was.Int(4) + (int)MathF.Round(way.Y));
        }
        if ((dragged.Int(3), dragged.Int(4), dragged.Int(5, 100)) != (shown.Int(3), shown.Int(4), shown.Int(5, 100))) _animationDragged = dragged;
    }

    private void DrawCellFrames(ImDrawListPtr dl, SortedDictionary<int, ChunkList> cells, in AnimationStage stage, bool keys)
    {
        uint accent = ImGui.GetColorU32(Theme.Mark.OnCanvas), faint = 0x70FFFFFF;
        (Vector2 Min, Vector2 Max)? onCursor = null;
        _cellsShown = 0;
        foreach (var (key, cell) in cells)
        {
            if (!GameArt.InUse(cell)) continue;
            var (min, max) = stage.Box(cell);
            uint color = key == _animationCell ? accent : faint;
            dl.AddOutline(min, max, color);
            dl.AddText(min + new Vector2(4f, 2f), color, AnimationNumber(key));
            if (keys && _cellsShown == _cellCursor.X) onCursor = (min, max);
            else if (!keys && key == _animationCell) _cellCursor.Place(_cellsShown, 0);
            _cellsShown++;
        }
        if (onCursor is { } cursorCell) GridCursor.Draw(dl, cursorCell.Min, cursorCell.Max);
    }

    private void DrawCellMenu(Bound animation, SortedDictionary<int, ChunkList> frames, ChunkList? frame, SortedDictionary<int, ChunkList>? cells, bool open)
    {
        if (open) ImGui.OpenPopup("##cell_menu");
        if (!ImGui.IsPopupOpen("##cell_menu")) _cellMenuAt = null;
        else if (_cellMenuAt is { } beside) ImGui.SetNextWindowPos(beside.At, ImGuiCond.Appearing, beside.Pivot);
        if (!ImGui.BeginPopup("##cell_menu")) return;
        bool any = cells != null && cells.TryGetValue(_animationCell, out var on) && GameArt.InUse(on), changed = false;
        if (MenuItem("Delete", "Del", false, any && !work.ReadOnly))
        {
            cells![_animationCell].SetInt(1, 0);
            changed = true;
        }
        ImGui.Separator();
        if (ImGui.MenuItem("Increase priority", "", false, any && !work.ReadOnly && _animationCell < AnimationCells)) changed = MoveAnimationCell(cells!, 1);
        if (ImGui.MenuItem("Decrease priority", "", false, any && !work.ReadOnly && _animationCell > 1)) changed = MoveAnimationCell(cells!, -1);
        ImGui.EndPopup();
        if (changed && frame != null) StoreAnimationCells(animation, frames, frame, cells!);
    }
}
