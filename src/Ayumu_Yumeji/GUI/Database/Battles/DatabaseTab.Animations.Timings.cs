using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private void StartAnimationTimings(SortedDictionary<int, ChunkList> timings, int frame)
    {
        foreach (var (key, timing) in timings)
        {
            if (_form.Int(AnimationTimingDef, timing, "frame") != frame) continue;
            var sound = _form.Nested(AnimationTimingDef, timing, "se");
            string name = _form.Str(AnimationSoundDef, sound, "name");
            if (name.Length > 0 && name != Words.Silence)
            {
                work.PlaySound("Sound", name, _form.Int(AnimationSoundDef, sound, "volume"), _form.Int(AnimationSoundDef, sound, "tempo"),
                               _form.Int(AnimationSoundDef, sound, "balance"));
                _animationSound = name;
            }
            int scope = _form.Int(AnimationTimingDef, timing, "flash_scope");
            if (scope == 1) _animationTargetFlash = key;
            else if (scope == 2) _animationScreenFlash = key;
        }
    }

    private void DrawAnimationTimings(ChunkList record, Bound animation)
    {
        var timings = animation.Records("timings");
        ListAnimationTimings(record.Get(animation.Def.Field("timings")!.Id), timings);
        bool was = _form.Touched;
        _form.Touched = false;
        bool delete = DrawAnimationTimingList();
        DrawAnimationTiming(EditAnimationTimings(timings, delete));
        if (_form.Touched) animation.Store("timings", timings);
        _form.Touched |= was;
    }

    private void ListAnimationTimings(ReadOnlyMemory<byte>? held, SortedDictionary<int, ChunkList> timings)
    {
        if (Nullable.Equals(held, _animationTimingsFrom)) return;
        _animationTimingsFrom = held;
        _animationTimingRows.Clear();
        var said = _form.Said;
        foreach (var (key, entry) in timings)
        {
            string sound = _form.Str(AnimationSoundDef, _form.Nested(AnimationTimingDef, entry, "se"), "name");
            _animationTimingRows.Add((key, _form.Int(AnimationTimingDef, entry, "frame").ToString(), sound, said.Flash(entry)));
        }
    }

    private bool DrawAnimationTimingList()
    {
        bool deleteRow = false;
        float under = ImGui.GetFrameHeightWithSpacing() + RowHeight * 6f + ImGui.GetStyle().ItemSpacing.Y;
        if (!ImGui.BeginTable("##timings", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY,
                              new Vector2(0f, MathF.Max(Em(4f), ImGui.GetContentRegionAvail().Y - under)))) return false;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("No.", ImGuiTableColumnFlags.WidthFixed, Em(2.5f));
        ImGui.TableSetupColumn("Sound effect", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Flash", ImGuiTableColumnFlags.WidthStretch);
        HeadersRow("animation_timings", _animationTimingRows, false, column => column switch
        {
            "No." => (a, b) => Natural.Compare(a.Frame, b.Frame),
            "Sound effect" => (a, b) => Natural.Compare(a.Sound, b.Sound),
            "Flash" => (a, b) => Natural.Compare(a.Flash, b.Flash),
            _ => null,
        });
        foreach (var (key, frame, sound, flash) in _animationTimingRows)
        {
            ImGui.PushID(key);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (RowSelectable(frame, key == _animationTiming)) _animationTiming = key;
            if (DeleteOnItem())
            {
                _animationTiming = key;
                deleteRow = true;
            }
            ImGui.TableNextColumn();
            TextFitted(sound);
            ImGui.TableNextColumn();
            TextFitted(flash);
            ImGui.PopID();
        }
        EndGrid();
        return deleteRow;
    }

    private ChunkList? EditAnimationTimings(SortedDictionary<int, ChunkList> timings, bool delete)
    {
        timings.TryGetValue(_animationTiming, out var picked);
        ImGui.BeginDisabled(work.ReadOnly);
        bool addTiming = ImGui.Button("Add");
        ImGui.EndDisabled();
        if (addTiming)
        {
            _animationTiming = RecordForm.AddRecord(timings);
            picked = timings[_animationTiming];
            _form.Set(AnimationTimingDef, picked, "frame", _animationFrame);
        }
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(picked == null || work.ReadOnly);
        if ((ImGui.Button("Delete") || delete && !work.ReadOnly) && RecordForm.RemoveRecord(timings, _animationTiming))
        {
            (_animationTiming, picked) = (0, null);
            _form.Touched = true;
        }
        ImGui.EndDisabled();
        return picked;
    }

    private void DrawAnimationTiming(ChunkList? picked)
    {
        var timing = _form.On(AnimationTimingDef, picked ?? AnimationNothing);
        ImGui.BeginDisabled(picked == null);
        ImGui.PushID(_animationTiming);
        if (RecordForm.OpenRows("##timing"))
        {
            RecordForm.Row("Frame #");
            timing.Number("frame", 1, Math.Max(1, _animationLast), Fill);
            RecordForm.Row("Sound effect");
            timing.Sound("se");
            RecordForm.Row("Flash range");
            timing.Radios("flash_scope", AnimationFlashes);
            ImGui.BeginDisabled(timing.Int("flash_scope") == 0);
            float second = LabelWidth("Green", "Value");
            AnimationPair(timing, ("Red", "flash_red"), ("Green", "flash_green"), second, 31, percent: false);
            AnimationPair(timing, ("Blue", "flash_blue"), ("Value", "flash_power"), second, 31, percent: false);
            RecordForm.Row("Sample");
            ColorSample.Flash(ImGui.GetContentRegionAvail().X, timing.Int("flash_red"), timing.Int("flash_green"), timing.Int("flash_blue"), timing.Int("flash_power"));
            ImGui.EndDisabled();
            RecordForm.CloseRows();
        }
        ImGui.PopID();
        ImGui.EndDisabled();
    }
}
