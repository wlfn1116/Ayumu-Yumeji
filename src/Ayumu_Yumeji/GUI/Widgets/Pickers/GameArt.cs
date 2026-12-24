using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class GameArt
{
    private static readonly ThemeColor Ground = ThemeColor.Surface(12, 13, 17), Frames = ThemeColor.Surface(70, 78, 96);

    public static uint Back => ImGui.ColorConvertFloat4ToU32(Ground.OnCanvas);

    public static uint Edge => ImGui.ColorConvertFloat4ToU32(Frames.OnCanvas);

    public static readonly Vector2 Screen = new(320f, 240f);

    public static Vector2 Box(string id, Vector2 size, bool keys = false)
    {
        Vector2 at = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton(id, size, keys ? ImGuiButtonFlags.EnableNav : ImGuiButtonFlags.None);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(at, at + size, Back);
        dl.AddOutline(at, at + size, Edge);
        return at;
    }

    public static void EmptyScreen(ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        Vector2 middle = (min + max) * 0.5f;
        dl.AddRectFilled(min, max, 0xFF000000);
        dl.AddHLine(middle.Y, min.X, max.X, Edge);
        dl.AddVLine(middle.X, min.Y, max.Y, Edge);
        dl.AddOutline(min, max, Edge);
    }

    public static void ClipInside(ImDrawListPtr dl, Vector2 at, Vector2 size) => dl.PushClipRect(at + Vector2.One, at + size - Vector2.One, true);

    private static readonly int[] Walk = [1, 2, 1, 0], Turns = [2, 3, 0, 1], PoseSteps = [0, 1, 2, 1];

    public static Cut Frame(Texture sheet, GraphicKind kind, int index = 0, double time = 0.0, int speed = 0, int? way = null)
    {
        index = Math.Clamp(index, 0, kind == GraphicKind.Face ? 15 : 7);
        long tick = (long)(time * 6.0);
        var (across, down, x, y) = kind switch
        {
            GraphicKind.Face => (4f, 4f, index % 4, index / 4),
            GraphicKind.Character => (12f, 8f, index % 4 * 3 + Walk[tick % 4], index / 4 * 4 + Turns[(way ?? tick / 8) % 4]),
            GraphicKind.Pose => (3f, 8f, PoseSteps[(long)(time * 60.0 / Math.Max(1, speed)) % PoseSteps.Length], index),
            _ => (1f, 1f, 0, 0),
        };
        Vector2 cell = new(sheet.Width / across, sheet.Height / down);
        return new Cut(sheet, new Vector2(x, y) * cell, cell);
    }

    public static void Draw(ImDrawListPtr dl, Cut cut, Vector2 at, float zoom)
    {
        Vector2 whole = new(cut.Sheet.Width, cut.Sheet.Height);
        if (zoom >= 1f) Sampling.Pixel(dl);
        dl.AddImage(cut.Sheet.Ref, at, at + cut.Size * zoom, cut.From / whole, (cut.From + cut.Size) / whole);
        if (zoom >= 1f) Sampling.Smooth(dl);
    }

    public static void Fit(ImDrawListPtr dl, Cut cut, Vector2 box, Vector2 size, float most = 6f)
    {
        float zoom = PixelFit(size - new Vector2(2f), cut.Size, PixelZoom(most));
        Draw(dl, cut, Snap(box + (size - cut.Size * zoom) * 0.5f), zoom);
    }

    public static void Whole(ImDrawListPtr dl, Texture picture, Vector2 box, Vector2 size)
    {
        dl.PushClipRect(box, box + size, true);
        Previews.DrawFitted(dl, picture, box, size);
        dl.PopClipRect();
    }

    public static void Cell(ImDrawListPtr dl, Texture sheet, int cell, bool large, Vector2 middle, float zoom, float alpha = 1f, uint tint = 0xFFFFFF)
    {
        float side = large ? 128f : 96f;
        Vector2 from = new(cell % 5 * side, cell / 5 * side), whole = new(sheet.Width, sheet.Height);
        if (from.Y + side > sheet.Height + 0.5f) return;
        Vector2 half = new(side * zoom * 0.5f);
        uint color = tint & 0xFFFFFF | (uint)Math.Clamp((int)(alpha * 255f), 0, 255) << 24;
        dl.AddImage(sheet.Ref, middle - half, middle + half, from / whole, (from + new Vector2(side)) / whole, color);
    }

    public static bool InUse(ChunkList cell) => cell.Int(1, 1) != 0;

    public static void AnimationFrame(ImDrawListPtr dl, Texture sheet, SortedDictionary<int, ChunkList> cells, bool large, Vector2 middle, float scale)
    {
        foreach (var cell in cells.Values)
        {
            if (!InUse(cell)) continue;
            int red = Math.Clamp(cell.Int(6, 100), 0, 100), green = Math.Clamp(cell.Int(7, 100), 0, 100), blue = Math.Clamp(cell.Int(8, 100), 0, 100);
            uint tint = (uint)(red * 255 / 100 | green * 255 / 100 << 8 | blue * 255 / 100 << 16);
            Cell(dl, sheet, cell.Int(2), large, middle + new Vector2(cell.Int(3), cell.Int(4)) * scale, cell.Int(5, 100) / 100f * scale,
                 1f - Math.Clamp(cell.Int(10), 0, 100) / 100f, tint);
        }
    }

    public static void PictureBox(string id, Texture? picture, Vector2 size)
    {
        Vector2 at = Box(id, size);
        if (picture != null) Whole(ImGui.GetWindowDrawList(), picture, at + Vector2.One, size - new Vector2(2f));
    }
}

internal enum GraphicKind { Whole, Character, Face, Pose }

internal readonly record struct Cut(Texture Sheet, Vector2 From, Vector2 Size);
