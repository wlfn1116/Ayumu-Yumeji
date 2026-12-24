using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private void DrawAnimationTools(Bound animation, SortedDictionary<int, ChunkList> frames, ChunkList? frame)
    {
        float inner = InnerGap;
        float play = MathF.Max(ButtonWidth("Play"), ButtonWidth("Stop"));
        float all = play + ButtonWidth("Clone last frame") + ButtonWidth("Copy/clear cells...") + ButtonWidth("Tweening...") +
                    ButtonWidth("Cell batch...") + inner * 4f;
        bool oneLine = all <= ImGui.GetContentRegionAvail().X;
        if (ImGui.Button(AnimationPlays ? "Stop###play" : "Play###play", new Vector2(play, 0f)))
        {
            if (AnimationPlays) StopAnimation();
            else (_animationPlayFrom, _animationPlayed, _animationTargetFlash, _animationScreenFlash, _animationSound) = (ImGui.GetTime(), 0, 0, 0, "");
        }
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(frame == null || !frames.ContainsKey(_animationFrame - 1) || work.ReadOnly);
        if (ImGui.Button("Clone last frame") && frame != null && frames.TryGetValue(_animationFrame - 1, out var before))
        {
            var copy = new SortedDictionary<int, ChunkList>();
            foreach (var (key, cell) in CellsOf(before)) copy[key] = new ChunkList(cell);
            StoreAnimationCells(animation, frames, frame, copy);
        }
        ImGui.EndDisabled();
        if (oneLine) ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(_animationLast < 1 || work.ReadOnly);
        if (ImGui.Button("Copy/clear cells..."))
        {
            _frameTool = _frameToolKept;
            ImGui.OpenPopup("Copy/clear cells");
        }
        ImGui.SameLine(0, inner);
        if (ImGui.Button("Tweening..."))
        {
            _tween = _tweenKept;
            ImGui.OpenPopup("Tweening");
        }
        ImGui.SameLine(0, inner);
        if (ImGui.Button("Cell batch..."))
        {
            _batch.Take(_batchKept);
            ImGui.OpenPopup("Cell batch setting");
        }
        ImGui.EndDisabled();
        DrawAnimationFrameTool(animation, frames);
        DrawAnimationTween(animation, frames);
        DrawAnimationBatch(animation, frames);
    }

    private static void AnimationSpan(string id, ref int first, ref int last, int most)
    {
        float inner = InnerGap;
        most = Math.Max(1, most);
        (first, last) = (Math.Clamp(first, 1, most), Math.Clamp(last, 1, most));
        ImGui.PushID(id);
        ImGui.SetNextItemWidth(NumberWidth);
        ImGui.InputInt("##first", ref first, 0, 0);
        ImGui.SameLine(0, inner);
        ImGui.TextUnformatted("~");
        ImGui.SameLine(0, inner);
        ImGui.SetNextItemWidth(NumberWidth);
        ImGui.InputInt("##last", ref last, 0, 0);
        ImGui.PopID();
        (first, last) = (Math.Clamp(first, 1, most), Math.Clamp(last, 1, most));
    }

    private static void InOrder(ref int first, ref int last)
    {
        if (last < first) (first, last) = (last, first);
    }

    private void DrawAnimationFrameTool(Bound animation, SortedDictionary<int, ChunkList> frames)
    {
        if (!BeginDialog("Copy/clear cells")) return;
        float label = LabelWidth("Frame #", "Options", "Copy to");
        FormLabel("Frame #", label);
        AnimationSpan("##frames", ref _frameTool.First, ref _frameTool.Last, _animationLast);
        FormLabel("Options", label);
        if (ImGui.RadioButton("Copy", !_frameTool.Clear)) _frameTool.Clear = false;
        ImGui.SameLine();
        if (ImGui.RadioButton("Clear", _frameTool.Clear)) _frameTool.Clear = true;
        ImGui.BeginDisabled(_frameTool.Clear);
        FormLabel("Copy to", label);
        _frameTool.To = Math.Clamp(_frameTool.To, 1, Math.Max(1, _animationLast));
        ImGui.SetNextItemWidth(NumberWidth);
        ImGui.InputInt("##to", ref _frameTool.To, 0, 0);
        _frameTool.To = Math.Clamp(_frameTool.To, 1, Math.Max(1, _animationLast));
        ImGui.EndDisabled();
        if (DialogButtons())
        {
            InOrder(ref _frameTool.First, ref _frameTool.Last);
            if (_frameTool.Clear) ClearAnimationFrames(animation, frames, _frameTool.First, _frameTool.Last);
            else CopyAnimationFrames(animation, frames, _frameTool.First, _frameTool.Last, _frameTool.To);
            _frameToolKept = _frameTool;
            if (_frameTool.Last >= _animationLast) _frameToolKept.Last = AnimationToLast;
        }
        ImGui.EndPopup();
    }

    private void CopyAnimationFrames(Bound animation, SortedDictionary<int, ChunkList> frames, int first, int last, int to)
    {
        if (to == first) return;
        int count = last - first + 1;
        bool changed = false;
        for (int i = 0; i < count; i++)
        {
            int step = to < first ? i : count - 1 - i;
            if (to + step > _animationLast || !frames.TryGetValue(first + step, out var from)) continue;
            frames[to + step] = Copy(from);
            changed = true;
        }
        if (changed) animation.Store("frames", frames);
    }

    private void ClearAnimationFrames(Bound animation, SortedDictionary<int, ChunkList> frames, int first, int last)
    {
        bool changed = false;
        for (int number = first; number <= last; number++)
        {
            if (!frames.TryGetValue(number, out var frame) || CellsOf(frame).Count == 0) continue;
            _form.StoreRecords(AnimationFrameDef, frame, "cells", []);
            changed = true;
        }
        if (changed) animation.Store("frames", frames);
    }

    private void DrawAnimationTween(Bound animation, SortedDictionary<int, ChunkList> frames)
    {
        if (!BeginDialog("Tweening")) return;
        float label = LabelWidth("Frame #", "Cells", "Objects");
        FormLabel("Frame #", label);
        AnimationSpan("##frames", ref _tween.First, ref _tween.Last, _animationLast);
        FormLabel("Cells", label);
        AnimationSpan("##cells", ref _tween.FirstCell, ref _tween.LastCell, AnimationCells);
        FormLabel("Objects", label);
        ImGui.Checkbox("Pattern", ref _tween.Pattern);
        ImGui.SameLine();
        ImGui.Checkbox("Position/zoom", ref _tween.Place);
        ImGui.SameLine();
        ImGui.Checkbox("Transparency", ref _tween.Tone);
        Tip("The cell's transparency and color.");
        if (DialogButtons())
        {
            InOrder(ref _tween.First, ref _tween.Last);
            InOrder(ref _tween.FirstCell, ref _tween.LastCell);
            TweenAnimation(animation, frames, _tween);
            _tweenKept = _tween;
            if (_tween.Last >= _animationLast) _tweenKept.Last = AnimationToLast;
        }
        ImGui.EndPopup();
    }

    private static bool PutAnimationCell(ChunkList cell, int field, int fallback, int value)
    {
        if (cell.Int(field, fallback) == value) return false;
        cell.SetInt(field, value);
        return true;
    }

    private void TweenAnimation(Bound animation, SortedDictionary<int, ChunkList> frames, TweenSetup setup)
    {
        int span = setup.Last - setup.First;
        if (span < 2 || !frames.TryGetValue(setup.First, out var first) || !frames.TryGetValue(setup.Last, out var last)) return;
        var from = CellsOf(first);
        var to = CellsOf(last);
        ReadOnlySpan<(int Field, int Fallback, int Kind)> fields =
            [(2, 0, 0), (3, 0, 1), (4, 0, 1), (5, 100, 1), (6, 100, 2), (7, 100, 2), (8, 100, 2), (9, 100, 2), (10, 0, 2)];
        bool changed = false;
        for (int step = 1; step < span; step++)
        {
            if (!frames.TryGetValue(setup.First + step, out var frame)) frames[setup.First + step] = frame = [];
            var cells = CellsOf(frame);
            bool set = false;
            for (int number = setup.FirstCell; number <= setup.LastCell; number++)
            {
                if (!from.TryGetValue(number, out var a) || !GameArt.InUse(a) || !to.TryGetValue(number, out var b) || !GameArt.InUse(b)) continue;
                for (int place = 1; place <= number; place++)
                {
                    if (cells.ContainsKey(place)) continue;
                    ChunkList unused = [];
                    unused.SetInt(1, 0);
                    cells[place] = unused;
                    set = true;
                }
                var cell = cells[number];
                set |= PutAnimationCell(cell, 1, 1, 1);
                foreach (var (field, fallback, kind) in fields)
                {
                    if (kind == 0 ? !setup.Pattern : kind == 1 ? !setup.Place : !setup.Tone) continue;
                    int start = a.Int(field, fallback), end = b.Int(field, fallback);
                    set |= PutAnimationCell(cell, field, fallback, (int)Math.Round((double)((end - start) * step) / span + start, MidpointRounding.ToEven));
                }
            }
            if (!set) continue;
            _form.StoreRecords(AnimationFrameDef, frame, "cells", cells);
            changed = true;
        }
        if (changed) animation.Store("frames", frames);
    }

    private void DrawAnimationBatch(Bound animation, SortedDictionary<int, ChunkList> frames)
    {
        if (!BeginDialog("Cell batch setting")) return;
        float tick = ImGui.GetFrameHeight() + InnerGap;
        float label = MathF.Max(LabelWidth("Frame #", "Cells"), tick + LabelWidth("Pattern", "Magnification", "Transparency", "Color", "Saturation"));
        float wide = DrawBatchFrames(label, tick);
        FormLabel("Cells", label);
        ImGui.PushID("##cells");
        for (int place = 0; place < AnimationCells; place++)
        {
            if (place > 0) ImGui.SameLine();
            ImGui.Checkbox(AnimationNumbers[place + 1], ref _batch.Cells[place]);
        }
        ImGui.PopID();
        DrawBatchChanges(label, tick, wide);
        if (DialogButtons())
        {
            BatchAnimation(animation, frames, _batch);
            _batchKept.Take(_batch);
        }
        ImGui.EndPopup();
    }

    private float DrawBatchFrames(float label, float tick)
    {
        var style = ImGui.GetStyle();
        const int across = 10, down = 6;
        float column = tick + TextWidth("000") + style.ItemSpacing.X, line = ImGui.GetTextLineHeight() + 2f + style.ItemSpacing.Y;
        float wide = column * across + style.WindowPadding.X * 2f + style.ScrollbarSize;
        int lines = (_animationLast + across - 1) / across;
        FormLabel("Frame #", label);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(style.FramePadding.X, 1f));
        ImGui.BeginChild("##frames", new Vector2(wide, line * Math.Min(lines, down) - style.ItemSpacing.Y + style.WindowPadding.Y * 2f), ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        float left = ImGui.GetCursorPosX();
        for (int number = 1; number <= _animationLast; number++)
        {
            if ((number - 1) % across != 0) ImGui.SameLine(left + (number - 1) % across * column);
            bool on = _batch.Frames.Contains(number);
            if (!ImGui.Checkbox(AnimationNumber(number), ref on)) continue;
            if (on) _batch.Frames.Add(number);
            else _batch.Frames.Remove(number);
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
        return wide;
    }

    private void DrawBatchChanges(float label, float tick, float wide)
    {
        float from = ImGui.GetCursorPosX(), slider = wide - TextWidth("%") - InnerGap;
        Number("Pattern", "##pattern", ref _batch.Pattern, ref _batch.PatternTo, 1, 25, percent: false);
        Number("Magnification", "##zoom", ref _batch.Zoom, ref _batch.ZoomTo, 0, PlayerLimits.MostInt);
        Number("Transparency", "##transparency", ref _batch.Transparency, ref _batch.TransparencyTo, 0, 100);
        ImGui.Checkbox("Color", ref _batch.Color);
        ImGui.BeginDisabled(!_batch.Color);
        Part("Red", "##red", ref _batch.Red);
        Part("Green", "##green", ref _batch.Green);
        Part("Blue", "##blue", ref _batch.Blue);
        Part("Saturation", "##gray", ref _batch.Gray);
        Name("Sample");
        ColorSample.Tint(slider, new(_batch.Red, _batch.Green, _batch.Blue, _batch.Gray));
        ImGui.EndDisabled();

        void Number(string name, string id, ref bool on, ref int value, int least, int most, bool percent = true)
        {
            ImGui.Checkbox(name, ref on);
            ImGui.SameLine(from + label);
            ImGui.BeginDisabled(!on);
            ImGui.SetNextItemWidth(NumberWidth);
            ImGui.InputInt(id, ref value, 0, 0);
            value = Math.Clamp(value, least, most);
            if (percent) Unit("%");
            ImGui.EndDisabled();
        }

        void Part(string name, string id, ref int value)
        {
            Name(name);
            ImGui.SetNextItemWidth(slider);
            SliderInt(id, ref value, 0, 200);
            value = Math.Clamp(value, 0, 200);
            Unit("%");
        }

        void Name(string name)
        {
            ImGui.SetCursorPosX(from + tick);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(name);
            ImGui.SameLine(from + label);
        }
    }

    private void BatchAnimation(Bound animation, SortedDictionary<int, ChunkList> frames, BatchSetup setup)
    {
        bool changed = false;
        foreach (int number in setup.Frames)
        {
            if (!frames.TryGetValue(number, out var frame)) continue;
            var cells = CellsOf(frame);
            bool set = false;
            for (int place = 1; place <= AnimationCells; place++)
            {
                if (!setup.Cells[place - 1] || !cells.TryGetValue(place, out var cell) || !GameArt.InUse(cell)) continue;
                // The file counts patterns from 0, the editor from 1.
                if (setup.Pattern) set |= PutAnimationCell(cell, 2, 0, setup.PatternTo - 1);
                if (setup.Zoom) set |= PutAnimationCell(cell, 5, 100, setup.ZoomTo);
                if (setup.Transparency) set |= PutAnimationCell(cell, 10, 0, setup.TransparencyTo);
                if (!setup.Color) continue;
                set |= PutAnimationCell(cell, 6, 100, setup.Red);
                set |= PutAnimationCell(cell, 7, 100, setup.Green);
                set |= PutAnimationCell(cell, 8, 100, setup.Blue);
                set |= PutAnimationCell(cell, 9, 100, setup.Gray);
            }
            if (!set) continue;
            _form.StoreRecords(AnimationFrameDef, frame, "cells", cells);
            changed = true;
        }
        if (changed) animation.Store("frames", frames);
    }
}
