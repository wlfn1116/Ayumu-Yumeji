using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly string[] AnimationScopes = LcfSchema.Choices("Animation_Scope"), AnimationPositions = LcfSchema.Choices("Animation_Position"),
                                     AnimationFlashes = LcfSchema.Choices("AnimationTiming_FlashScope");
    private static readonly string[] AnimationNumbers = [.. Enumerable.Range(0, 100).Select(n => n.ToString())];
    private static readonly StructDef AnimationFrameDef = LcfSchema.Struct("AnimationFrame"), AnimationCellDef = LcfSchema.Struct("AnimationCellData"),
                                      AnimationTimingDef = LcfSchema.Struct("AnimationTiming"), AnimationSoundDef = LcfSchema.Struct("Sound");
    private static readonly ChunkList AnimationNothing = [];
    private const int AnimationCells = 8;
    private const int AnimationToLast = int.MaxValue;
    private (long Path, ChunkList? Record) _animationFor;
    private int _animationFrame = 1, _animationCell, _animationTiming;
    private readonly GridCursor _cellCursor = new(), _patternCursor = new();
    private int _cellsShown;
    private (Vector2 At, Vector2 Pivot)? _cellMenuAt;
    private bool _animationShowFrame;
    private ReadOnlyMemory<byte>? _animationFramesFrom;
    private int _animationLast;
    private double _animationPlayFrom = -1.0;
    private int _animationPlayed, _animationTargetFlash, _animationScreenFlash;
    private string _animationSound = "";
    private int _animationTarget = 1;
    private readonly TonedPicture _animationTargetShape = new();
    private TweenSetup _tween = new(), _tweenKept = new();
    private FrameSetup _frameTool = new(), _frameToolKept = new();
    private readonly BatchSetup _batch = new(), _batchKept = new();
    private (int Frame, int Cell, Vector2 From, FrameGrip Grip, ChunkList? Was) _animationDrag;
    private ChunkList? _animationDragged;
    private ReadOnlyMemory<byte>? _animationTimingsFrom;
    private readonly List<(int Key, string Frame, string Sound, string Flash)> _animationTimingRows = [];

    private struct TweenSetup()
    {
        public int First = 1, Last = AnimationToLast, FirstCell = 1, LastCell = AnimationCells;
        public bool Pattern = true, Place = true, Tone = true;
    }

    private struct FrameSetup()
    {
        public int First = 1, Last = AnimationToLast, To = 1;
        public bool Clear;
    }

    private sealed class BatchSetup
    {
        public readonly HashSet<int> Frames = [];
        public readonly bool[] Cells = new bool[AnimationCells];
        public bool Pattern, Zoom, Transparency, Color;
        public int PatternTo = 1, ZoomTo = 100, TransparencyTo, Red = 100, Green = 100, Blue = 100, Gray = 100;

        public void Take(BatchSetup other)
        {
            Frames.Clear();
            Frames.UnionWith(other.Frames);
            other.Cells.CopyTo(Cells, 0);
            (Pattern, Zoom, Transparency, Color) = (other.Pattern, other.Zoom, other.Transparency, other.Color);
            (PatternTo, ZoomTo, TransparencyTo) = (other.PatternTo, other.ZoomTo, other.TransparencyTo);
            (Red, Green, Blue, Gray) = (other.Red, other.Green, other.Blue, other.Gray);
        }
    }

    private void DrawAnimation(Game game, Database db, ChunkList record, long path)
    {
        var def = LcfSchema.Struct("Animation");
        var animation = _form.On(def, record);
        if (_animationFor.Path != path) (_animationFrame, _animationCell, _animationTiming, _animationShowFrame) = (1, 0, 0, true);
        if (!ReferenceEquals(_animationFor.Record, record))
        {
            StopAnimation();
            StopCellDrag();
        }
        _animationFor = (path, record);
        var frames = animation.Records("frames");
        var held = record.Get(def.Field("frames")!.Id);
        if (!Nullable.Equals(held, _animationFramesFrom))
        {
            _animationFramesFrom = held;
            _animationLast = frames.Count == 0 ? 0 : frames.Keys.Max();
        }
        _animationFrame = Math.Clamp(_animationFrame, 1, Math.Max(1, _animationLast));

        BeginPage(58f, 439f, 333f);

        Panel([81f, 110f, 110f, 138f], [0f, 0f, 1f], 28.4f);
        Box("Name", 0, 0, 2);
        animation.TextBox("name");
        EndBox();
        Box("Animation graphic", 2, 0, 2);
        animation.File("animation_name");
        EndBox();
        Box("Max #", 0, 1);
        int count = _animationLast;
        ImGui.SetNextItemWidth(Fill);
        ImGui.BeginDisabled(work.ReadOnly);
        WholeNumber("##count", ref count);
        if (TypedIn(out bool left)) TakeAnimationCount(db, animation, count, left);
        ImGui.EndDisabled();
        EndBox();
        Box("Scope", 1, 1);
        animation.Choice("scope", AnimationScopes);
        EndBox();
        Box("Y-position", 2, 1);
        animation.Choice("position", AnimationPositions);
        EndBox();
        Box("Target", 3, 1);
        var enemies = work.Records(DbSections.Enemies);
        _animationTarget = Math.Clamp(_animationTarget, 1, Math.Max(1, enemies.Count));
        ImGui.SetNextItemWidth(Fill);
        NamePicker.Record("##target", ref _animationTarget, enemies);
        EndBox();
        Box("Frame #", 0, 2);
        DrawAnimationFrames();
        EndBox();
        Box("Screen", 1, 2, 3);
        DrawAnimationScreen(game, db, animation, frames);
        EndBox();

        Panel([1f], [0f, 1f], 21f);
        Box("Cell settings", 0, 0);
        DrawAnimationCell(animation, frames);
        EndBox();
        Box("SE and flash timing", 0, 1);
        DrawAnimationTimings(record, animation);
        EndBox();
        EndPage();
    }

    private static string AnimationNumber(int number) => Words.Named(AnimationNumbers, number);

    private static void AnimationPair(Bound of, (string Name, string Key) first, (string Name, string Key) next, float label, int most, bool percent)
    {
        float unit = percent ? -BeforeUnit("%") : 0f, gap = ImGui.GetStyle().CellPadding.X * 2f;
        RecordForm.Row(first.Name);
        float from = ImGui.GetCursorPosX(), each = MathF.Floor((Inner - gap - label) / 2f) - unit;
        of.Slider(first.Key, 0, most, each);
        if (percent) Unit("%");
        SkipTo(from + each + unit + gap);
        ColoredText(Gray, next.Name);
        SkipTo(from + each + unit + gap + label);
        of.Slider(next.Key, 0, most, percent ? BeforeUnit("%") : Fill);
        if (percent) Unit("%");
    }

    private void TakeAnimationCount(Database db, Bound animation, int typed, bool left) => work.Edits.WhenLeft(db, left, gone =>
    {
        if (work.ReadOnly) return;
        var frames = animation.Records("frames");
        int count = Math.Clamp(typed, 1, Math.Max(FileLimits.Names, frames.Count));
        foreach (int key in frames.Keys.Where(key => key > count).ToList()) frames.Remove(key);
        for (int key = 1; key <= count; key++) frames.TryAdd(key, []);
        animation.Store("frames", frames);
        if (gone) db.Touch(DbSections.Animations);
        else (_animationLast, _animationFrame) = (count, Math.Clamp(_animationFrame, 1, count));
    });

    private void StoreAnimationCells(Bound animation, SortedDictionary<int, ChunkList> frames, ChunkList frame, SortedDictionary<int, ChunkList> cells)
    {
        _form.StoreRecords(AnimationFrameDef, frame, "cells", cells);
        animation.Store("frames", frames);
    }

    private void DrawAnimationFrames()
    {
        ImGui.BeginDisabled(_animationFrame <= 1);
        if (ImGui.Button("Back", new Vector2(Fill, 0f))) (_animationFrame, _animationShowFrame) = (_animationFrame - 1, true);
        ImGui.EndDisabled();
        ImGui.BeginChild("##frames", new Vector2(0f, Rest(Em(3f), 1)), ImGuiChildFlags.Borders);
        foreach (int row in VisibleRows(_animationLast, _animationShowFrame ? _animationFrame - 1 : -1))
        {
            int number = row + 1;
            if (ImGui.Selectable(AnimationNumber(number), number == _animationFrame)) _animationFrame = number;
            if (_animationShowFrame && number == _animationFrame) ImGui.SetScrollHereY();
        }
        _animationShowFrame = false;
        ImGui.EndChild();
        ImGui.BeginDisabled(_animationFrame >= _animationLast);
        if (ImGui.Button("Next", new Vector2(Fill, 0f))) (_animationFrame, _animationShowFrame) = (_animationFrame + 1, true);
        ImGui.EndDisabled();
    }
}
