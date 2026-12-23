using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class MapLens(float[] zooms, float most)
{
    private const float MostFitted = 3f;
    public Vector2 Center;
    public float Zoom = 1f;

    public MapLens() : this(MapsTab.ZoomSteps, MostFitted) { }

    public static MapLens ForPictures() => new([.. MapsTab.ZoomSteps.Where(zoom => zoom < 1f || float.IsInteger(zoom))], MapsTab.ZoomSteps[^1]);

    public static Vector2 Extent(Map map) => new(map.Width * 16f, map.Height * 16f);

    public static float Stepped(float zoom, int steps) => Stepped(MapsTab.ZoomSteps, zoom, steps);

    private static float Stepped(float[] all, float zoom, int steps)
    {
        int nearest = 0;
        for (int i = 0; i < all.Length; i++)
            if (MathF.Abs(all[i] - zoom) < MathF.Abs(all[nearest] - zoom)) nearest = i;
        return all[Math.Clamp(nearest + steps, 0, all.Length - 1)];
    }

    public static float Fitting(Vector2 size, Vector2 extent) => Fitting(MapsTab.ZoomSteps, MostFitted, size, extent);

    private static float Fitting(float[] all, float most, Vector2 size, Vector2 extent)
    {
        float fit = MathF.Min(MathF.Min(size.X / extent.X, size.Y / extent.Y), most), zoom = all[0];
        foreach (float step in all)
            if (step <= fit) zoom = step;
        return zoom;
    }

    public static float ZoomButtonsWidth => ImGui.GetFrameHeight() * 2f + InnerGap * 2f + ButtonWidth("12.5%");

    public static (int Steps, bool Fit) ZoomButtons(string id, float zoom, string help)
    {
        float square = ImGui.GetFrameHeight(), inner = InnerGap;
        int steps = Glyphs.Square(Id("-##", id, "_out"), Glyph.ZoomOut, "Zoom out", square) ? -1 : 0;
        ImGui.SameLine(0, inner);
        bool fit = ImGui.Button(Id($"{zoom * 100:0.#}%", "###", id), new Vector2(ButtonWidth("12.5%"), 0f));
        Tip(help);
        ImGui.SameLine(0, inner);
        if (Glyphs.Square(Id("+##", id, "_in"), Glyph.ZoomIn, "Zoom in", square)) steps = 1;
        return (steps, fit);
    }

    public void Step(int steps, Vector2? around = null)
    {
        float next = Stepped(zooms, Zoom, steps);
        if (around is { } offset) Center += offset / Zoom - offset / next;
        Zoom = next;
    }

    public void Fit(Vector2 size, Vector2 extent) => (Zoom, Center) = (Fitting(zooms, most, size, extent), extent * 0.5f);

    public void Look(Vector2 at, Vector2 size, Vector2 extent)
    {
        static float Along(float at, float room, float length) => length <= room * 2f ? length * 0.5f : Math.Clamp(at, room, length - room);
        Vector2 half = size * 0.5f / Zoom;
        Center = new Vector2(Along(at.X, half.X, extent.X), Along(at.Y, half.Y, extent.Y));
    }

    public static bool Dragging => ImGui.IsMouseDragging(ImGuiMouseButton.Right, 3f) || ImGui.IsMouseDragging(ImGuiMouseButton.Middle, 0f);

    public void Move(Vector2 origin, Vector2 size, bool hovered, bool active)
    {
        var io = ImGui.GetIO();
        if (hovered && io.MouseWheel != 0f) Step(io.MouseWheel > 0f ? 1 : -1, io.MousePos - (origin + size * 0.5f));
        if (active && Dragging) Center -= io.MouseDelta / Zoom;
    }

    public MapOnScreen View(Vector2 origin, Vector2 size, Vector2 extent)
    {
        Center = Vector2.Clamp(Center, Vector2.Zero, extent);
        return MapOnScreen.Around(Center, Zoom, origin, size);
    }
}
